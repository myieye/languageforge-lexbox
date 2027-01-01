using System.Diagnostics;
using FwHeadless.Services;
using FwLiteProjectSync;
using LcmCrdt;
using LcmCrdt.RemoteSync;
using LexCore.Sync;
using LexCore.Utils;
using LexData;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using MiniLcm;
using SIL.Harmony;
using SIL.Harmony.Config;
using SIL.Harmony.Core;

namespace FwHeadless.Routes;

public static class MergeRoutes
{
    public static IEndpointConventionBuilder MapMergeRoutes(this WebApplication app)
    {
        var group = app.MapGroup("/api/merge");

        group.MapPost("/execute", ExecuteMergeRequest);
        group.MapPost("/sync-harmony", SyncHarmonyProject);
        group.MapPost("/regenerate-snapshot", RegenerateProjectSnapshot).WithMetadata(new OpensProjectAttribute());
        group.MapGet("/status", GetMergeStatus);
        group.MapGet("/await-finished", AwaitSyncFinished);
        group.MapPost("/block", BlockProject);
        group.MapPost("/unblock", UnblockProject);
        group.MapGet("/block-status", GetBlockStatus);
        return group;
    }


    static async Task<Results<Ok, ProblemHttpResult>> ExecuteMergeRequest(
        SyncHostedService syncHostedService,
        IProjectLookupService projectLookupService,
        IProjectMetadataService metadataService,
        ILogger<Program> logger,
        CrdtHttpSyncService crdtHttpSyncService,
        IHttpClientFactory httpClientFactory,
        Guid projectId)
    {
        using var activity = FwHeadlessActivitySource.Value.StartActivity();
        activity?.SetTag("app.project_id", projectId);

        var projectCode = await projectLookupService.GetProjectCode(projectId);
        if (projectCode is null)
        {
            logger.LogError("Project ID {projectId} not found", projectId);
            activity?.SetStatus(ActivityStatusCode.Error, "Project not found");
            return TypedResults.Problem("Project not found", statusCode: StatusCodes.Status404NotFound);
        }

        logger.LogInformation("Project code is {projectCode}", projectCode);
        activity?.SetTag("app.project_code", projectCode);

        //if we can't sync with lexbox fail fast
        if (!await crdtHttpSyncService.TestAuth(httpClientFactory.CreateClient(FwHeadlessKernel.LexboxHttpClientName)))
        {
            logger.LogError("Unable to authenticate with Lexbox");
            activity?.SetStatus(ActivityStatusCode.Error, "Unable to authenticate with Lexbox");
            return TypedResults.Problem("Unable to authenticate with Lexbox", statusCode: StatusCodes.Status403Forbidden);
        }

        // Check if project is blocked from syncing
        var blockInfo = await metadataService.GetSyncBlockedInfoAsync(projectId);
        if (blockInfo?.IsBlocked == true)
        {
            logger.LogInformation("Project {projectId} is blocked from syncing. Reason: {Reason}", projectId, blockInfo.Reason);
            activity?.SetStatus(ActivityStatusCode.Ok, $"Project blocked from sync: {blockInfo.Reason}");
            return TypedResults.Problem($"Project is blocked from syncing. Reason: {blockInfo.Reason}", statusCode: StatusCodes.Status423Locked);
        }

        switch (syncHostedService.QueueJob(projectId))
        {
            case QueueJobResult.ProjectBeingCreated:
                activity?.SetStatus(ActivityStatusCode.Ok, "Project is still being created");
                return TypedResults.Problem("Project is still being created, try again once creation has finished",
                    statusCode: StatusCodes.Status409Conflict);
            case QueueJobResult.SyncAlreadyRunning:
                activity?.SetStatus(ActivityStatusCode.Ok, "Sync already running");
                return TypedResults.Problem("A sync is already running for this project, try again once it has finished",
                    statusCode: StatusCodes.Status429TooManyRequests);
            case QueueJobResult.QueueFull:
                activity?.SetStatus(ActivityStatusCode.Error, "Sync queue is full");
                return TypedResults.Problem("Unable to queue sync job", statusCode: StatusCodes.Status503ServiceUnavailable);
            // Queued and AlreadyQueued both mean a sync that hasn't started yet will pick up the caller's changes
        }
        activity?.SetStatus(ActivityStatusCode.Ok, "Sync job queued");
        return TypedResults.Ok();
    }

