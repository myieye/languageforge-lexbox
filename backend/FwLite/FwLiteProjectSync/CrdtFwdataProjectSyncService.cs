using System.Diagnostics;
using FwDataMiniLcmBridge;
using FwDataMiniLcmBridge.Api;
using LcmCrdt;
using LexCore.Sync;
using Microsoft.Extensions.Logging;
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
    FwDataFactory fwDataFactory)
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

    /// <param name="beforeSave">Called when everything is merged, before FwData is saved. Not called in a dry run.</param>
    public virtual async Task<SyncResult> Sync(IMiniLcmApi crdtApi, FwDataMiniLcmApi fwdataApi, ProjectSnapshot projectSnapshot, bool dryRun = false,
        Func<Task>? beforeSave = null)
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

    private async Task<SyncResult> SyncOrImportInternal(IMiniLcmApi crdtApi, IMiniLcmApi fwdataApi, bool dryRun, ProjectSnapshot? projectSnapshot, Func<Task>? beforeSave = null)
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
        crdtApi = validationWrapperFactory.Create(crdtApi);
        fwdataApi = validationWrapperFactory.Create(fwdataApi);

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

        var syncResult = projectSnapshot is null
            ? await ImportInternal(crdtApi, fwdataApi, fwdata.EntryCount)
            : await SyncInternal(crdtApi, fwdataApi, projectSnapshot);

        if (!dryRun)
        {
            // a Harmony sync could have brought one in the meantime
            await ServerNeedsUpdateException.ThrowIfNeeded(crdt);
            if (beforeSave is not null) await beforeSave();
            fwdata.Save();
            return syncResult;
        }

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

    private static IEnumerable<string> Codes(WritingSystems all) => all.Vernacular.Concat(all.Analysis).Select(ws => ws.WsId.Code);

    private async Task<SyncResult> ImportInternal(IMiniLcmApi crdtApi, IMiniLcmApi fwdataApi, int entryCount)
    {
        await miniLcmImport.ImportProject(crdtApi, fwdataApi, entryCount);
        return new SyncResult(entryCount, 0);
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

    private async Task<SyncResult> SyncInternal(IMiniLcmApi crdtApi, IMiniLcmApi fwdataApi, ProjectSnapshot projectSnapshot)
    {
        var currentFwDataWritingSystems = await fwdataApi.GetWritingSystems();
        var crdtChanges = await WritingSystemSync.Sync(projectSnapshot.WritingSystems, currentFwDataWritingSystems, crdtApi);
        var writingSystemsForFwData = await WithoutHidden(
            WithoutRemovedOldCodes(await crdtApi.GetWritingSystems(), currentFwDataWritingSystems, projectSnapshot.WritingSystems),
            currentFwDataWritingSystems, projectSnapshot.WritingSystems, fwdataApi);
        var fwdataChanges = await WritingSystemSync.Sync(currentFwDataWritingSystems, writingSystemsForFwData, fwdataApi);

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

        var currentFwDataMorphTypes = await fwdataApi.GetMorphTypes().ToArrayAsync();
        crdtChanges += await MorphTypeSync.Sync(projectSnapshot.MorphTypes, currentFwDataMorphTypes, crdtApi);
        fwdataChanges += await MorphTypeSync.Sync(currentFwDataMorphTypes, await crdtApi.GetMorphTypes().ToArrayAsync(), fwdataApi);

        var currentFwDataEntries = await fwdataApi.GetAllEntries().ToArrayAsync();
        crdtChanges += await EntrySync.SyncFull(projectSnapshot.Entries, currentFwDataEntries, crdtApi);
        var crdtEntries = await crdtApi.GetAllEntries().ToArrayAsync();
        await RemoveDeletedReferences(crdtEntries, crdtApi);
        fwdataChanges += await EntrySync.SyncFull(currentFwDataEntries, crdtEntries, fwdataApi);

        return new SyncResult(crdtChanges, fwdataChanges);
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

    private void LogRecordedRun(IMiniLcmApi api, string type)
    {
        if (api is not RecordingMiniLcmApi recorder) return;
        foreach (var dryRunRecord in recorder.RunRecords)
        {
            logger.LogInformation($"Dry run {type} record: {dryRunRecord.Method} {dryRunRecord.Description}");
        }

        logger.LogInformation($"Dry run {type} changes: {recorder.RunRecords.Count}");
    }

    private List<RecordingMiniLcmApi.RunRecord> GetRunRecords(IMiniLcmApi api)
    {
        return ((RecordingMiniLcmApi)api).RunRecords;
    }
}
