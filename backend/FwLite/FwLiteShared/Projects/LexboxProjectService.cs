using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using FwLiteShared.Auth;
using FwLiteShared.Events;
using LcmCrdt;
using LexCore.Entities;
using LexCore.Sync;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SIL.Harmony.Core;

namespace FwLiteShared.Projects;

public enum ProjectAccess
{
    /// <summary>Lexbox couldn't be asked, or its answers don't fit together</summary>
    Unknown,
    Allowed,
    None
}

public class LexboxProjectService : IDisposable
{
    private readonly OAuthClientFactory clientFactory;
    private readonly ILogger<LexboxProjectService> logger;
    private readonly IOptions<AuthConfig> options;
    private readonly IMemoryCache cache;
    private readonly LexboxProjectChangeListener projectChangeListener;
    private readonly IDisposable authChangedSubscription;
    private readonly Lock cacheLock = new();
    private int invalidations;

    public LexboxProjectService(
        OAuthClientFactory clientFactory,
        ILogger<LexboxProjectService> logger,
        IOptions<AuthConfig> options,
        IMemoryCache cache,
        LexboxProjectChangeListener projectChangeListener,
        GlobalEventBus globalEventBus)
    {
        this.clientFactory = clientFactory;
        this.logger = logger;
        this.options = options;
        this.cache = cache;
        this.projectChangeListener = projectChangeListener;

        authChangedSubscription = globalEventBus.OnAuthenticationChanged
            .Subscribe(@event => InvalidateProjectsCache(@event.Server));
    }

    public void Dispose()
    {
        authChangedSubscription.Dispose();
    }

    public LexboxServer[] Servers()
    {
        return options.Value.LexboxServers;
    }

    public LexboxServer? GetServer(ProjectData? projectData)
    {
        if (projectData is null) return null;
        return Servers().FirstOrDefault(s => s.Id == projectData.ServerId);
    }

    // A role added to the server after this release is read as Unknown (read-only),
    // instead of failing the whole list and hiding all of the user's server projects.
    internal static readonly JsonSerializerOptions ListProjectsJsonOptions = new(JsonSerializerDefaults.Web)
    {
        TypeInfoResolver = new DefaultJsonTypeInfoResolver
        {
            Modifiers =
            {
                typeInfo =>
                {
                    foreach (var property in typeInfo.Properties)
                    {
                        if (property.PropertyType == typeof(ProjectRole))
                            property.CustomConverter = new TolerantStringEnumConverter<ProjectRole>();
                    }
                }
            }
        }
    };

    /// <returns>null when the list couldn't be loaded (logged out, offline or a server error). Failures aren't cached.</returns>
    public async Task<ListProjectsResult?> GetLexboxProjects(LexboxServer server)
    {
        var key = ProjectListCacheKey(server);
        if (cache.TryGetValue(key, out ListProjectsResult? cached)) return cached;
        var invalidationsBefore = invalidations;
        var result = await FetchLexboxProjects(server);
        lock (cacheLock)
        {
            // an answer from before an invalidation may be outdated or belong to the previous account
            if (result is not null && invalidations == invalidationsBefore)
                cache.Set(key, result, TimeSpan.FromMinutes(5));
        }
        return result;
    }

    internal virtual async Task<ListProjectsResult?> FetchLexboxProjects(LexboxServer server)
    {
        var httpClient = await clientFactory.GetClient(server).CreateHttpClient();
        if (httpClient is null) return null;
        try
        {
            return await httpClient.GetFromJsonAsync<ListProjectsResult>("api/crdt/listProjectsV2", ListProjectsJsonOptions);
        }
        catch (Exception e)
        {
            logger.LogError(e, "Error getting lexbox projects");
            return null;
        }
    }

    /// <summary>
    /// Asks Lexbox whether the user can open the project. An error, a rejected login or an outdated one never counts as no access.
    /// Lexbox doesn't say whether the user was removed or the project was deleted.
    /// </summary>
    public async Task<ProjectAccess> CheckProjectAccess(LexboxServer server, Guid projectId)
    {
        try
        {
            var client = clientFactory.GetClient(server);
            if (!await client.RefreshToken()) return ProjectAccess.Unknown;
            var httpClient = await client.CreateHttpClient();
            if (httpClient is null) return ProjectAccess.Unknown;

            using var response = await httpClient.GetAsync($"api/crdt/{projectId}/get");
            if (response.IsSuccessStatusCode) return ProjectAccess.Allowed;
            if (response.StatusCode is not (HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)) return ProjectAccess.Unknown;

            // Getting the list shows that it's the project that Lexbox refuses, not the login
            var projects = await httpClient.GetFromJsonAsync<ListProjectsResult>("api/crdt/listProjectsV2", ListProjectsJsonOptions);
            return projects?.Projects.All(p => p.Id != projectId) == true ? ProjectAccess.None : ProjectAccess.Unknown;
        }
        catch (Exception e)
        {
            logger.LogWarning(e, "Failed to check the access to project {ProjectId}", projectId);
            return ProjectAccess.Unknown;
        }
    }

    public async Task<LexboxUser?> GetLexboxUser(LexboxServer server)
    {
        return await clientFactory.GetClient(server).GetCurrentUser();
    }