    internal static async Task<Results<Ok, NotFound<string>, ProblemHttpResult>> SyncHarmonyProject(
        Guid projectId,
        IProjectLookupService projectLookupService,
        SyncHostedService syncHostedService,
        IServiceProvider services,
        CancellationToken stoppingToken
    )
    {
        using var activity = FwHeadlessActivitySource.Value.StartActivity();
        activity?.SetTag("app.project_id", projectId);

        if (!await projectLookupService.ProjectExists(projectId))
        {
            activity?.SetStatus(ActivityStatusCode.Error, "Project not found");
            return TypedResults.NotFound("Project not found");
        }

        using var reservation = syncHostedService.TryReserve(projectId);
        if (reservation is null) return SyncInProgress(activity);

        // Fresh scope so the worker's CurrentProjectService isn't one that already has a project context (which would trip SetupProjectContext).
        await using var scope = services.CreateAsyncScope();
        var syncWorker = ActivatorUtilities.CreateInstance<SyncWorker>(scope.ServiceProvider, projectId);
        var result = await syncWorker.ExecuteSync(stoppingToken, onlyHarmony: true);

        return result.Status switch
        {
            SyncJobStatusEnum.SuccessHarmonyOnly => TypedResults.Ok(),
            SyncJobStatusEnum.ProjectNotFound => TypedResults.Problem(result.Error, statusCode: StatusCodes.Status404NotFound),
            SyncJobStatusEnum.UnableToAuthenticate => TypedResults.Problem(result.Error, statusCode: StatusCodes.Status403Forbidden),
            SyncJobStatusEnum.SyncBlocked => TypedResults.Problem(result.Error, statusCode: StatusCodes.Status423Locked),
            _ => TypedResults.Problem(result.Error ?? result.Status.ToString(), statusCode: StatusCodes.Status500InternalServerError),
        };
    }


    private static ProblemHttpResult SyncInProgress(Activity? activity)
    {
        activity?.SetStatus(ActivityStatusCode.Ok, "A sync is queued or running");
        return TypedResults.Problem("A sync is queued or running for this project, try again once it has finished",
            statusCode: StatusCodes.Status409Conflict);
    }

