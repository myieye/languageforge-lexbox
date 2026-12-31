using System.Diagnostics;
using FwDataMiniLcmBridge;
using FwDataMiniLcmBridge.Api;
using LcmCrdt;
using LexCore.Sync;
using Microsoft.Extensions.Logging;
using MiniLcm;
using MiniLcm.SyncHelpers;
using MiniLcm.Validators;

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
        fwdata.ReadCustomFieldValues = true;

        // Project snapshot logic/handling is done outside of this class so that Sync vs Import is explicit.
        // We still choose to explicitly verify a consistent state to avoid accidental misuse.
        var hasSyncedSuccessfully = ProjectSnapshotService.HasSyncedSuccessfully(fwdata.Project);
        if (hasSyncedSuccessfully != (projectSnapshot is not null))
        {
            activity?.SetStatus(ActivityStatusCode.Error, "Project sync state does not match presence of snapshot.");
            throw new InvalidOperationException("Project sync state does not match presence of snapshot.");
        }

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
        var syncResult = projectSnapshot is null
            ? await ImportInternal(crdtApi, fwdataApi, fwdata.EntryCount)
            : await SyncInternal(crdtApi, fwdataApi, projectSnapshot, crdt, fwdata);

        syncResult = syncResult with { CrdtChanges = syncResult.CrdtChanges + restoredLate.Length };
        if (!dryRun)
        {
            if (beforeSave is not null) await beforeSave();
            fwdata.Save();
            return syncResult;
        }

        ((RecordingMiniLcmApi)crdtApi).RunRecords.AddRange(restoredLate.Select(id =>
            new RecordingMiniLcmApi.RunRecord(nameof(crdt.RestoreEverybodysLateParts), $"Restore parts of entry {id}")));
        LogRecordedRun(crdtApi, "crdt");
        LogRecordedRun(fwdataApi, "fwdata");
        return new DryRunSyncResult(syncResult.CrdtChanges, syncResult.FwdataChanges,
            GetRunRecords(crdtApi), GetRunRecords(fwdataApi));
    }

    private async Task<SyncResult> ImportInternal(IMiniLcmApi crdtApi, IMiniLcmApi fwdataApi, int entryCount)
    {
        await miniLcmImport.ImportProject(crdtApi, fwdataApi, entryCount);
        return new SyncResult(entryCount, 0);
    }

    private async Task<SyncResult> SyncInternal(IMiniLcmApi crdtApi, IMiniLcmApi fwdataApi, ProjectSnapshot projectSnapshot, CrdtMiniLcmApi crdt, FwDataMiniLcmApi fwdata)
    {
        // First, because everything else writes to FwData, and this stops the sync if it would delete texts there
        var (customFields, crdtChanges) = await CustomFieldsSync.Start(crdtApi, fwdataApi, projectSnapshot, logger);

        var currentFwDataWritingSystems = await fwdataApi.GetWritingSystems();
        crdtChanges += await WritingSystemSync.Sync(projectSnapshot.WritingSystems, currentFwDataWritingSystems, crdtApi);
        var fwdataChanges = await WritingSystemSync.Sync(currentFwDataWritingSystems, await crdtApi.GetWritingSystems(), fwdataApi);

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
        UnresolvedMedia.RemoveNeverUploaded(projectSnapshot.Entries, currentFwDataEntries, fwdata, await crdt.GetNeverUploadedMedia());
        crdtChanges += await EntrySync.SyncFull(projectSnapshot.Entries, currentFwDataEntries, crdtApi);
        var currentCrdtEntries = await crdtApi.GetAllEntries().ToArrayAsync();
        customFields.KeepTextsThatCrdtDidNotTake(currentFwDataEntries, currentCrdtEntries);
        UnresolvedMedia.UseFwDataValues(currentCrdtEntries, currentFwDataEntries, fwdata);
        fwdataChanges += await EntrySync.SyncFull(currentFwDataEntries, currentCrdtEntries, fwdataApi);

        return new SyncResult(crdtChanges, fwdataChanges);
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