    public async Task<(DownloadProjectByCodeResult, Guid?)> GetLexboxProjectId(LexboxServer server, string code)
    {
        var httpClient = await clientFactory.GetClient(server).CreateHttpClient();
        if (httpClient is null) return (DownloadProjectByCodeResult.Forbidden, null);
        try
        {
            var result = await httpClient.GetAsync($"api/crdt/lookupProjectId?code={code}");
            if (result.StatusCode == System.Net.HttpStatusCode.Forbidden) // 403
            {
                return (DownloadProjectByCodeResult.Forbidden, null);
            }
            if (result.StatusCode == System.Net.HttpStatusCode.NotFound) // 404
            {
                return (DownloadProjectByCodeResult.ProjectNotFound, null);
            }
            if (result.StatusCode == System.Net.HttpStatusCode.NotAcceptable) // 406
            {
                return (DownloadProjectByCodeResult.NotCrdtProject, null);
            }
            var guid = await result.Content.ReadFromJsonAsync<Guid?>();
            return (DownloadProjectByCodeResult.Success, guid);
        }
        catch (Exception e)
        {
            logger.LogError(e, "Error getting lexbox project id");
            return (DownloadProjectByCodeResult.Forbidden, null);
        }
    }

    public async Task<ProjectSyncStatus> GetLexboxSyncStatus(LexboxServer server, Guid projectId)
    {
        var client = clientFactory.GetClient(server);
        var httpClient = await client.CreateHttpClient();
        if (httpClient is null)
            return ProjectSyncStatus.Unknown(await client.IsSignedIn()
                ? ProjectSyncStatusErrorCode.Offline
                : ProjectSyncStatusErrorCode.NotLoggedIn);
        try
        {
            var status = await httpClient.GetFromJsonAsync<ProjectSyncStatus>($"api/fw-lite/sync/status/{projectId}");
            return status ?? ProjectSyncStatus.Unknown(ProjectSyncStatusErrorCode.Unknown, "No status returned from server");
        }
        catch (Exception e)
        {
            logger.LogError(e, "Error getting lexbox sync status");
            return ProjectSyncStatus.Unknown(ProjectSyncStatusErrorCode.Unknown, e.Message);
        }
    }

    public async Task<HttpResponseMessage?> TriggerLexboxSync(LexboxServer server, Guid projectId)
    {
        var httpClient = await clientFactory.GetClient(server).CreateHttpClient();
        if (httpClient is null) return null;
        try
        {
            return await httpClient.PostAsync($"api/fw-lite/sync/trigger/{projectId}", null);
        }
        catch (Exception e)
        {
            logger.LogError(e, "Error triggering lexbox sync");
            return null;
        }
    }

    public async Task<SyncJobResult> AwaitLexboxSyncFinished(LexboxServer server, Guid projectId, int timeoutSeconds = 15 * 60)
    {
        var client = clientFactory.GetClient(server);
        var httpClient = await client.CreateHttpClient();
        if (httpClient is null)
        {
            return await client.IsSignedIn()
                ? new SyncJobResult(SyncJobStatusEnum.UnableToSync, "Unable to reach the lexbox server, check your internet connection and try again")
                : new SyncJobResult(SyncJobStatusEnum.UnableToAuthenticate, "Unable to retrieve sync status when logged out, try again after logging in to lexbox server");
        }
        var giveUpAt = DateTime.UtcNow + TimeSpan.FromSeconds(timeoutSeconds);
        while (giveUpAt > DateTime.UtcNow)
        {
            try
            {
                // Avoid 30-second timeout by retrying every 25 seconds until max time reached
                var result = await httpClient.GetAsync(
                        $"api/fw-lite/sync/await-sync-finished/{projectId}",
                        new CancellationTokenSource(TimeSpan.FromSeconds(25)).Token);
                if (result.IsSuccessStatusCode)
                {
                    var content = await result.Content.ReadFromJsonAsync<SyncJobResult?>();
                    if (content is { Status: SyncJobStatusEnum.TimedOutAwaitingSyncStatus }) continue;
                    return content ?? new SyncJobResult(SyncJobStatusEnum.UnknownError, "Unknown error retrieving sync status");
                }
                else
                {
                    var errorMessage = await result.Content.ReadAsStringAsync();
                    return new SyncJobResult(SyncJobStatusEnum.UnknownError, errorMessage);
                }
            }
            catch (OperationCanceledException) { continue; }
            catch (Exception e)
            {
                logger.LogError(e, "Error waiting for lexbox sync to finish");
                return new SyncJobResult(SyncJobStatusEnum.UnknownError, e.ToString());
            }
        }
        logger.LogError("Timed out waiting for lexbox sync to finish");
        return new SyncJobResult(SyncJobStatusEnum.SyncJobTimedOut, "Timed out waiting for lexbox sync to finish");
    }

    public async Task<int?> CountPendingCrdtCommits(LexboxServer server, Guid projectId, SyncState localSyncState)
    {
        var httpClient = await clientFactory.GetClient(server).CreateHttpClient();
        if (httpClient is null) return null;
        try
        {
            var result = await httpClient.PostAsJsonAsync<SyncState>($"/api/crdt/{projectId}/countChanges", localSyncState);
            var text = await result.Content.ReadAsStringAsync();
            return int.Parse(text);
        }
        catch (Exception e)
        {
            logger.LogError(e, "Error counting pending changes in lexbox");
            return null;
        }
    }

    public void InvalidateProjectsCache(LexboxServer server)
    {
        lock (cacheLock)
        {
            invalidations++;
            cache.Remove(ProjectListCacheKey(server));
        }
    }

    public Task ListenForProjectChanges(ProjectData projectData, CancellationToken stoppingToken, bool kickReconnecting = false) =>
        projectChangeListener.ListenForProjectChanges(projectData, stoppingToken, kickReconnecting);

    internal static string ProjectListCacheKey(LexboxServer server) => $"Projects|{server.Authority.Authority}";
}