    internal static async Task<Results<Ok, NotFound<string>, ProblemHttpResult>> RegenerateProjectSnapshot(
        Guid projectId,
        CurrentProjectService projectContext,
        IProjectLookupService projectLookupService,
        ProjectSnapshotService projectSnapshotService,
        PendingMergeService pendingMergeService,
        SyncHostedService syncHostedService,
        IProjectMetadataService metadataService,
        SnapshotAtCommitService snapshotAtCommitService,
        CrdtProjectsService projectsService,
        CrdtSyncService crdtSyncService,
        HarmonySyncScheduler harmonySyncScheduler,
        IServiceProvider services,
        IOptions<FwHeadlessConfig> config,
        // required: the snapshot is the merge base, so it must come from a fixed commit, not the live CRDT copy,
        // which harmony syncs and lexicon API writes change at any time
        Guid commitId,
        bool preserveAllFieldWorksCommits = false,
        // a pending merge has a snapshot of its own, which would replace this one when the next sync finishes it
        bool discardPendingMerge = false
    )
    {
        using var activity = FwHeadlessActivitySource.Value.StartActivity();
        activity?.SetTag("app.project_id", projectId);
        var project = projectContext.MaybeProject;
        if (project is null)
        {
            // 404 only means "project doesn't exist"; if we don't know the status, then it hasn't synced before and is therefore ready to sync
            if (await projectLookupService.ProjectExists(projectId))
            {
                activity?.SetStatus(ActivityStatusCode.Unset, "Project never synced");
                return TypedResults.NotFound("Project never synced");
            }

            activity?.SetStatus(ActivityStatusCode.Error, "Project not found");
            return TypedResults.NotFound("Project not found");
        }

        // After the reservation, because no Harmony sync is scheduled while there is one
        var finishedSentMerge = false;
        using var uploadSentMerge = Defer.Action(() =>
        {
            if (finishedSentMerge) harmonySyncScheduler.RequestSync(projectId);
        });
        // Until the end, or a sync could leave another pending merge behind, which would be discarded without anyone having asked for it
        using var reservation = syncHostedService.TryReserve(projectId);
        if (reservation is null) return SyncInProgress(activity);

        // the next merge would take what the snapshot lacks for something that FieldWorks added
        if (await services.GetRequiredService<DataModel>().FindSkippedChange() is { } skippedChange)
        {
            activity?.SetStatus(ActivityStatusCode.Error, "FwHeadless is older than an app");
            return TypedResults.Problem(new ServerNeedsUpdateException(skippedChange).Message, statusCode: StatusCodes.Status409Conflict);
        }

        var fwDataProject = config.Value.GetFwDataProject(projectId);
        // This accepts the repo that replaced the one from before the reset, so there has to be one that the admin could check
        if (await metadataService.GetRepoResetAsync(projectId) is not null && !File.Exists(fwDataProject.FilePath))
        {
            activity?.SetStatus(ActivityStatusCode.Ok, "No repo since the reset");
            return TypedResults.Problem(
                "This project was reset, and the FieldWorks project that replaces the old one wasn't fetched yet. Restore or Send/Receive it, " +
                "and sync once. That fetches it, but merges nothing if it lacks something from the last merge. If so, call this again to accept it as it is",
                statusCode: StatusCodes.Status409Conflict);
        }
        var hasPendingMerge = PendingMergeService.Exists(fwDataProject);
        if (hasPendingMerge && !discardPendingMerge)
        {
            activity?.SetStatus(ActivityStatusCode.Ok, "A merge is pending");
            return TypedResults.Problem(
                "The last merge isn't finished yet. Sync again to finish it, or set discardPendingMerge to replace its snapshot too",
                statusCode: StatusCodes.Status409Conflict);
        }
        PendingMerge? pendingMerge;
        try
        {
            pendingMerge = await pendingMergeService.Get(fwDataProject);
        }
        catch (UnreadablePendingMergeException e)
        {
            activity?.AddException(e);
            return TypedResults.Problem(e.Message, statusCode: StatusCodes.Status409Conflict);
        }
        // The next sync ends that one, after it has sent what is left of it. The new snapshot makes it outdated if it isn't yet.
        if (pendingMerge?.IsOutdated is true || (pendingMerge?.Sent is false && !await PendingMergeService.WasNeverSaved(fwDataProject, pendingMerge)))
            hasPendingMerge = false;
        if (pendingMerge is { Sent: true, IsOutdated: false } sentMerge)
        {
            // FW Lite users may already have this merge and may have changed it again. So it's never dropped, but finished here:
            // without it in our own database and in the new snapshot, the next sync would write FieldWorks' values over their changes.
            if (!preserveAllFieldWorksCommits)
            {
                activity?.SetStatus(ActivityStatusCode.Ok, "A sent merge is pending");
                return TypedResults.Problem(
                    $"The merge {sentMerge.Id} was already sent to FieldWorks, so it can't be discarded. Sync the project to finish it, " +
                    "or set preserveAllFieldWorksCommits=true as well, which keeps it in the new snapshot",
                    statusCode: StatusCodes.Status409Conflict);
            }
            try
            {
                await using var fork = await projectsService.OpenFork(new CrdtProject("crdt", PendingMergeService.ForkPath(fwDataProject)));
                await crdtSyncService.SyncWithFork(fork.Services.GetRequiredService<DataModel>());
                await SyncWorker.EnsureMergeArrived(sentMerge, fork.Services, services);
                await SyncWorker.CopyMergesOfFieldWorks(fork.Services, services);
                finishedSentMerge = true;
            }
            catch (Exception e)
            {
                activity?.AddException(e);
                if (!await PendingMergeService.IsForkLost(fwDataProject))
                {
                    return TypedResults.Problem(
                        $"The merge {sentMerge.Id} was sent to FieldWorks, but couldn't be finished: {e.GetBaseException().Message}. " +
                        "The project's pending_merge folder still has it, so keep that. Solve the problem, and call this again or sync the project",
                        statusCode: StatusCodes.Status500InternalServerError);
                }
                return TypedResults.Problem(
                    $"The merge {sentMerge.Id} was sent to FieldWorks, but the database with FieldWorks' changes is missing or damaged: {e.GetBaseException().Message}. " +
                    "The only way on is to delete the project's pending_merge folder by hand and to call this again. The next sync then takes FieldWorks' " +
                    "values of that merge once more, and writes them over what FW Lite users have changed in the same fields since",
                    statusCode: StatusCodes.Status409Conflict);
            }
        }
        // Before the snapshot, so that the sync status shows too much rather than too little if this stops in between
        var crdtDbContextFactory = services.GetRequiredService<IDbContextFactory<LcmCrdtDbContext>>();
        if (await SentToFieldWorks.AtCommit(crdtDbContextFactory, commitId, preserveAllFieldWorksCommits) is { } sentToFieldWorks)
            await sentToFieldWorks.Write(fwDataProject);
        if (!await projectSnapshotService.RegenerateProjectSnapshotAtCommit(snapshotAtCommitService, fwDataProject, commitId, preserveAllFieldWorksCommits))
        {
            return TypedResults.NotFound($"Commit {commitId} not found");
        }
        if (hasPendingMerge) pendingMergeService.Abandon(fwDataProject);
        // The admin chose a snapshot for the repo that is there now
        await metadataService.ClearRepoResetAsync(projectId);
        return TypedResults.Ok();
    }

