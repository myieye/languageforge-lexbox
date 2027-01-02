using System.Collections.Concurrent;
using System.Diagnostics;
using System.Threading.Channels;
using FwDataMiniLcmBridge;
using FwDataMiniLcmBridge.Api;
using FwHeadless.Media;
using FwLiteProjectSync;
using LcmCrdt;
using LcmCrdt.Merging;
using LcmCrdt.MediaServer;
using LcmCrdt.RemoteSync;
using LcmCrdt.Utils;
using LexCore.Sync;
using LexCore.Utils;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;
using MiniLcm;
using SIL.Harmony;
using SIL.Lexicon;

namespace FwHeadless.Services;

public enum QueueJobResult
{
    Queued,
    AlreadyQueued,
    // A sync must not race a project that's still being created; the caller should retry later
    ProjectBeingCreated,
    // The running sync may already have read the repo before the caller's changes arrived; the caller should retry once it finishes
    SyncAlreadyRunning,
    QueueFull,
}

public class SyncHostedService(IServiceProvider services, ILogger<SyncHostedService> logger, IMemoryCache memoryCache) : BackgroundService
{
    private readonly Channel<Guid> _projectsToSync = Channel.CreateUnbounded<Guid>();

    // Projects with a sync queued or running, or currently being created and populated with an initial .fwdata file.
    // Creations are tracked here (not just in ProjectCreationService) so a sync job can't be queued for a project
    // mid-creation and race on the same fw/ folder and repo. Keeping both in one dictionary means a single atomic
    // TryAdd/GetOrAdd decides who gets the project, so no lock is needed (this requires that SyncHostedService be a singleton).
    private readonly ConcurrentDictionary<Guid, ProjectJob> _projectJobs = new();

    /// <summary>
    /// Exactly one of <see cref="Sync"/> or <see cref="Creation"/> is set, or neither for <see cref="TryReserve"/>. The TaskCompletionSource carries the
    /// outcome to anyone long-polling AwaitSyncFinished or AwaitCreationFinished.
    /// <see cref="SyncStarted"/> distinguishes a queued sync (which will pick up any changes made before it starts)
    /// from a running one (which might not).
    /// </summary>
    private record ProjectJob(
        TaskCompletionSource<SyncJobResult>? Sync,
        TaskCompletionSource<ProjectCreationStatus>? Creation,
        bool SyncStarted = false)
    {
        // RunContinuationsAsynchronously so a long-polling awaiter's continuation can't run inline on
        // the thread that finished the sync or creation.
        public static ProjectJob ForSync() =>
            new(new TaskCompletionSource<SyncJobResult>(TaskCreationOptions.RunContinuationsAsynchronously), null);

        public static ProjectJob ForCreation() =>
            new(null, new TaskCompletionSource<ProjectCreationStatus>(TaskCreationOptions.RunContinuationsAsynchronously));

        // To someone who wants to sync, it's the same as a running sync
        public static ProjectJob ForReservation() => new(null, null, SyncStarted: true);
    }

    private TaskCompletionSource<SyncJobResult>? GetSyncJob(Guid projectId) =>
        _projectJobs.TryGetValue(projectId, out var job) ? job.Sync : null;

    private TaskCompletionSource<ProjectCreationStatus>? GetCreationJob(Guid projectId) =>
        _projectJobs.TryGetValue(projectId, out var job) ? job.Creation : null;

