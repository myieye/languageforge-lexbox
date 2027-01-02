using System.Diagnostics;
using FwDataMiniLcmBridge;
using FwDataMiniLcmBridge.Api;
using LcmCrdt;
using LexCore.Sync;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MiniLcm;
using MiniLcm.Models;
using MiniLcm.SyncHelpers;
using MiniLcm.Validators;
using SIL.WritingSystems;

namespace FwLiteProjectSync;

public class CrdtFwdataProjectSyncService(MiniLcmImport miniLcmImport,
    ILogger<CrdtFwdataProjectSyncService> logger,
    MiniLcmApiValidationWrapperFactory validationWrapperFactory,
    CrdtProjectsService crdtProjectsService,
    FwDataFactory fwDataFactory,
    IOptions<FwLiteProjectSyncConfig> config)
{
    public record DryRunSyncResult(
        int CrdtChanges,
        int FwdataChanges,
        List<RecordingMiniLcmApi.RunRecord> CrdtDryRunRecords,
        List<RecordingMiniLcmApi.RunRecord> FwDataDryRunRecords) : SyncResult(CrdtChanges, FwdataChanges);

    public async Task<DryRunSyncResult> SyncDryRun(IMiniLcmApi crdtApi, FwDataMiniLcmApi fwdataApi, ProjectSnapshot projectSnapshot)
    {
        return (DryRunSyncResult)await Sync(crdtApi, fwdataApi, projectSnapshot, true);
    }

    /// <param name="beforeSave">
    /// Called when everything is merged, before FwData is saved. Not called in a dry run.
    /// Gets what belongs in <see cref="ProjectSnapshot.LexemeForms"/> of the next snapshot.
    /// </param>
    public virtual async Task<SyncResult> Sync(IMiniLcmApi crdtApi, FwDataMiniLcmApi fwdataApi, ProjectSnapshot projectSnapshot, bool dryRun = false,
        Func<LexemeFormRecord, Task>? beforeSave = null)
    {
        return await SyncOrImportInternal(crdtApi, fwdataApi, dryRun, projectSnapshot, beforeSave);
    }

    public async Task<DryRunSyncResult> ImportDryRun(IMiniLcmApi crdtApi, FwDataMiniLcmApi fwdataApi)
    {
        return (DryRunSyncResult)await Import(crdtApi, fwdataApi, true);
    }

    public virtual async Task<SyncResult> Import(IMiniLcmApi crdtApi, FwDataMiniLcmApi fwdataApi, bool dryRun = false)
    {
        return await SyncOrImportInternal(crdtApi, fwdataApi, dryRun, projectSnapshot: null);
    }

    private async Task<SyncResult> SyncOrImportInternal(IMiniLcmApi crdtApi, IMiniLcmApi fwdataApi, bool dryRun, ProjectSnapshot? projectSnapshot, Func<LexemeFormRecord, Task>? beforeSave = null)
    {
        using var activity = FwLiteProjectSyncActivitySource.Value.StartActivity();
        if (crdtApi is not CrdtMiniLcmApi crdt) // maybe the argument type should be changed?
            throw new InvalidOperationException("CrdtApi must be of type CrdtMiniLcmApi to sync.");
        if (fwdataApi is not FwDataMiniLcmApi fwdata) // maybe the argument type should be changed?
            throw new InvalidOperationException("FwdataApi must be of type FwDataMiniLcmApi to sync.");
        if (crdt.ProjectData.FwProjectId != fwdata.ProjectId)
        {
            activity?.SetStatus(ActivityStatusCode.Error, $"Project id mismatch, CRDT Id: {crdt.ProjectData.FwProjectId}, FWData Id: {fwdata.ProjectId}");
            throw new InvalidOperationException($"Project id mismatch, CRDT Id: {crdt.ProjectData.FwProjectId}, FWData Id: {fwdata.ProjectId}");
        }

        // A sync that outlives the LcmCache's sliding expiration (e.g. paused in a debugger) would otherwise have it disposed mid-sync.
        using var keepFwdataAlive = fwDataFactory.PreventEviction(fwdata.Project);

        // liblcm would save by itself after 5 minutes, and a sync that stops after that would leave half of a merge in FwData.
        if (!dryRun) fwdata.StopAutoSave();
        fwdata.ReadCustomFieldValues = true;
        fwdata.ReadWholeLexicon();

        // Project snapshot logic/handling is done outside of this class so that Sync vs Import is explicit.
        // We still choose to explicitly verify a consistent state to avoid accidental misuse.
        var hasSyncedSuccessfully = ProjectSnapshotService.HasSyncedSuccessfully(fwdata.Project);
        if (hasSyncedSuccessfully != (projectSnapshot is not null))
        {
            activity?.SetStatus(ActivityStatusCode.Error, "Project sync state does not match presence of snapshot.");
            throw new InvalidOperationException("Project sync state does not match presence of snapshot.");
        }

        await ServerNeedsUpdateException.ThrowIfNeeded(crdt);
        await VerifyWritingSystemCodes(crdtApi, fwdata, projectSnapshot);

        await using var crdtCopy = dryRun ? await crdtProjectsService.OpenTempProjectCopy(crdt.Project) : null;
        if (dryRun)
        {
            // Point the whole CRDT side at the copy, crdt included — the translation-id repair below writes
            // through crdt, so rebinding it keeps that write off the real project and lets the copy read it back.
            crdt = crdtCopy?.Api ?? throw new InvalidOperationException("crdtCopy must be defined in a dryRun");
            crdtApi = crdt;
        }

        // No write normalization: Data is already normalised on both sides.
        // No query normalization: The sync doesn't do any querying.
        crdtApi = validationWrapperFactory.CreateForSync(crdtApi);
        fwdataApi = validationWrapperFactory.CreateForSync(fwdataApi);

        if (dryRun)
        {
            crdtApi = new RecordingMiniLcmApi(crdtApi);
            fwdataApi = new RecordingMiniLcmApi(new WriteIgnoringMiniLcmApi(fwdataApi));
        }

        if (projectSnapshot is not null)
        {
            // Repair any missing translation IDs before doing the full sync, so the sync doesn't have to deal with them
            await CrdtRepairs.SyncMissingTranslationIds(projectSnapshot.Entries, fwdata, crdt);

            // Patch legacy snapshots that were created before morph-type support (MorphTypes is null or []).
            // If the CRDT has morph-types, the diff would otherwise see them all as "new" and try to re-add them.
            // If it has none, this still replaces null with [] so the morph-type sync doesn't crash.
            if (projectSnapshot.MorphTypes is null or [])
            {
                var currentCrdtMorphTypes = await crdt.GetMorphTypes().ToArrayAsync();
                projectSnapshot = projectSnapshot with { MorphTypes = currentCrdtMorphTypes };
            }
        }

        // Before anything looks for what is gone. Nobody deleted these, and FieldWorks still has them where they were
        var restoredLate = projectSnapshot is null ? [] : await crdt.RestoreEverybodysLateParts();

        var swaps = new LexemeFormSwaps(crdt, crdtApi, fwdata, fwdataApi as RecordingMiniLcmApi, logger);
        var syncResult = projectSnapshot is null
            ? await ImportInternal(crdtApi, fwdataApi, fwdata.EntryCount)
            : await SyncInternal(crdtApi, fwdataApi, projectSnapshot, crdt, fwdata, swaps, dryRun);

        // last, when both sides have all senses: FieldWorks owns the tree, FW Lite only keeps a copy
        var senseParentChanges = await crdt.CopySenseParents(fwdata.GetSenseParents());
        if (projectSnapshot is not null) syncResult = syncResult with { CrdtChanges = syncResult.CrdtChanges + senseParentChanges.Count };

        syncResult = syncResult with { CrdtChanges = syncResult.CrdtChanges + restoredLate.Length };

        if (!dryRun)
        {
            // a Harmony sync could have brought one in the meantime
            await ServerNeedsUpdateException.ThrowIfNeeded(crdt);
            if (beforeSave is not null) await beforeSave(swaps.GetRecord());
            fwdata.Save();
            return syncResult;
        }

        ((RecordingMiniLcmApi)crdtApi).RunRecords.AddRange(senseParentChanges.Select(change =>
            new RecordingMiniLcmApi.RunRecord(nameof(crdt.CopySenseParents), $"Set parent of sense {change.EntityId} to {change.ParentId?.ToString() ?? "none"}")));
        ((RecordingMiniLcmApi)crdtApi).RunRecords.AddRange(restoredLate.Select(id =>
            new RecordingMiniLcmApi.RunRecord(nameof(crdt.RestoreEverybodysLateParts), $"Restore parts of entry {id}")));
        LogRecordedRun(crdtApi, "crdt");
        LogRecordedRun(fwdataApi, "fwdata");
        return new DryRunSyncResult(syncResult.CrdtChanges, syncResult.FwdataChanges,
            GetRunRecords(crdtApi), GetRunRecords(fwdataApi));
    }

    /// <summary>
    /// Text is looked up by the exact code, so where FieldWorks has pt-BR and we have pt-br, text from FieldWorks looks missing and can be overwritten.
    /// </summary>
    private static async Task VerifyWritingSystemCodes(IMiniLcmApi crdtApi, FwDataMiniLcmApi fwdataApi, ProjectSnapshot? projectSnapshot)
    {
        // Also when nothing is spelled differently: this throws if FieldWorks' text in a writing system can't be read
        var allFwCodes = fwdataApi.GetAllWritingSystemCodes();
        var fwCodes = Codes(await fwdataApi.GetWritingSystems()).ToHashSet();
        var syncedCodes = projectSnapshot is null ? [] : Codes(projectSnapshot.WritingSystems).ToHashSet();
        foreach (var code in Codes(await crdtApi.GetWritingSystems()))
        {
            if (fwCodes.Contains(code)) continue;
            var otherCapitals = allFwCodes.FirstOrDefault(c => c != code && c.Equals(code, StringComparison.OrdinalIgnoreCase));
            if (otherCapitals is null && fwdataApi.HasSettingsForWritingSystem(code)) continue;
            // One that FieldWorks doesn't have yet would get FieldWorks' own spelling
            var fwCode = otherCapitals ?? IetfLanguageTag.Canonicalize(code);
            // FieldWorks had this old code and removed it. If only capitals differ, it can still have the text, in a hidden writing system.
            if (syncedCodes.Contains(code) && !fwCode.Equals(code, StringComparison.OrdinalIgnoreCase)) continue;
            if (fwCode != code) throw new WritingSystemCodeException(code, fwCode);
        }
    }

    /// <summary>
    /// Old projects can have codes that FieldWorks no longer makes, e.g. en-Latn, which it now shortens to en.
    /// If FieldWorks removed such a writing system, it can't be added back.
    /// </summary>
    private static WritingSystems WithoutRemovedOldCodes(WritingSystems crdt, WritingSystems fwdata, WritingSystems synced)
    {
        var removed = Codes(synced).Except(Codes(fwdata)).Where(code => IetfLanguageTag.Canonicalize(code) != code).ToHashSet();
        return new WritingSystems
        {
            Vernacular = [.. crdt.Vernacular.Where(ws => !removed.Contains(ws.WsId.Code))],
            Analysis = [.. crdt.Analysis.Where(ws => !removed.Contains(ws.WsId.Code))],
        };
    }

    /// <summary>
    /// One that FieldWorks has hidden since a sync stays hidden there. FW Lite still shows it, and its texts are still synced.
    /// One that was never synced isn't left out: somebody added it in FW Lite, so FieldWorks shows it.
    /// </summary>
    private static async Task<WritingSystems> WithoutHidden(WritingSystems crdt, WritingSystems fwdata, WritingSystems synced, IMiniLcmApi fwdataApi)
    {
        return new WritingSystems
        {
            Vernacular = await Without(crdt.Vernacular, fwdata.Vernacular, synced.Vernacular),
            Analysis = await Without(crdt.Analysis, fwdata.Analysis, synced.Analysis),
        };

        async Task<WritingSystem[]> Without(WritingSystem[] all, WritingSystem[] shown, WritingSystem[] before)
        {
            var result = new List<WritingSystem>();
            foreach (var ws in all)
            {
                var notShownAnyMore = before.Any(other => other.WsId == ws.WsId) && shown.All(other => other.WsId != ws.WsId);
                // FwData also finds hidden ones here, but not deleted ones
                if (notShownAnyMore && await fwdataApi.GetWritingSystem(ws.WsId, ws.Type) is not null) continue;
                result.Add(ws);
            }
            return [.. result];
        }
    }

    private static IEnumerable<string> Codes(WritingSystems all) => all.Vernacular.Concat(all.Analysis).Select(ws => ws.WsId.Code);

    private async Task<SyncResult> ImportInternal(IMiniLcmApi crdtApi, IMiniLcmApi fwdataApi, int entryCount)
    {
        await miniLcmImport.ImportProject(crdtApi, fwdataApi, entryCount);
        return new SyncResult(entryCount, 0);
    }

    /// <remarks>
    /// The order matters:
    /// <list type="bullet">
    /// <item>Custom field definitions come first, one way: the sync stops there if it would delete texts in FwData.</item>
    /// <item>Per collection, FieldWorks's changes go to the CRDT first. The CRDT is read again after that, or the second diff would undo them.</item>
    /// <item>What entries refer to is synced before the entries, and only then are the entries read: deleting a type takes it off them.</item>
    /// <item>Swapped lexeme forms come before the entries are read, because corrections of an earlier form are written to FwData there.</item>
    /// <item>A correction for something added on both sides reads the CRDT before the first diff, which overwrites the CRDT's values.</item>
    /// <item>Merges of entries and senses are repeated on the other side, not synced as moves and deletes: FieldWorks's before the first diff if <see cref="FwLiteProjectSyncConfig.RepeatFieldWorksMergesInCrdt"/> is on,
    /// and those of the CRDT between the two diffs, because until then only the CRDT knows where what FieldWorks changed goes.</item>
    /// <item>Homograph numbers follow after the entries of each diff, when every entry is there.</item>
    /// <item>The variant types to filter by are read after their own first diff, so types that are new in FieldWorks stay on the links.</item>
    /// <item>Reversal entries come last, one way: by then FieldWorks has unlinked the senses that were deleted in FW Lite. Only the links of restored senses go back.</item>
    /// </list>
    /// </remarks>
    private async Task<SyncResult> SyncInternal(IMiniLcmApi crdtApi, IMiniLcmApi fwdataApi, ProjectSnapshot projectSnapshot, CrdtMiniLcmApi crdt, FwDataMiniLcmApi fwdata, LexemeFormSwaps swaps, bool dryRun)
    {
        // First, because everything else writes to FwData, and this stops the sync if it would delete texts there
        var (customFields, crdtChanges) = await CustomFieldsSync.Start(crdtApi, fwdataApi, projectSnapshot, logger);

        var currentFwDataWritingSystems = await fwdataApi.GetWritingSystems();
        crdtChanges += await WritingSystemSync.Sync(projectSnapshot.WritingSystems, currentFwDataWritingSystems, crdtApi);
        crdtChanges += await KeepFwDataDefaults(currentFwDataWritingSystems, crdtApi);
        var crdtWritingSystems = await crdtApi.GetWritingSystems();
        var writingSystemsForFwData = await WithoutHidden(
            WithoutRemovedOldCodes(crdtWritingSystems, currentFwDataWritingSystems, projectSnapshot.WritingSystems),
            currentFwDataWritingSystems, projectSnapshot.WritingSystems, fwdataApi);
        var fwdataChanges = await WritingSystemSync.Sync(currentFwDataWritingSystems, writingSystemsForFwData, fwdataApi);
        // A dry run doesn't write to FieldWorks, so this would take the edits back
        if (fwdataApi is not RecordingMiniLcmApi)
            crdtChanges += await WritingSystemSync.CopyDetails(crdtWritingSystems, await fwdataApi.GetWritingSystems(), crdtApi);

        var currentFwDataPublications = await fwdataApi.GetPublications().ToArrayAsync();
        crdtChanges += await PublicationSync.Sync(projectSnapshot.Publications, currentFwDataPublications, crdtApi);
        fwdataChanges += await PublicationSync.Sync(currentFwDataPublications, await crdtApi.GetPublications().ToArrayAsync(), fwdataApi);

        var currentFwDataPartsOfSpeech = await fwdataApi.GetPartsOfSpeech().ToArrayAsync();
        crdtChanges += await PartOfSpeechSync.Sync(projectSnapshot.PartsOfSpeech, currentFwDataPartsOfSpeech, crdtApi);
        fwdataChanges += await PartOfSpeechSync.Sync(currentFwDataPartsOfSpeech, await crdtApi.GetPartsOfSpeech().ToArrayAsync(), fwdataApi);

        var currentFwDataSemanticDomains = await fwdataApi.GetSemanticDomains().ToArrayAsync();
        crdtChanges += await SemanticDomainSync.Sync(projectSnapshot.SemanticDomains, currentFwDataSemanticDomains, crdtApi);
        fwdataChanges += await SemanticDomainSync.Sync(currentFwDataSemanticDomains, await crdtApi.GetSemanticDomains().ToArrayAsync(), fwdataApi);

        var currentFwDataComplexFormTypes = await fwdataApi.GetComplexFormTypes().ToArrayAsync();
        crdtChanges += await ComplexFormTypeSync.Sync(projectSnapshot.ComplexFormTypes, currentFwDataComplexFormTypes, crdtApi);
        fwdataChanges += await ComplexFormTypeSync.Sync(currentFwDataComplexFormTypes, await crdtApi.GetComplexFormTypes().ToArrayAsync(), fwdataApi);

        var currentFwDataVariantTypes = await fwdataApi.GetVariantTypes().ToArrayAsync();
        crdtChanges += await VariantTypeSync.Sync(
            WithTypesAddedOnBothSides(projectSnapshot.VariantTypes, currentFwDataVariantTypes, await crdtApi.GetVariantTypes().ToArrayAsync()),
            currentFwDataVariantTypes, crdtApi);
        var currentCrdtVariantTypes = await crdtApi.GetVariantTypes().ToArrayAsync();
        fwdataChanges += await VariantTypeSync.Sync(currentFwDataVariantTypes, currentCrdtVariantTypes, fwdataApi);

        var currentFwDataMorphTypes = await fwdataApi.GetMorphTypes().ToArrayAsync();
        crdtChanges += await MorphTypeSync.Sync(projectSnapshot.MorphTypes, currentFwDataMorphTypes, crdtApi);
        fwdataChanges += await MorphTypeSync.Sync(currentFwDataMorphTypes, await crdtApi.GetMorphTypes().ToArrayAsync(), fwdataApi);

        projectSnapshot = projectSnapshot with
        {
            Entries = ClearDeletedPartsOfSpeech(projectSnapshot.Entries, await fwdataApi.GetPartsOfSpeech().Select(p => p.Id).ToHashSetAsync())
        };

        var (snapshotEntries, swapChanges) = await swaps.Sync(projectSnapshot);
        projectSnapshot = projectSnapshot with { Entries = snapshotEntries };
        crdtChanges += swapChanges.CrdtChanges;
        fwdataChanges += swapChanges.FwdataChanges;

        var currentFwDataEntries = await fwdataApi.GetAllEntries().ToArrayAsync();
        UnresolvedMedia.RemoveNeverUploaded(projectSnapshot.Entries, currentFwDataEntries, fwdata, await crdt.GetNeverUploadedMedia());
        var lateMoves = await LateMoves.Restore(projectSnapshot.Entries, currentFwDataEntries, crdt, crdtApi, customFields.SingleTextFields);
        crdtChanges += lateMoves.Changes;
        var mergeSync = new MergeSync(crdt, fwdata, crdtApi, fwdataApi, logger, customFields.SingleTextFields);
        crdtChanges += await mergeSync.TakeCustomTextsAlong(projectSnapshot.Entries);
        Entry[] syncedEntries, editedFwDataEntries;
        if (config.Value.RepeatFieldWorksMergesInCrdt)
        {
            (syncedEntries, editedFwDataEntries, var repeatedMerges) = await mergeSync.RepeatInCrdt(projectSnapshot.Entries, lateMoves.FwData);
            crdtChanges += repeatedMerges;
        }
        else (syncedEntries, editedFwDataEntries) = await mergeSync.WithWhatLiteChangedInMerged(projectSnapshot.Entries, lateMoves.FwData);
        var keptEntries = await mergeSync.WithWhatLiteMergedInto(syncedEntries, editedFwDataEntries);
        var (mergedSyncedEntries, mergedFwDataEntries) = await mergeSync.WithMergesOfLite(
            await WithVariantsAddedOnBothSides(syncedEntries, keptEntries, crdtApi), keptEntries);
        // CRDT links can have a type nobody knows. FwData can't, so it would be synced again every time
        var knownVariantTypes = currentFwDataVariantTypes.Concat(currentCrdtVariantTypes).Select(t => t.Id).ToHashSet();
        var newInMerged = new NewInMerged(crdt, crdtApi, customFields.SingleTextFields);
        await newInMerged.Start(mergeSync.MergesInFieldWorks);
        crdtChanges += await crdt.CollectCustomFieldTexts(() => EntrySync.SyncFull(
            HomographSync.WithoutNumbers(WithoutOtherVariantTypes(mergedSyncedEntries, knownVariantTypes)),
            HomographSync.WithoutNumbers(mergedFwDataEntries), crdtApi, treeIsArrangedLater: true));
        crdtChanges += await newInMerged.TakeAlong(projectSnapshot.Entries, mergeSync.MergesInFieldWorks);
        var (crdtEntries, numberChanges) = await HomographSync.ToCrdt(projectSnapshot.Entries, currentFwDataEntries, await crdtApi.GetAllEntries().ToArrayAsync(),
            fwdata.HomographWritingSystem, crdtApi);
        crdtChanges += numberChanges;

        await RemoveDeletedReferences(crdtEntries, crdtApi);
        // Before the merges are repeated in FieldWorks, which joins the texts of the merged ones
        customFields.KeepTextsThatCrdtDidNotTake(mergedFwDataEntries, crdtEntries);
        // While FwData still has the links of what it deletes or merges next
        var reversalLinks = new ReversalLinks(crdt, fwdata, currentFwDataEntries, crdtEntries);
        var merged = await mergeSync.RepeatInFwData(syncedEntries, currentFwDataEntries, crdtEntries);
        fwdataChanges += merged.Changes;
        crdtChanges += await RepeatedTranslationIds.Replace(merged.FwData, merged.Crdt, crdtApi);
        UnresolvedMedia.UseFwDataValues(merged.Crdt, merged.FwData, fwdata);
        // Both sides get the order that fits FieldWorks' tree, so that moving senses in FW Lite never changes the tree
        var senseTree = new SenseTree(merged.FwData);
        var senseIdsInCrdt = crdtEntries.SelectMany(e => e.Senses).Select(s => s.Id).ToHashSet();
        bool IsInCrdt(Sense sense) => senseIdsInCrdt.Contains(sense.Id);
        foreach (var entry in merged.Crdt)
        {
            var arranged = senseTree.Arrange(entry);
            // a merge that FieldWorks refused leaves senses that only FieldWorks has
            crdtChanges += await EntrySync.ReorderSenses(entry with { Senses = [.. entry.Senses.Where(IsInCrdt)] }, [.. arranged.Where(IsInCrdt)], senseTree.Subsenses(entry), crdtApi);
            entry.Senses = arranged;
        }
        if (!dryRun) fwdata.PrepareSenseTree(senseTree.LeavingSenses(merged.Crdt), senseTree.RestoredSubsenses(merged.Crdt));
        // FwData links can have a type that is deleted in the CRDT, but protected in FwData. It must stay on them, because it comes back
        var crdtVariantTypes = currentCrdtVariantTypes.Select(t => t.Id).ToHashSet();
        fwdataChanges += await EntrySync.SyncFull(HomographSync.WithoutNumbers(WithoutOtherVariantTypes(merged.FwData, crdtVariantTypes)),
            HomographSync.WithoutNumbers(WithoutOtherVariantTypes(merged.Crdt, crdtVariantTypes)), fwdataApi);
        if (!dryRun)
        {
            var numbers = await HomographSync.ToFwData(crdtEntries, crdtApi, fwdata);
            crdtChanges += numbers.CrdtChanges;
            fwdataChanges += numbers.FwDataChanges;
        }

        // Last and one way, FieldWorks to FW Lite, except for the links of restored senses
        var (fwDataReversalEntries, unreadIds, relinked) = await reversalLinks.Restore(merged.Crdt, fwdataApi as RecordingMiniLcmApi);
        fwdataChanges += relinked;
        crdtChanges += await ReversalEntrySync.Sync(fwDataReversalEntries, unreadIds, crdtApi, reversalLinks.ReadCrdt);

        return new SyncResult(crdtChanges, fwdataChanges, merged.Refused);
    }

    /// <summary>
    /// CRDT entries keep their complex form types and publications when those are deleted, but FwData can't add a deleted one.
    /// The next sync removes them from CRDT, because FwData's entry doesn't have them.
    /// </summary>
    private static async Task RemoveDeletedReferences(Entry[] entries, IMiniLcmApi crdtApi)
    {
        var complexFormTypeIds = await crdtApi.GetComplexFormTypes().Select(t => t.Id).ToHashSetAsync();
        var publicationIds = await crdtApi.GetPublications().Select(p => p.Id).ToHashSetAsync();
        foreach (var entry in entries)
        {
            entry.ComplexFormTypes.RemoveAll(t => !complexFormTypeIds.Contains(t.Id));
            entry.PublishIn.RemoveAll(p => !publicationIds.Contains(p.Id));
        }
    }

    /// <summary>
    /// When both sides added the same link since the last sync, the CRDT keeps its own, and its values would overwrite FieldWorks's.
    /// So this takes the CRDT's as the last synced link, but only what FieldWorks has too: the first diff then brings FieldWorks's
    /// values to the CRDT, and the second one what only the CRDT has to FieldWorks.
    /// The CRDT also keeps its own when it was added offline before the synced one: then it has another id than in the snapshot.
    /// </summary>
    private static async Task<Entry[]> WithVariantsAddedOnBothSides(Entry[] snapshot, Entry[] fwData, IMiniLcmApi crdtApi)
    {
        var fwDataEntries = fwData.Where(e => e.VariantOf.Count > 0).ToDictionary(e => e.Id);
        if (fwDataEntries.Count == 0) return snapshot;
        var crdtLinks = (await crdtApi.GetEntriesByIds(fwDataEntries.Keys)).SelectMany(e => e.VariantOf).ToDictionary(v => v.Ends());
        return [.. snapshot.Select(entry =>
        {
            if (!fwDataEntries.TryGetValue(entry.Id, out var fwDataEntry)) return entry;
            var links = entry.VariantOf.ToDictionary(v => v.Ends());
            foreach (var fwDataLink in fwDataEntry.VariantOf)
            {
                if (!crdtLinks.TryGetValue(fwDataLink.Ends(), out var crdtLink)) continue;
                if (links.TryGetValue(fwDataLink.Ends(), out var synced) && synced.MaybeId == crdtLink.MaybeId) continue;
                links[fwDataLink.Ends()] = VariantSync.WithOnlyWhatBothHave(crdtLink, fwDataLink);
            }
            return entry with { VariantOf = [.. links.Values] };
        })];
    }

    private static VariantType[] WithTypesAddedOnBothSides(VariantType[] snapshot, VariantType[] fwData, VariantType[] crdt)
    {
        var added = from fwDataType in fwData.ExceptBy(snapshot.Select(t => t.Id), t => t.Id)
                    join crdtType in crdt on fwDataType.Id equals crdtType.Id
                    select crdtType with { Name = new(crdtType.Name.Values.Where(n => fwDataType.Name.Values.ContainsKey(n.Key)).ToDictionary()) };
        return [.. snapshot, .. added];
    }

    private static Entry[] WithoutOtherVariantTypes(Entry[] entries, HashSet<Guid> types)
    {
        return [.. entries.Select(e => e.VariantOf.Concat(e.Variants).All(v => v.Types.All(t => types.Contains(t.Id)))
            ? e
            : e with { VariantOf = [.. e.VariantOf.Select(Filtered)], Variants = [.. e.Variants.Select(Filtered)] })];

        Variant Filtered(Variant variant) => variant with { Types = [.. variant.Types.Where(t => types.Contains(t.Id))] };
    }

    /// <summary>
    /// The first writing system is FieldWorks' default. One that FieldWorks doesn't show (hidden or removed there)
    /// must not be the default here, or become it there when it's shown again, so it goes behind the first one that is shown.
    /// </summary>
    private static async Task<int> KeepFwDataDefaults(WritingSystems fwData, IMiniLcmApi crdtApi)
    {
        var crdt = await crdtApi.GetWritingSystems();
        return await Keep(fwData.Vernacular, crdt.Vernacular) + await Keep(fwData.Analysis, crdt.Analysis);

        async Task<int> Keep(WritingSystem[] shown, WritingSystem[] all)
        {
            var first = all.FirstOrDefault(ws => shown.Any(other => other.WsId == ws.WsId));
            if (first is null || first == all[0]) return 0;
            await crdtApi.MoveWritingSystem(first.WsId, first.Type, new BetweenPosition<WritingSystemId?>(null, all[0].WsId));
            return 1;
        }
    }

    private void LogRecordedRun(IMiniLcmApi api, string type)
    {
        if (api is not RecordingMiniLcmApi recorder) return;
        foreach (var dryRunRecord in recorder.RunRecords)
        {
            logger.LogInformation($"Dry run {type} record: {dryRunRecord.Method} {dryRunRecord.Description}");
        }

        logger.LogInformation($"Dry run {type} changes: {recorder.RunRecords.Count}");
    }

    /// <summary>
    /// Deleting a part of speech already cleared it on the senses in both projects.
    /// Without clearing it here too, that would look like an edit in FwData and overwrite the sense's new part of speech in CRDT.
    /// </summary>
    private static Entry[] ClearDeletedPartsOfSpeech(Entry[] snapshotEntries, HashSet<Guid> partOfSpeechIds)
    {
        return [.. snapshotEntries.Select(entry => entry.Senses.Any(HasDeletedPartOfSpeech)
            ? entry with { Senses = [.. entry.Senses.Select(ClearIfDeleted)] }
            : entry)];

        bool HasDeletedPartOfSpeech(Sense sense) => sense.PartOfSpeechId is { } id && !partOfSpeechIds.Contains(id);

        Sense ClearIfDeleted(Sense sense)
        {
            if (!HasDeletedPartOfSpeech(sense)) return sense;
            var copy = sense.Copy();
            copy.PartOfSpeechId = null;
            copy.PartOfSpeech = null;
            return copy;
        }
    }

    private List<RecordingMiniLcmApi.RunRecord> GetRunRecords(IMiniLcmApi api)
    {
        return ((RecordingMiniLcmApi)api).RunRecords;
    }
}