    internal static async Task<Results<Ok<ProjectSyncStatus>, NotFound>> GetMergeStatus(
        ProjectContextFromIdService projectContextFromId,
        IProjectLookupService projectLookupService,
        ISendReceiveService srService,
        IOptions<FwHeadlessConfig> config,
        ISyncJobStatusService syncJobStatusService,
        IOptions<HarmonyConfig> harmonyConfig,
        LexBoxDbContext lexBoxDb,
        SyncHostedService syncHostedService,
        Guid projectId)
    {
        using var activity = FwHeadlessActivitySource.Value.StartActivity();
        activity?.SetTag("app.project_id", projectId);
        var jobStatus = syncJobStatusService.SyncStatus(projectId);
        if (jobStatus == SyncJobStatus.Running) return TypedResults.Ok(ProjectSyncStatus.Syncing);
        if (syncHostedService.IsJobQueuedOrRunning(projectId)) return TypedResults.Ok(ProjectSyncStatus.QueuedToSync);
        var project = await projectContextFromId.FindCrdtProject(projectId);
        var sentToFieldWorks = project is null ? null : await SentToFieldWorks.Read(FwHeadlessConfig.GetFwDataProject(project));
        var lastMerge = project is null ? null : ProjectSnapshotService.LastSuccessfulSync(FwHeadlessConfig.GetFwDataProject(project));
        // Before the server's, so that commits that arrive in between count as pending
        var localCrdtCommits = project is null ? null : await LocalCommits.Read(project, harmonyConfig, countAfter: lastMerge);
        if (localCrdtCommits is null)
        {
            // 404 only means "project doesn't exist"; if we don't know the status, then it hasn't synced before and is therefore ready to sync
            if (await projectLookupService.ProjectExists(projectId))
            {
                activity?.SetStatus(ActivityStatusCode.Unset, "Project never synced");
                return TypedResults.Ok(ProjectSyncStatus.NeverSynced);
            }
            activity?.SetStatus(ActivityStatusCode.Error, "Project not found");
            return TypedResults.NotFound();
        }
        var lexboxProject = await lexBoxDb.Projects.Include(p => p.FlexProjectMetadata).FirstOrDefaultAsync(p => p.Id == projectId);
        if (lexboxProject is null)
        {
            // Can't sync if lexbox doesn't have this project
            activity?.SetStatus(ActivityStatusCode.Error, "Lexbox project not found");
            return TypedResults.NotFound();
        }
        activity?.SetTag("app.project_code", lexboxProject.Code);
        var projectFolder = config.Value.GetProjectFolder(lexboxProject.Code, projectId);
        if (!Directory.Exists(projectFolder)) Directory.CreateDirectory(projectFolder);
        var fwDataProject = config.Value.GetFwDataProject(lexboxProject.Code, projectId);
        var pendingHgCommits = srService.PendingCommitCountIncoming(fwDataProject, lexboxProject.Code); // NOT awaited here so that this long-running task can run in parallel with others

        var crdtCommitsOnServer = await lexBoxDb.CrdtCommits(projectId).GroupBy(c => c.ClientId)
            .Select(g => new { g.Key, Count = g.Count() }).ToDictionaryAsync(g => g.Key, g => g.Count);
        int pendingCrdtCommits;
        if (sentToFieldWorks is not null)
            pendingCrdtCommits = sentToFieldWorks.CountPending(crdtCommitsOnServer, localCrdtCommits.CountByClient);
        else if (lastMerge is not null) // by a version that didn't record it. This misses only commits that arrived here with an older date.
            pendingCrdtCommits = Math.Max(0, crdtCommitsOnServer.Values.Sum() - localCrdtCommits.CountByClient.Values.Sum()) + localCrdtCommits.CountAfter;
        else // No merge was finished, so what we have says nothing about FieldWorks
            pendingCrdtCommits = crdtCommitsOnServer.Values.Sum();

        var lastHgCommitDate = lexboxProject.LastCommit;

        return TypedResults.Ok(ProjectSyncStatus.ReadyToSync(pendingCrdtCommits, await pendingHgCommits, localCrdtCommits.LastDate, lastHgCommitDate));
    }