    // Only removes the entry if it's still the given job, so ending one kind of job can never clear the other kind
    private bool TryRemoveJob(Guid projectId, ProjectJob job) => _projectJobs.TryRemove(KeyValuePair.Create(projectId, job));

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        DeleteUnrecordedMerges();
        await foreach (var projectId in _projectsToSync.Reader.ReadAllAsync(stoppingToken))
        {
            MarkSyncStarted(projectId);
            using var activity = FwHeadlessActivitySource.Value.StartActivity("SyncHostedService.ExecuteAsync");
            activity?.SetTag("app.project_id", projectId);
            await using var scope = services.CreateAsyncScope();
            var syncWorker = ActivatorUtilities.CreateInstance<SyncWorker>(scope.ServiceProvider, projectId);
            SyncJobResult result;
            try
            {
                result = await syncWorker.ExecuteSync(stoppingToken);
                logger.LogInformation("Sync job result: {Result}", result);
            }
            catch (Exception e)
            {
                activity?.AddException(e);
                logger.LogError(e, "Sync job failed");
                result = new SyncJobResult(SyncJobStatusEnum.UnknownError, e.ToString());
            }

            if (result.Error is not null)
            {
                activity?.SetStatus(ActivityStatusCode.Error, $"Sync job failed: {result.Error}");
            }

            // Give clients a bit more time to poll the status
            CacheRecentSyncResult(projectId, result);
            if (_projectJobs.TryGetValue(projectId, out var job) && job.Sync is { } tcs && TryRemoveJob(projectId, job))
                tcs.TrySetResult(result);
            // Only our own database has what was merged, so it's up to the scheduler to try again
            if (result.Status == SyncJobStatusEnum.CrdtSyncFailed)
                services.GetRequiredService<HarmonySyncScheduler>().RequestSync(projectId);
        }
    }

    /// <summary>What is left of merges that were killed. A project may not be synced again for months.</summary>
    private void DeleteUnrecordedMerges()
    {
        try
        {
            using var scope = services.CreateScope();
            var config = scope.ServiceProvider.GetRequiredService<IOptions<FwHeadlessConfig>>().Value;
            var pendingMergeService = scope.ServiceProvider.GetRequiredService<PendingMergeService>();
            foreach (var projectId in config.HeadlessHarmonyProjectIds())
                pendingMergeService.DeleteUnrecorded(config.GetFwDataProject(projectId));
        }
        catch (Exception e)
        {
            // Must not keep FwHeadless from starting. The next start or sync tries again
            logger.LogWarning(e, "Failed to delete unfinished merges");
        }
    }

    // QueueJob never modifies an existing sync entry, and only ExecuteAsync removes one, so nothing can race this update
    internal void MarkSyncStarted(Guid projectId)
    {
        if (_projectJobs.TryGetValue(projectId, out var job) && job.Sync is not null)
            _projectJobs.TryUpdate(projectId, job with { SyncStarted = true }, job);
    }

    public virtual bool IsJobQueuedOrRunning(Guid projectId)
    {
        return _projectJobs.ContainsKey(projectId);
    }

    /// <summary>
    /// Reserves a project for creation-and-population, blocking a concurrent creation or sync of the
    /// same project. Returns false if a sync is already queued/running or another creation is in flight.
    /// Pair with <see cref="EndProjectCreation"/> in a finally block.
    /// </summary>
    public bool TryStartProjectCreation(Guid projectId)
    {
        return _projectJobs.TryAdd(projectId, ProjectJob.ForCreation());
    }

    /// <summary>
    /// Releases the reservation and publishes the outcome to pollers. Must be called on every exit path
    /// from a creation, or an AwaitCreationFinished caller waits until its own token trips.
    /// </summary>
    public void EndProjectCreation(Guid projectId, ProjectCreationStatus result)
    {
        // Cache before removing the reservation, so a poller that sees "not in flight" always finds the
        // result waiting for it rather than a gap.
        CacheRecentCreationResult(projectId, result);
        if (_projectJobs.TryGetValue(projectId, out var job) && job.Creation is { } tcs && TryRemoveJob(projectId, job))
            tcs.TrySetResult(result);
    }

    /// <summary>
    /// Keeps the project from being synced or created until the result is disposed.
    /// Returns null if a sync is queued or running, or if something else has reserved the project.
    /// </summary>
    public IDisposable? TryReserve(Guid projectId)
    {
        var reservation = ProjectJob.ForReservation();
        return _projectJobs.TryAdd(projectId, reservation) ? Defer.Action(() => TryRemoveJob(projectId, reservation)) : null;
    }

    public bool IsProjectBeingCreated(Guid projectId) => GetCreationJob(projectId) is not null;

    public async Task<SyncJobResult?> AwaitSyncFinished(Guid projectId, CancellationToken cancellationToken)
    {
        if (GetSyncJob(projectId) is { } tcs)
            return await tcs.Task.WaitAsync(cancellationToken);
        return TryGetRecentSyncResult(projectId);
    }

    /// <summary>
    /// Waits for an in-flight creation to finish. Returns the recent result if one just finished, or
    /// null when this FwHeadless has no record of a creation for the project (the caller should then
    /// derive the status from durable state instead).
    /// </summary>
    public async Task<ProjectCreationStatus?> AwaitCreationFinished(Guid projectId, CancellationToken cancellationToken)
    {
        if (GetCreationJob(projectId) is { } tcs)
            return await tcs.Task.WaitAsync(cancellationToken);
        return TryGetRecentCreationResult(projectId);
    }

    public ProjectCreationStatus? TryGetRecentCreationResult(Guid projectId)
    {
        return memoryCache.Get<ProjectCreationStatus>($"CreationResult|{projectId}");
    }

    private void CacheRecentCreationResult(Guid projectId, ProjectCreationStatus result)
    {
        // Longer than the sync equivalent's 30s: a caller whose own request timed out partway through a
        // creation should still be able to come back and learn how it ended.
        memoryCache.Set($"CreationResult|{projectId}", result, TimeSpan.FromMinutes(5));
    }

    public QueueJobResult QueueJob(Guid projectId)
    {
        var newJob = ProjectJob.ForSync();
        var job = _projectJobs.GetOrAdd(projectId, newJob);
        //don't sync a project while it's still being created and populated with initial .fwdata (would race on the repo)
        if (job.Creation is not null)
        {
            logger.LogInformation("Project {ProjectId} is being created, not queueing a sync job", projectId);
            return QueueJobResult.ProjectBeingCreated;
        }
        //will only queue job if it's not already queued
        if (!ReferenceEquals(job, newJob))
        {
            if (job.SyncStarted)
            {
                logger.LogInformation("Project {ProjectId} is already syncing, not queueing another sync job", projectId);
                return QueueJobResult.SyncAlreadyRunning;
            }
            logger.LogInformation("Project {ProjectId} is already queued", projectId);
            return QueueJobResult.AlreadyQueued;
        }

        if (!_projectsToSync.Writer.TryWrite(projectId))
        {
            logger.LogError("Failed to queue sync job for project {ProjectId}, the channel is full", projectId);
            TryRemoveJob(projectId, newJob);
            return QueueJobResult.QueueFull;
        }

        logger.LogInformation("Queued sync job for project {ProjectId}", projectId);
        return QueueJobResult.Queued;
    }

    private void CacheRecentSyncResult(Guid projectId, SyncJobResult result)
    {
        memoryCache.Set($"SyncResult|{projectId}", result, TimeSpan.FromSeconds(30));
    }

    private SyncJobResult? TryGetRecentSyncResult(Guid projectId)
    {
        return memoryCache.Get<SyncJobResult>($"SyncResult|{projectId}");
    }
}

