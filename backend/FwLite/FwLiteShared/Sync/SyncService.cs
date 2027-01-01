using System.Globalization;
using System.Net;
using FwLiteShared.Auth;
using FwLiteShared.Events;
using FwLiteShared.Projects;
using FwLiteShared.Services;
using LexCore.Sync;
using LcmCrdt;
using LcmCrdt.Data;
using LcmCrdt.MediaServer;
using LcmCrdt.RemoteSync;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MiniLcm;
using Refit;
using SIL.Harmony;
using SIL.Harmony.Changes;

namespace FwLiteShared.Sync;

public record PendingCommits(int Local, int? Remote);

public class SyncService(
    DataModel dataModel,
    CrdtHttpSyncService remoteSyncServiceServer,
    OAuthClientFactory oAuthClientFactory,
    CurrentProjectService currentProjectService,
    ProjectEventBus changeEventBus,
    LexboxProjectService lexboxProjectService,
    LcmMediaService lcmMediaService,
    IOptions<AuthConfig> authOptions,
    ILogger<SyncService> logger,
    SyncRepository syncRepository,
    IPreferencesService preferences,
    SyncResultsProcessor syncResultsProcessor)
{
    public async Task<SyncResults> SafeExecuteSync(bool skipNotifications = false)
    {
        try
        {
            return await ExecuteSync(skipNotifications);
        }
        catch (Exception e)
        {
            logger.LogError(e, "Failed to sync project");
            return new SyncResults([], [], false);
        }
    }

    /// <param name="refreshServerProjects">Bypass the cached server project list, so a sync the user asked for picks up a role change right away.</param>
    /// <param name="isFirstUpload">If it fails, the project goes back to having no server, so it mustn't get the user's role on this one.</param>
    public Task<SyncResults> ExecuteSync(bool skipNotifications = false, bool refreshServerProjects = false, bool isFirstUpload = false) =>
        ExecuteSync(skipNotifications, refreshServerProjects, isFirstUpload, isRetry: false);

    private async Task<SyncResults> ExecuteSync(bool skipNotifications, bool refreshServerProjects, bool isFirstUpload, bool isRetry)
    {
        var project = await currentProjectService.GetProjectData();
        if (string.IsNullOrEmpty(project.OriginDomain))
        {
            logger.LogWarning("Project {ProjectName} has no origin domain, unable to create http sync client",
                project.Name);
            UpdateSyncStatus(SyncStatus.NoServer);
            return new SyncResults([], [], false);
        }
        if (!authOptions.Value.TryGetServer(project, out var server))
        {
            logger.LogWarning("Unable to find server for project {ProjectName}", project.Name);
            UpdateSyncStatus(SyncStatus.NoServer);
            return new SyncResults([], [], false);
        }
        var oAuthClient = oAuthClientFactory.GetClient(server);

        // CreateHttpClient validates/refreshes auth-state, so it should be called first
        var httpClient = await oAuthClient.CreateHttpClient();

        // IsSignedIn is more specific than GetAuth (which also returns null if refreshing fails transiently e.g. due to connectivity)
        // Note we prioritize NotLoggedIn over Offline, because it's more actionable for the user/UI
        if (!await oAuthClient.IsSignedIn())
        {
            logger.LogWarning("Unable to sync project {ProjectName}. User is not signed in.", project.Name);
            UpdateSyncStatus(SyncStatus.NotLoggedIn);
            return new SyncResults([], [], false);
        }

        if (httpClient is null)
        {
            // We know there's a token, but apparently it's unusable, which means it couldn't be refreshed => assume offline
            logger.LogWarning("Unable to sync project {ProjectName}. Could not obtain token/http-client.", project.Name);
            UpdateSyncStatus(SyncStatus.Offline);
            return new SyncResults([], [], false);
        }

        var synced = false;
        try
        {
            var currentUser = await oAuthClient.GetCurrentUser();
            if (await currentProjectService.UpdateLastUser(currentUser?.Name, currentUser?.Id)) PublishUserAndRole();

            var syncDate = DateTimeOffset.UtcNow;//create sync date first to ensure it's consistent and not based on how long it takes to sync
            var remoteModel = await remoteSyncServiceServer.CreateProjectSyncable(project, httpClient, syncDate);
            if (!await remoteModel.ShouldSync())
            {
                logger.LogInformation("Unable to connect to server when syncing project {ProjectName}", project.Name);
                UpdateSyncStatus(SyncStatus.Offline);
                return new SyncResults([], [], false);
            }

            await UploadPendingMedia();
            var unsyncedCommits = await syncRepository.GetUnsyncedCommits();
            var syncResults = await syncResultsProcessor.SyncWith(remoteModel, skipNotifications);
            if (!syncResults.IsSynced)
            {
                logger.LogWarning("Did not sync with server, {ProjectName}", project.Name);
                UpdateSyncStatus(SyncStatus.UnknownError);
                return syncResults;
            }
            logger.LogInformation("Synced project {ProjectName} with server", project.Name);
            syncResults = await syncResultsProcessor.RestoreLateParts(remoteModel, syncResults, [.. syncResults.MissingFromLocal, .. syncResults.MissingFromRemote]);
            syncResults = await syncResultsProcessor.TakeLateEditsAlong(remoteModel, syncResults, isLexbox: true);
            await syncRepository.UpdateSyncDate(syncDate, await CommitsOnServer(remoteModel, unsyncedCommits, syncResults));
            RememberLastSyncDate(project.Id);
            // After the sync date, so listeners that count unsent changes don't count the ones just sent
            UpdateSyncStatus(SyncStatus.Success);
            synced = true;
            await syncResultsProcessor.ApplyCommentReadStatus(syncResults);
            await TryRefreshUserRole(server, project, refreshServerProjects);
            // Best-effort: if the push listener failed to start at project-open (e.g. user was offline), this
            // restarts it now that we know auth + network are healthy. If it's already running, the cache
            // short-circuits and this is effectively a no-op.
            _ = TryEnsureProjectChangeListener(project);
            //need to await this, otherwise the database connection will be closed before the notifications are sent
            if (!skipNotifications) await syncResultsProcessor.SendNotifications(syncResults);
            return syncResults;
        }
        // damaged, or written by an app that should have had a newer model version
        catch (UnreadableChangeException e)
        {
            // Otherwise the status of an earlier, successful sync would stay up
            if (!synced) UpdateSyncStatus(SyncStatus.UnknownError);
            throw new CrdtSyncException("FieldWorks Lite can't sync this project, because it can't read one of the project's changes. " +
                "Your own changes are safe on this device. Check for an update of FieldWorks Lite. If that doesn't help, please contact support.",
                CrdtSyncException.CrdtSyncStep.Download, e);
        }
        // Connectivity dropped mid-sync, or the device reports online but the server is unreachable (captive
        // portal, or a stale-healthy server-health cache). HttpClient signals a connection failure as
        // HttpRequestException and a request timeout as a (Task)OperationCanceledException; ExecuteSync takes
        // no cancellation token, so a cancellation here is a timeout, not a caller abort. Read either as
        // Offline rather than surfacing a raw connection/timeout error to the caller.
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException)
        {
            logger.LogInformation(e, "Lost connection while syncing project {ProjectName}", project.Name);
            UpdateSyncStatus(SyncStatus.Offline);
            return new SyncResults([], [], false);
        }
        // E.g. the server refused our changes. Without this the status of an earlier, successful sync would stay up.
        catch (Exception e) when (!synced)
        {
            // Everybody in a project may download, so this can mean that the user isn't in it any more
            if (IsRefusal(e) && e is CrdtSyncException { Step: CrdtSyncException.CrdtSyncStep.Download } && !isFirstUpload)
            {
                var access = await lexboxProjectService.CheckProjectAccess(server, project.Id);
                if (access == ProjectAccess.None)
                {
                    logger.LogWarning(e, "The user has no access to project {ProjectName} on the server", project.Name);
                    UpdateSyncStatus(SyncStatus.NoAccess);
                    return new SyncResults([], [], false);
                }
                if (!await oAuthClient.IsSignedIn())
                {
                    logger.LogWarning(e, "The login isn't valid any more, unable to sync project {ProjectName}", project.Name);
                    UpdateSyncStatus(SyncStatus.NotLoggedIn);
                    return new SyncResults([], [], false);
                }
                // The check renewed the login, e.g. of somebody who was just added again
                if (access == ProjectAccess.Allowed && !isRetry)
                    return await ExecuteSync(skipNotifications, refreshServerProjects: true, isFirstUpload, isRetry: true);
            }
            UpdateSyncStatus(SyncStatus.UnknownError);
            // Most likely the user may no longer edit. Then the app has to stop taking edits that it can't send.
            if (IsRefusal(e) && !isFirstUpload) await TryRefreshUserRole(server, project, refreshServerProjects: true);
            throw;
        }
    }

    // Lexbox answers with 401 when the user's role isn't enough. A refused download comes wrapped.
    private static bool IsRefusal(Exception e) =>
        (e is CrdtSyncException ? e.InnerException : e) is ApiException { StatusCode: HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden };

    /// <summary>
    /// The commits a sync showed to be on the server. Downloaded ones aren't included, they got their sync date on arrival.
    /// </summary>
    private async Task<Guid[]> CommitsOnServer(ISyncable server, UnsyncedCommit[] unsyncedCommits, SyncResults syncResults)
    {
        var sent = syncResults.MissingFromRemote.Select(c => c.Id).ToHashSet();
        if (unsyncedCommits.All(c => sent.Contains(c.Id))) return [.. sent];

        // Harmony doesn't send commits older than the newest one the server has from the same client. The server usually has
        // them (the reply to an upload was lost, or another device sent them), but not if the device's clock ran ahead for a
        // while. Then the two histories differ, and the next sync sends everything from that client.
        try
        {
            var localState = await dataModel.GetSyncState();
            var serverState = await server.GetSyncState();
            return [.. sent, .. unsyncedCommits.Where(c => ServerHasAllFrom(c.ClientId)).Select(c => c.Id)];

            bool ServerHasAllFrom(Guid clientId) => serverState.GetClientState(clientId) is { } state
                // an older server only reports its newest commit, so there's nothing more to compare
                && (state.OnlyHasTimestamp || state == localState.GetClientState(clientId));
        }
        catch (Exception e)
        {
            logger.LogWarning(e, "Failed to check which commits the server has, the rest count as unsent until the next sync");
            return [.. sent];
        }
    }

    // The role can change on the server at any time; the project list is cached, so most syncs don't hit the server.
    // Best-effort: a failure here must not fail a sync that succeeded, or hide why one failed.
    private async Task TryRefreshUserRole(LexboxServer server, ProjectData project, bool refreshServerProjects)
    {
        try
        {
            if (refreshServerProjects) lexboxProjectService.InvalidateProjectsCache(server);
            var serverProject = (await lexboxProjectService.GetLexboxProjects(server))?.Projects
                .FirstOrDefault(p => p.Id == project.Id);
            // Not listed: either the fetch failed or the user lost access. Keep the current role,
            // downgrading on a failed fetch would lock users out whenever the list can't be loaded.
            if (serverProject is null) return;
            var role = serverProject.Role.ToUserProjectRole();
            if (await currentProjectService.UpdateUserRole(role))
                PublishUserAndRole();
        }
        catch (Exception e)
        {
            logger.LogWarning(e, "Failed to refresh the user's role");
        }
    }

    private void PublishUserAndRole()
    {
        var data = currentProjectService.ProjectData;
        changeEventBus.PublishEvent(currentProjectService.Project, new ProjectRoleChangedEvent(data.Role, data.LastUserId));
    }

    private async Task TryEnsureProjectChangeListener(ProjectData project, CancellationToken cancellationToken = default)
    {
        try
        {
            // The sync just proved this server reachable, which licenses kicking a mid-backoff reconnect.
            await lexboxProjectService.ListenForProjectChanges(project, cancellationToken, kickReconnecting: true);
        }
        catch (Exception e)
        {
            logger.LogWarning(e, "Failed to (re)start project change listener after sync");
        }
    }

    public async Task<ProjectSyncStatus> GetSyncStatus()
    {
        var project = await currentProjectService.GetProjectData();
        if (!authOptions.Value.TryGetServer(project, out var server)) return ProjectSyncStatus.Unknown(ProjectSyncStatusErrorCode.NotLoggedIn);
        var status = await lexboxProjectService.GetLexboxSyncStatus(server, project.Id);
        return status;
    }

    public async Task<HttpResponseMessage?> TriggerSync()
    {
        var project = await currentProjectService.GetProjectData();
        if (!authOptions.Value.TryGetServer(project, out var server)) return null;
        return await lexboxProjectService.TriggerLexboxSync(server, project.Id);
    }

    public async Task<SyncJobResult> AwaitSyncFinished()
    {
        var project = await currentProjectService.GetProjectData();
        if (!authOptions.Value.TryGetServer(project, out var server))
        {
            return new SyncJobResult(SyncJobStatusEnum.UnableToAuthenticate, "Unable to authenticate with Lexbox");
        }
        return await lexboxProjectService.AwaitLexboxSyncFinished(server, project.Id);
    }

    public async Task<LexboxServer?> GetCurrentServer()
    {
        var project = await currentProjectService.GetProjectData();
        if (!authOptions.Value.TryGetServer(project, out var server)) return null;
        return server;
    }

    public async Task<PendingCommits?> CountPendingCrdtCommits()
    {
        var project = await currentProjectService.GetProjectData();
        var localSyncState = await dataModel.GetSyncState();
        if (!authOptions.Value.TryGetServer(project, out var server)) return null;
        var localChangesPending = syncRepository.CountPendingCommits(); // Not awaited yet
        var remoteChangesPending = lexboxProjectService.CountPendingCrdtCommits(server, project.Id, localSyncState); // Not awaited yet
        await Task.WhenAll(localChangesPending, remoteChangesPending);
        var localChanges = await localChangesPending;
        var remoteChanges = await remoteChangesPending;
        if (localChanges is null) return null;
        return new PendingCommits(localChanges.Value, remoteChanges);
    }

    /// <summary>
    /// How many commits and media files on this device aren't known to be on the server. Unlike <see cref="CountPendingCrdtCommits"/>
    /// it never asks the server, so it also answers offline. Null if the project has no server or they couldn't be counted.
    /// </summary>
    public async Task<int?> CountUnsentChanges()
    {
        var project = await currentProjectService.GetProjectData();
        if (!authOptions.Value.TryGetServer(project, out _)) return null;
        // A sync succeeds and sends the commits even if a file fails to upload
        return await syncRepository.CountPendingCommits() + await lcmMediaService.CountPendingUploads();
    }

    internal static string LastSyncKey(Guid projectId) => $"lastSync.{projectId}";

    /// <summary>
    /// When this device last synced with the server, also if there was nothing to exchange. Commits only record the last
    /// sync that exchanged something; that's the fallback for a project that last synced with an older version.
    /// </summary>
    public async Task<DateTimeOffset?> GetLastSyncDate()
    {
        var project = await currentProjectService.GetProjectData();
        var lastExchange = await syncRepository.GetLatestSyncedCommitDate();
        // Never synced, but the preference can still be there from a copy of the project that was deleted
        if (lastExchange is null) return null;
        return DateTimeOffset.TryParse(preferences.Get(LastSyncKey(project.Id)), CultureInfo.InvariantCulture, out var lastSync) ? lastSync : lastExchange;
    }

    private void RememberLastSyncDate(Guid projectId)
    {
        try
        {
            preferences.Set(LastSyncKey(projectId), DateTimeOffset.UtcNow.ToString("O", CultureInfo.InvariantCulture));
        }
        catch (Exception e)
        {
            logger.LogError(e, "Failed to save the last sync date");
        }
    }

    public async Task UploadPendingMedia()
    {
        try
        {
            await lcmMediaService.UploadPendingResources();
        }
        catch (Exception e)
        {
            logger.LogError(e, "Failed to upload pending media");
        }
    }

    private void UpdateSyncStatus(SyncStatus status)
    {
        changeEventBus.PublishEvent(currentProjectService.Project, new SyncEvent(status));
    }

    public async Task UploadProject(Guid lexboxProjectId, LexboxServer server)
    {
        await currentProjectService.SetProjectSyncOrigin(server.Authority, lexboxProjectId);
        try
        {
            // ExecuteSync reports an offline/connectivity failure as an unsynced result rather than throwing,
            // so an unsynced result here means the initial upload never reached the server — fall through to
            // the rollback below instead of leaving the project bound to a server it never uploaded to.
            var result = await ExecuteSync(true, isFirstUpload: true);
            if (!result.IsSynced)
                throw new InvalidOperationException("Initial project upload did not sync with the server");
        }
        catch
        {
            await currentProjectService.SetProjectSyncOrigin(null, null);
            throw;
        }

        //todo maybe decouple this
        lexboxProjectService.InvalidateProjectsCache(server);
    }
}