    static async Task<SyncJobResult> AwaitSyncFinished(
        SyncHostedService syncHostedService,
        ISyncJobStatusService syncJobStatusService,
        CancellationToken cancellationToken,
        Guid projectId)
    {
        using var activity = FwHeadlessActivitySource.Value.StartActivity();
        try
        {
            var result = await syncHostedService.AwaitSyncFinished(projectId, cancellationToken);
            if (result is null)
            {
                activity?.SetStatus(ActivityStatusCode.Error, "Sync job not found");
                return new(SyncJobStatusEnum.SyncJobNotFound, "Sync job not found");
            }

            activity?.SetStatus(ActivityStatusCode.Ok, "Sync finished");
            return result;
        }
        catch (OperationCanceledException e)
        {
            if (e.CancellationToken == cancellationToken)
            {
                // The AwaitSyncFinished call was canceled, but the sync job was not (necessarily) canceled
                activity?.SetStatus(ActivityStatusCode.Unset, "Timed out awaiting sync status");
                return new SyncJobResult(SyncJobStatusEnum.TimedOutAwaitingSyncStatus, "Timed out awaiting sync status");
            }
            else
            {
                activity?.SetStatus(ActivityStatusCode.Error, "Sync job timed out");
                return new SyncJobResult(SyncJobStatusEnum.SyncJobTimedOut, "Sync job timed out");
            }
        }
        catch (Exception e)
        {
            activity?.AddException(e);
            var error = e.ToString();
            // TODO: Consider only returning exception error for certain users (admins, devs, managers)?
            // Note 200 OK returned here; getting the status is a successful HTTP request even if the status is "the job failed and here's why"
            return new SyncJobResult(SyncJobStatusEnum.CrdtSyncFailed, error);
        }
    }