public class SyncWorker(
    Guid projectId,
    ILogger<SyncWorker> logger,
    IServiceProvider services,
    ISendReceiveService srService,
    IOptions<FwHeadlessConfig> config,
    FwDataFactory fwDataFactory,
    CrdtProjectsService projectsService,
    IProjectLookupService projectLookupService,
    ISyncJobStatusService syncStatusService,
    CrdtFwdataProjectSyncService syncService,
    ProjectSnapshotService projectSnapshotService,
    PendingMergeService pendingMergeService,
    CrdtHttpSyncService crdtHttpSyncService,
    IHttpClientFactory httpClientFactory,
    MediaFileService mediaFileService,
    IProjectMetadataService metadataService
)
{
    public async Task<SyncJobResult> ExecuteSync(CancellationToken stoppingToken, bool onlyHarmony = false)
    {
        try
        {
            return await ExecuteSyncInternal(stoppingToken, onlyHarmony);
        }
        catch (UnreadableFwDataException e)
        {
            logger.LogError(e, "The sync stopped because the FieldWorks project can't be read completely");
            return new SyncJobResult(SyncJobStatusEnum.ProjectIncompatible, $"{e.Message} Nothing was synced. After the repair, use Send/Receive in FieldWorks and sync again.");
        }
        catch (UnreadablePendingMergeException e)
        {
            // Its message is for an admin of the server
            logger.LogError(e, "The sync stopped because the record of the last merge can't be read");
            return new SyncJobResult(SyncJobStatusEnum.ProjectIncompatible,
                "Nothing was synced, because the last sync of this project was interrupted and its record is damaged. Nothing was deleted. Please ask a Lexbox admin for help.");
        }
    }

    private async Task<SyncJobResult> ExecuteSyncInternal(CancellationToken stoppingToken, bool onlyHarmony)
    {
        using var activity = FwHeadlessActivitySource.Value.StartActivity();
        activity?.SetTag("app.project_id", projectId);
        logger.LogInformation("About to execute sync request for {projectId}", projectId);

        syncStatusService.StartSyncing(projectId);
        using var stopSyncing = Defer.Action(() => syncStatusService.StopSyncing(projectId));
        // every commit this merge writes carries FieldWorks' changes
        using var stampFieldWorks = StampFieldWorks(services);

        var projectCode = await projectLookupService.GetProjectCode(projectId);
        if (projectCode is null)
        {
            logger.LogError("Project ID {projectId} not found", projectId);
            activity?.SetStatus(ActivityStatusCode.Error, "Project not found");
            return new SyncJobResult(SyncJobStatusEnum.ProjectNotFound, $"Project {projectId} not found");
        }

        activity?.SetTag("app.project_code", projectCode);

        logger.LogInformation("Project code is {projectCode}", projectCode);
        //if we can't sync with lexbox fail fast
        if (!await crdtHttpSyncService.TestAuth(httpClientFactory.CreateClient(FwHeadlessKernel.LexboxHttpClientName)))
        {
            logger.LogError("Unable to authenticate with Lexbox");
            activity?.SetStatus(ActivityStatusCode.Error, "Unable to authenticate with Lexbox");
            return new SyncJobResult(SyncJobStatusEnum.UnableToAuthenticate, "Unable to authenticate with Lexbox");
        }

        // Check if project is blocked (defensive check in case it was blocked while waiting in queue)
        var blockInfo = await metadataService.GetSyncBlockedInfoAsync(projectId);
        if (blockInfo?.IsBlocked == true)
        {
            logger.LogInformation("Project {projectId} is blocked from syncing. Reason: {Reason}", projectId, blockInfo.Reason);
            activity?.SetStatus(ActivityStatusCode.Ok, $"Project blocked from sync: {blockInfo.Reason}");
            return new SyncJobResult(SyncJobStatusEnum.SyncBlocked, $"Project is blocked from syncing. Reason: {blockInfo.Reason}");
        }

        var projectFolder = config.Value.GetProjectFolder(projectCode, projectId);
        if (!Directory.Exists(projectFolder)) Directory.CreateDirectory(projectFolder);

        var crdtFile = config.Value.GetCrdtFile(projectCode, projectId);
        var fwDataProject = config.Value.GetFwDataProject(projectCode, projectId);
        logger.LogDebug("crdtFile: {crdtFile}", crdtFile);
        logger.LogDebug("fwDataFile: {fwDataFile}", fwDataProject.FilePath);

        FwDataMiniLcmApi? fwdataApi;
        try
        {
            fwdataApi = await SetupFwData(fwDataProject, projectCode, onlyHarmony);
        }
        catch (SendReceiveException e)
        {
            if (e.Result.RollbackDetected)
            {
                await metadataService.BlockFromSyncAsync(projectId, "Rollback detected during Send/Receive");
                return new SyncJobResult(SyncJobStatusEnum.SyncBlocked, "Project blocked due to rollback");
            }
            activity?.SetStatus(ActivityStatusCode.Error, "Send/Receive failed before CRDT sync");
            return new SyncJobResult(SyncJobStatusEnum.SendReceiveFailed, e.Message);
        }
        catch (InvalidFwDataProjectException e)
        {
            activity?.SetStatus(ActivityStatusCode.Error, e.Message);
            return new SyncJobResult(SyncJobStatusEnum.ProjectIncompatible, e.Message);
        }
        await using var deferCloseFwData = fwDataFactory.DeferCloseAsync(fwDataProject);
        //always do this as existing projects need to run this even if they didn't S&R due to no pending changes
        //except in a Harmony sync after a reset: a repo that wasn't checked yet may be older, and files that it doesn't have would be deleted for everyone
        var syncMedia = !onlyHarmony || await metadataService.GetRepoResetAsync(projectId) is null;
        if (syncMedia) await mediaFileService.SyncMediaFiles(fwdataApi.Cache);

        var crdtProject = await SetupCrdtProject(crdtFile,
            projectLookupService,
            projectId,
            projectsService,
            projectFolder,
            fwdataApi.ProjectId,
            config.Value.LexboxUrl);

        var miniLcmApi = (CrdtMiniLcmApi)await services.OpenCrdtProject(crdtProject);
        var crdtSyncService = services.GetRequiredService<CrdtSyncService>();

        // If the last merge was successful, we can sync the Harmony project, otherwise we risk pushing a partial sync
        if (ProjectSnapshotService.HasSyncedSuccessfully(fwDataProject) || onlyHarmony)
        {
            await crdtSyncService.SyncHarmonyProject();
        }
        // Before the next merge, which would otherwise start from a database and a snapshot without it
        if (!onlyHarmony && await pendingMergeService.Get(fwDataProject) is { } sentMerge)
        {
            if (await PublishAndFinish(sentMerge, fwDataProject) is { } failure) return failure;
        }
        ProjectSnapshot? projectSnapshot = null;
        async Task<ProjectSnapshot?> GetSnapshot() => projectSnapshot ??= await projectSnapshotService.GetProjectSnapshot(fwdataApi.Project);
        // The sync service checks this too. But also the media sync can delete what only looks unused
        var skippedChange = await miniLcmApi.FindSkippedChange();
        if (skippedChange is null)
        {
            if (syncMedia)
            {
                await mediaFileService.SyncMediaFiles(projectId, services.GetRequiredService<LcmMediaService>(),
                    new MediaInUse(miniLcmApi, fwdataApi, GetSnapshot));
            }
        }
        else if (!onlyHarmony)
        {
            return ServerNeedsUpdate(new ServerNeedsUpdateException(skippedChange));
        }

        if (onlyHarmony)
        {
            // Getting this far allows us to restore a reset project, so we can regenerate a snapshot from it
            activity?.SetStatus(ActivityStatusCode.Ok, "Only Harmony sync requested, skipping Mercurial/Crdt sync");
            return new SyncJobResult(SyncJobStatusEnum.SuccessHarmonyOnly, "Only Harmony sync requested, skipping Mercurial/Crdt sync");
        }

        projectSnapshot = await GetSnapshot();
        if (projectSnapshot is not null) mediaFileService.ForgetFilesThatPicturesLost(projectSnapshot, fwdataApi);
        SyncJobResult result;
        try
        {
            result = projectSnapshot is null
                ? await ImportFwData(miniLcmApi, fwdataApi)
                : await MergeInFork(crdtProject, fwdataApi, projectSnapshot, projectCode);
        }
        catch (Exception e) when (e is WritingSystemCodeException or MissingWritingSystemException or CustomFieldsDifferException)
        {
            activity?.SetStatus(ActivityStatusCode.Error, e.Message);
            return new SyncJobResult(SyncJobStatusEnum.ProjectIncompatible, e.Message);
        }
        catch (ServerNeedsUpdateException e)
        {
            return ServerNeedsUpdate(e);
        }

        activity?.SetStatus(result.Error is null ? ActivityStatusCode.Ok : ActivityStatusCode.Error, result.Error ?? "Sync finished");
        return result;
    }

    /// <summary>
    /// After a reset, the project's snapshot is still the one of the last merge. If the FieldWorks project that is there now is older than that,
    /// the merge would take every newer word for a deleted one, and delete it for everyone who uses FW Lite.
    /// </summary>
    private async Task CheckRepoAfterReset(FwDataProject fwDataProject)
    {
        if (await metadataService.GetRepoResetAsync(projectId) is not { } reset) return;
        if (await srService.BuildsOn(fwDataProject, reset.LastCommits))
        {
            await metadataService.ClearRepoResetAsync(projectId);
            return;
        }
        logger.LogError("Refusing to merge: the project was reset at {ResetAt}, and doesn't build on {LastCommits}", reset.ResetAt, reset.LastCommits);
        const string adminHelp = "ask a Lexbox admin, who can check the project and accept it as it is.";
        throw new InvalidFwDataProjectException(
            "Nothing was synced, to protect the newest words. This project was reset on Lexbox, and " +
            (reset.LastCommits is []
                ? "we can't tell whether the FieldWorks project that is there now has everything from the last FieldWorks Lite sync. " +
                  $"If not, syncing would delete the newer words in FieldWorks Lite. Please {adminHelp}"
                : "the FieldWorks project that is there now doesn't have everything from the last FieldWorks Lite sync. " +
                  "Syncing would delete the newer words in FieldWorks Lite. Send/Receive from a computer that has the newest FieldWorks project and then sync again. " +
                  $"If that doesn't help, {adminHelp}"),
            fwDataProject.FilePath);
    }

    /// <summary>
    /// The first sync. It needs no fork: nobody can get anything of it before there is a snapshot, and it changes nothing in FwData.
    /// An import that was stopped goes on where it was.
    /// </summary>
    private async Task<SyncJobResult> ImportFwData(IMiniLcmApi crdtApi, FwDataMiniLcmApi fwdataApi)
    {
        var crdtDbContextFactory = services.GetRequiredService<IDbContextFactory<LcmCrdtDbContext>>();
        var commitsBefore = await SentToFieldWorks.CommitIds(crdtDbContextFactory);
        var result = await syncService.Import(crdtApi, fwdataApi);
        logger.LogInformation("Import result, CrdtChanges: {CrdtChanges}", result.CrdtChanges);
        var lexemeForms = new LexemeFormRecord(fwdataApi.GetLexemeFormIds(), fwdataApi.GetAllomorphIds(), []);
        await fwDataFactory.CloseSavedProjectAsync(fwdataApi.Project);
        // Before the Harmony sync, which could pull changes that aren't in FwData
        await projectSnapshotService.RegenerateProjectSnapshot(crdtApi, fwdataApi.Project, keepBackup: false, lexemeForms);
        await RecordSentToFieldWorks(fwdataApi.Project, crdtDbContextFactory, commitsBefore);
        await services.GetRequiredService<CrdtSyncService>().SyncHarmonyProject();
        return new SyncJobResult(result);
    }

    /// <summary>
    /// Merges in a copy of our Harmony database, so that a merge that stops halfway leaves nothing behind that anyone could get,
    /// and so that edits which arrive in the meantime don't end up in the snapshot.
    /// </summary>
    private async Task<SyncJobResult> MergeInFork(CrdtProject crdtProject, FwDataMiniLcmApi fwdataApi, ProjectSnapshot projectSnapshot, string projectCode)
    {
        var fwDataProject = fwdataApi.Project;
        SyncResult result;
        PendingMerge? pendingMerge = null;
        using var deleteUnrecorded = Defer.Action(() =>
        {
            if (pendingMerge is null) DeleteUnrecordedMerge(fwDataProject);
        });
        await using (var fork = await projectsService.CreateFork(crdtProject, pendingMergeService.NewForkPath(fwDataProject), CommitHelpers.FieldWorksClientId))
        {
            using var stampFieldWorks = StampFieldWorks(fork.Services);
            result = await syncService.Sync(fork.Api, fwdataApi, projectSnapshot,
                beforeSave: async lexemeForms =>
                {
                    var forkDbContextFactory = fork.Services.GetRequiredService<IDbContextFactory<LcmCrdtDbContext>>();
                    await PendingMergeService.WriteSentToFieldWorks(fwDataProject, await SentToFieldWorks.OfFork(forkDbContextFactory));
                    pendingMerge = await pendingMergeService.Start(fork.Api, fwdataApi, lexemeForms);
                });

            logger.LogInformation("Sync result, CrdtChanges: {CrdtChanges}, FwdataChanges: {FwdataChanges}, RefusedMerges: {RefusedMerges}",
                result.CrdtChanges, result.FwdataChanges, result.RefusedMerges);

            // Save only queues the write. Closing waits for it, so that Send/Receive doesn't read or replace a file that is still being written.
            // Throws if saving failed: then nothing may be sent, and the snapshot must stay as it was.
            await fwDataFactory.CloseSavedProjectAsync(fwDataProject);

            /*
            Notes on the snapshot, which Start takes from the fork and which waits in the pending merge:
            1) It only becomes the project's once we know that the changes were successfully pushed.
            Otherwise, the changes might have been rolled back. In that case, the next sync could overwrite CRDT data with old/rolled back FW data.
            2) We are intentionaly using the crdt API. This avoids issues when new data/fields don't yet get synced.
            When we start syncing that data/those fields we need the snapshot to reflect the CRDT state, rather than the FW project,
            otherwise existing FW data will never be synced to CRDT. Related to https://github.com/sillsdev/languageforge-lexbox/issues/1912
            3) We should ALWAYS take a new snapshot even if no crdt or fwdata changes were detected.
            If no crdt changes were detected we still might have pulled in crdt commits that were applied to fw.
            If none of the changes needed to be applied to fw (i.e. also no fw changes), those same changes were maybe/presumably already made in fw as well.
            If the same change was made in both fwdata and crdt, no changes would be detected, but we still need that change to get into the snapshot
            */
        }
        if (pendingMerge is null) throw new InvalidOperationException("The merge was saved without being recorded");

        // If it fails from here on, the merge stays pending, and the next sync finishes it.
        // Whether there is something to send doesn't depend on FwdataChanges, because a change that isn't counted would never be sent.
        if (!pendingMerge.MayBeSaved(fwDataProject))
        {
            logger.LogInformation("No Send/Receive needed after CRDT sync as no FW changes were made by the sync");
        }
        else
        {
            var srResult = await srService.SendReceive(fwDataProject, projectCode, pendingMerge.CommitMessage);
            // HTTP 500 errors should be retried once before checking for success
            if (srResult.InternalServerError)
            {
                srResult = await srService.SendReceive(fwDataProject, projectCode, pendingMerge.CommitMessage);
            }
            if (!srResult.Success)
            {
                if (srResult.RollbackDetected)
                {
                    await metadataService.BlockFromSyncAsync(projectId, "Rollback detected during Send/Receive");
                    return new SyncJobResult(SyncJobStatusEnum.SyncBlocked, "Project blocked due to rollback");
                }
                logger.LogError("Send/Receive after CRDT sync failed: {Output}", srResult.Output);
                return new SyncJobResult(SyncJobStatusEnum.SendReceiveFailed, $"Send/Receive after CRDT sync failed: {srResult.Output}");
            }
            logger.LogInformation("Send/Receive result after CRDT sync: {Output}", srResult.Output);
        }
        pendingMerge = await pendingMergeService.MarkSent(fwDataProject, pendingMerge);

        return await PublishAndFinish(pendingMerge, fwDataProject) ?? new SyncJobResult(result);
    }

    private async Task RecordSentToFieldWorks(FwDataProject fwDataProject, IDbContextFactory<LcmCrdtDbContext> crdtDbContextFactory, HashSet<Guid> commitsBefore)
    {
        try
        {
            await (await SentToFieldWorks.AfterMerge(crdtDbContextFactory, commitsBefore)).Write(fwDataProject);
        }
        catch (Exception e)
        {
            // Only the sync status needs it. With the old record that shows too much, which the next merge corrects.
            logger.LogWarning(e, "Failed to record what FieldWorks has now");
        }
    }

    private SyncJobResult ServerNeedsUpdate(ServerNeedsUpdateException e)
    {
        logger.LogError(e, "Project {ProjectId} wasn't merged: {ChangeType} in commit {CommitId} was written with model version {AuthoredModelVersion}, which this server can't read",
            projectId, e.Change.ChangeType, e.Change.CommitId, e.Change.AuthoredModelVersion);
        Activity.Current?.SetStatus(ActivityStatusCode.Error, "FwHeadless is older than an app");
        // apps that are already out fail on a status they don't know, but show the text of this one
        return new SyncJobResult(SyncJobStatusEnum.UnableToSync, e.Message);
    }

    private void DeleteUnrecordedMerge(FwDataProject fwDataProject)
    {
        try
        {
            pendingMergeService.DeleteUnrecorded(fwDataProject);
        }
        catch (Exception e)
        {
            // Must not hide why the merge failed
            logger.LogWarning(e, "Failed to delete an unfinished merge, the next sync will do it");
        }
    }

    /// <summary>
    /// Gives a merge that FieldWorks already has to everyone else: the fork sends it to Lexbox, and our own database gets it from there.
    /// If that fails, our own database gets it from the fork, and the <see cref="HarmonySyncScheduler"/> sends it.
    /// Can be repeated, because everyone skips the commits that they have.
    /// </summary>
    /// <returns>Why Lexbox doesn't have the merge yet, or null if it does</returns>
    private async Task<SyncJobResult?> PublishAndFinish(PendingMerge pendingMerge, FwDataProject fwDataProject)
    {
        SyncJobResult? failure = null;
        await using (var fork = await projectsService.OpenFork(new CrdtProject("crdt", PendingMergeService.ForkPath(fwDataProject))))
        {
            var crdtSyncService = services.GetRequiredService<CrdtSyncService>();
            try
            {
                await fork.Services.GetRequiredService<CrdtSyncService>().SyncHarmonyProject();
                await crdtSyncService.SyncHarmonyProject();
                await EnsureMergeArrived(pendingMerge, fork.Services, services);
            }
            catch (Exception e)
            {
                logger.LogError(e, "Lexbox didn't get the merge {MergeId}, it will be sent later", pendingMerge.Id);
                await crdtSyncService.SyncWithFork(fork.Services.GetRequiredService<DataModel>());
                await EnsureMergeArrived(pendingMerge, fork.Services, services);
                failure = new SyncJobResult(SyncJobStatusEnum.CrdtSyncFailed, $"FieldWorks has the changes from FieldWorks Lite, but FieldWorks Lite doesn't have the ones from FieldWorks yet. They will arrive by themselves, and nothing is lost. To include the newest changes, sync again in a few minutes. ({e.Message})");
            }
            await CopyMergesOfFieldWorks(fork.Services, services);
        }
        pendingMergeService.Finish(fwDataProject);
        return failure;
    }

    // Harmony decides by time and client which commits to send, so it could leave some out without saying so
    internal static async Task EnsureMergeArrived(PendingMerge pendingMerge, IServiceProvider forkServices, IServiceProvider ourServices)
    {
        var missing = (await GetMergeCommits(forkServices)).Except(await GetMergeCommits(ourServices)).Count();
        if (missing > 0) throw new InvalidOperationException($"{missing} commits of the merge {pendingMerge.Id} didn't arrive");
    }

    /// <summary>Everything else comes back as commits, but these are in no commit</summary>
    internal static async Task CopyMergesOfFieldWorks(IServiceProvider forkServices, IServiceProvider ourServices)
    {
        await Store(ourServices).Save(await Store(forkServices).Load());

        static FieldWorksMergeStore Store(IServiceProvider services) =>
            new(services.GetRequiredService<DataModel>(), services.GetRequiredService<IDbContextFactory<LcmCrdtDbContext>>());
    }

    private static async Task<HashSet<Guid>> GetMergeCommits(IServiceProvider projectServices)
    {
        await using var dbContext = await projectServices.GetRequiredService<IDbContextFactory<LcmCrdtDbContext>>().CreateDbContextAsync();
        return await dbContext.Set<Commit>().Where(c => c.ClientId == CommitHelpers.FieldWorksClientId).Select(c => c.Id).ToHashSetAsync();
    }

    private static IDisposable StampFieldWorks(IServiceProvider projectServices) => projectServices.GetRequiredService<CommitMetadataInterceptor>()
        .Intercept(metadata => metadata.AuthorName = CommitHelpers.FieldWorksAuthorName);

    protected virtual async Task<FwDataMiniLcmApi> SetupFwData(FwDataProject fwDataProject, string projectCode, bool onlyHarmony)
    {
        FinishInterruptedSave(fwDataProject);
        var pendingMerge = await pendingMergeService.Get(fwDataProject);
        // A Harmony sync leaves that to the next full sync too
        var outdatedMerge = !onlyHarmony && pendingMerge?.IsOutdated is true ? pendingMerge : null;
        if (outdatedMerge is not null) pendingMerge = null;
        // Then there is nothing left to do here, only in our Harmony database
        if (pendingMerge?.Sent is true) pendingMerge = null;
        // A Harmony sync leaves it to the next full sync, so that it works even if the merge can't be sent
        var leavePendingMerge = onlyHarmony && pendingMerge is not null;
        if (!leavePendingMerge && pendingMerge is { FwDataWasReplaced: false } && await PendingMergeService.WasNeverSaved(fwDataProject, pendingMerge)
            // hg can have the merge although the file is as before it: Send/Receive rebuilds the file, and not always from our own commit
            && !await srService.EverHadCommit(fwDataProject, pendingMerge.CommitMessage))
        {
            // Must happen before a Send/Receive: that could commit something else with the id of this merge
            logger.LogWarning("The merge {MergeId} from {StartedAt} was never saved to FwData, starting over", pendingMerge.Id, pendingMerge.StartedAt);
            pendingMergeService.Abandon(fwDataProject);
            pendingMerge = null;
        }

        var hasWholeFwData = SendReceiveHelpers.HasWholeFwData(fwDataProject);
        if (!leavePendingMerge || !hasWholeFwData)
        {
            // A missing or damaged file is rebuilt without what wasn't committed
            if (!hasWholeFwData && pendingMerge is not null) pendingMerge = await pendingMergeService.MarkFwDataReplaced(fwDataProject, pendingMerge);
            await srService.RecoverInterruptedSendReceive(fwDataProject);
        }
        if (File.Exists(fwDataProject.FilePath))
        {
            if (leavePendingMerge)
            {
                logger.LogInformation("No Send/Receive before the Harmony sync, because the merge {MergeId} is pending", pendingMerge!.Id);
            }
            // A pending or outdated merge may not be committed yet, which isn't counted
            else if (pendingMerge is null && outdatedMerge is null && await srService.PendingCommitCountBothWays(fwDataProject, projectCode) == 0)
            {
                logger.LogInformation("No Send/Receive needed before CRDT sync as there are no pending commits");
            }
            else
            {
                // Only the merge itself may get its id. If it isn't in FwData any more, something else is uncommitted, for example a picture.
                var commitsMerge = pendingMerge is { FwDataWasReplaced: false } && !await srService.EverHadCommit(fwDataProject, pendingMerge.CommitMessage);
                var srResult = await srService.SendReceive(fwDataProject, projectCode, commitsMerge ? pendingMerge!.CommitMessage : null);
                if (!srResult.Success)
                {
                    if (pendingMerge is not null)
                        logger.LogError("The merge {MergeId} from {StartedAt} still can't be sent, the next sync tries again", pendingMerge.Id, pendingMerge.StartedAt);
                    logger.LogError("Send/Receive before CRDT sync failed: {Output}", srResult.Output);
                    throw new SendReceiveException("Send/Receive before CRDT sync failed", srResult);
                }
                else
                {
                    logger.LogInformation("Send/Receive result before CRDT sync: {Output}", srResult.Output);
                }

            }
        }
        else
        {
            // It may still be the old repository, which the next Send/Receive would bring back into the new one
            if (await projectLookupService.IsBeingReset(projectId))
            {
                throw new InvalidFwDataProjectException(
                    "Nothing was synced, because this project is being reset on Lexbox. Sync again once a Lexbox admin has finished the reset.",
                    fwDataProject.FilePath);
            }
            if (pendingMerge is not null) pendingMerge = await pendingMergeService.MarkFwDataReplaced(fwDataProject, pendingMerge);
            // Versions that didn't write SentToFieldWorks didn't record resets either. So this may be one, and the clone an older backup
            if (pendingMerge is null && outdatedMerge is null && ProjectSnapshotService.HasSyncedSuccessfully(fwDataProject)
                && await SentToFieldWorks.Read(fwDataProject) is null)
            {
                logger.LogWarning("The FieldWorks project of {ProjectId} is gone since the last merge, which was by an older version. Treating that as a reset", projectId);
                await metadataService.RecordRepoResetAsync(projectId, []);
            }
            try
            {
                var srResult = await srService.Clone(fwDataProject, projectCode);
                if (!srResult.Success)
                {
                    logger.LogError("Clone before CRDT sync failed: {Output}", srResult.Output);
                    throw new SendReceiveException("Clone before CRDT sync failed", srResult);
                }

                logger.LogInformation("Clone result before CRDT sync: {Output}", srResult.Output);

                if (!File.Exists(fwDataProject.FilePath))
                {
                    var message = $"FieldWorks project file '{fwDataProject.FilePath}' was not found after Clone. " +
                                  "This likely means that the LexBox repository does not contain a FieldWorks project (e.g. it may be a WeSay project).";
                    logger.LogError(message);
                    throw new InvalidFwDataProjectException(message, fwDataProject.FilePath);
                }
            }
            catch
            {
                try
                {
                    if (Directory.Exists(fwDataProject.ProjectFolder))
                    {
                        logger.LogInformation("Cleaning up FW data folder after failed clone: {FwDataFolder}", fwDataProject.ProjectFolder);
                        Directory.Delete(fwDataProject.ProjectFolder, true);
                        logger.LogInformation("Removed FW data folder");
                        // fwDataProject.ProjectsPath is actually "{code}-{id}" i.e. the parent folder of this SINGLE project.
                        // will throw if not empty (e.g. crdt db or snapshot backup), which is good. It's an interesting edge case.
                        Directory.Delete(fwDataProject.ProjectsPath);
                        logger.LogInformation("Removed empty project folder: {ProjectFolder}", fwDataProject.ProjectsPath);
                    }
                }
                catch (Exception cleanupEx)
                {
                    logger.LogWarning(cleanupEx, "Failed to clean up project after failed clone");
                }
                throw;
            }
        }

        // A Harmony sync merges nothing, and is part of repairing such a project.
        // Before a pending merge is given up: it may be in the newest repo, which can still come back
        if (!onlyHarmony) await CheckRepoAfterReset(fwDataProject);
        if (pendingMerge is not null && !leavePendingMerge) await MarkSentOrAbandon(pendingMerge, fwDataProject);
        if (outdatedMerge is not null) pendingMergeService.SetAside(fwDataProject, outdatedMerge);

        ForgetPersonalSettings(fwDataProject);
        var fwdataApi = fwDataFactory.GetFwDataMiniLcmApi(fwDataProject, true);
        return fwdataApi;
    }

    /// <summary>
    /// liblcm notes the font of each writing system it saves as this user's own choice. Here that would hide a font that is later chosen in FieldWorks.
    /// </summary>
    private static void ForgetPersonalSettings(FwDataProject fwDataProject)
    {
        var file = LexiconSettingsFileHelper.GetUserLexiconSettingsPath(fwDataProject.ProjectFolder);
        if (File.Exists(file)) File.Delete(file);
    }

    /// <summary>
    /// liblcm writes a new file, renames the old one, and then renames the new one. If it was stopped before the last step,
    /// there is no project file, which would look as if the project was never cloned.
    /// </summary>
    private void FinishInterruptedSave(FwDataProject fwDataProject)
    {
        var newFile = Path.ChangeExtension(fwDataProject.FilePath, "tmp");
        if (File.Exists(fwDataProject.FilePath) || !File.Exists(newFile)) return;
        logger.LogWarning("Finishing an interrupted save of {FwDataFile}", fwDataProject.FilePath);
        File.Move(newFile, fwDataProject.FilePath);
    }

    private async Task MarkSentOrAbandon(PendingMerge pendingMerge, FwDataProject fwDataProject)
    {
        if (await srService.ContainsCommit(fwDataProject, pendingMerge.CommitMessage))
        {
            logger.LogInformation("The merge {MergeId} from {StartedAt} reached the repository, finishing it", pendingMerge.Id, pendingMerge.StartedAt);
            await pendingMergeService.MarkSent(fwDataProject, pendingMerge);
        }
        else
        {
            logger.LogWarning("The merge {MergeId} from {StartedAt} isn't in the repository, starting over", pendingMerge.Id, pendingMerge.StartedAt);
            pendingMergeService.Abandon(fwDataProject);
        }
    }

    protected virtual async Task<CrdtProject> SetupCrdtProject(string crdtFile,
        IProjectLookupService projectLookupService,
        Guid projectId,
        CrdtProjectsService projectsService,
        string projectFolder,
        Guid fwProjectId,
        string lexboxUrl)
    {
        if (File.Exists(crdtFile))
        {
            return new CrdtProject("crdt", crdtFile);
        }
        else
        {
            if (await projectLookupService.IsCrdtProject(projectId))
            {
                //todo determine what to do in this case, maybe we just download the project?
                throw new InvalidOperationException("Project already exists, not sure why it's not on the server");
            }

            return await projectsService.CreateProject(new("crdt",
                "crdt",
                Id: projectId,
                Path: projectFolder,
                FwProjectId: fwProjectId,
                Role: UserProjectRole.Editor,
                Domain: new Uri(lexboxUrl)));
        }

    }
}