    static async Task<Results<Ok, NotFound, BadRequest<string>>> BlockProject(
        IProjectLookupService projectLookupService,
        IProjectMetadataService metadataService,
        ILogger<Program> logger,
        Guid projectId,
        string? reason = null)
    {
        using var activity = FwHeadlessActivitySource.Value.StartActivity();
        activity?.SetTag("app.project_id", projectId);

        if (!await projectLookupService.ProjectExists(projectId))
        {
            activity?.SetStatus(ActivityStatusCode.Error, "Project ID not found in database");
            logger.LogWarning("Project ID {projectId} not found in database", projectId);
            return TypedResults.NotFound();
        }

        try
        {
            await metadataService.BlockFromSyncAsync(projectId, reason);
            activity?.SetStatus(ActivityStatusCode.Ok, "Project blocked from sync");
            logger.LogInformation("Project {projectId} blocked from sync", projectId);
            return TypedResults.Ok();
        }
        catch (Exception ex)
        {
            activity?.AddException(ex);
            logger.LogError(ex, "Error blocking project {projectId}", projectId);
            return TypedResults.BadRequest("Failed to block project");
        }
    }

    static async Task<Results<Ok, NotFound, BadRequest<string>>> UnblockProject(
        IProjectLookupService projectLookupService,
        IProjectMetadataService metadataService,
        ILogger<Program> logger,
        Guid projectId)
    {
        using var activity = FwHeadlessActivitySource.Value.StartActivity();
        activity?.SetTag("app.project_id", projectId);

        if (!await projectLookupService.ProjectExists(projectId))
        {
            activity?.SetStatus(ActivityStatusCode.Error, "Project ID not found in database");
            logger.LogWarning("Project ID {projectId} not found in database", projectId);
            return TypedResults.NotFound();
        }

        try
        {
            await metadataService.UnblockFromSyncAsync(projectId);
            activity?.SetStatus(ActivityStatusCode.Ok, "Project unblocked from sync");
            logger.LogInformation("Project {projectId} unblocked from sync", projectId);
            return TypedResults.Ok();
        }
        catch (Exception ex)
        {
            activity?.AddException(ex);
            logger.LogError(ex, "Error unblocking project {projectId}", projectId);
            return TypedResults.BadRequest("Failed to unblock project");
        }
    }

    static async Task<Results<Ok<SyncBlockStatus>, NotFound, BadRequest<string>>> GetBlockStatus(
        IProjectLookupService projectLookupService,
        IProjectMetadataService metadataService,
        ILogger<Program> logger,
        Guid projectId)
    {
        using var activity = FwHeadlessActivitySource.Value.StartActivity();
        activity?.SetTag("app.project_id", projectId);

        if (!await projectLookupService.ProjectExists(projectId))
        {
            activity?.SetStatus(ActivityStatusCode.Error, "Project ID not found in database");
            logger.LogWarning("Project ID {projectId} not found in database", projectId);
            return TypedResults.NotFound();
        }

        var blockInfo = await metadataService.GetSyncBlockedInfoAsync(projectId);

        activity?.SetStatus(ActivityStatusCode.Ok, $"Block status retrieved: {(blockInfo?.IsBlocked == true ? "blocked" : "unblocked")}");
        return TypedResults.Ok(new SyncBlockStatus
        {
            IsBlocked = blockInfo?.IsBlocked ?? false,
            Reason = blockInfo?.Reason,
            BlockedAt = blockInfo?.BlockedAt
        });
    }
}
