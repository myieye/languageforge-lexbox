using System.Net.Http.Json;
using System.Text.Json.Serialization;
using FwLiteShared.Auth;
using FwLiteShared.Events;
using FwLiteShared.Services;
using LcmCrdt;
using LexCore.Entities;
using Microsoft.Extensions.Logging;
using Microsoft.JSInterop;

namespace FwLiteShared.Projects;

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum FindProjectState
{
    OnThisDevice,
    Downloading,
    CanDownload,
    NotLoggedIn,
    /// <summary>The account isn't a member, or there is no such project. The server doesn't say which.</summary>
    NotAvailable,
    /// <summary>The account may download projects without being a member, but only by their code.</summary>
    NotAMember,
    NotSetUpForFwLite,
    /// <summary>Another project on this device has the same code.</summary>
    CodeInUse,
    /// <summary>A project on this device has the same code but can't be read, so it may be this one.</summary>
    LocalProjectUnreadable,
    Offline,
    ServerError,
}

public record FindProjectResult(FindProjectState State, ProjectModel? Project = null, string? LoggedInAs = null);

/// <summary>
/// Keeps the last <see cref="OpenProjectRequest"/> until the user has answered it, also while they log in or when the
/// app is restarted. It only looks things up: downloading and opening are up to the user.
/// </summary>
public class OpenProjectService(
    IPreferencesService preferences,
    LexboxProjectService lexboxProjectService,
    CrdtProjectsService crdtProjectsService,
    ProjectDownloads projectDownloads,
    OAuthClientFactory clientFactory,
    INetworkStatus networkStatus,
    GlobalEventBus globalEventBus,
    ILogger<OpenProjectService> logger)
{
    private static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(30);
    private readonly Lock _pendingLock = new();

    /// <returns>false when the link is ignored, because it isn't one of ours</returns>
    public bool Receive(string? link)
    {
        if (!OpenProjectRequest.TryParse(link, lexboxProjectService.Servers(), out var request))
        {
            // not logging the link: anyone can send one
            logger.LogWarning("Ignored a link that doesn't open a project");
            return false;
        }

        logger.LogInformation("Received a link to a project on {Server}", request.Server.Id);
        lock (_pendingLock)
        {
            preferences.Set(nameof(PreferenceKey.PendingOpenProject), request.Link);
        }
        globalEventBus.PublishEvent(new OpenProjectRequestedEvent());
        return true;
    }

    [JSInvokable]
    public OpenProjectRequest? PendingRequest()
    {
        var link = preferences.Get(nameof(PreferenceKey.PendingOpenProject));
        return OpenProjectRequest.TryParse(link, lexboxProjectService.Servers(), out var request) ? request : null;
    }

    /// <summary>Forgets the request, unless another one arrived in the meantime.</summary>
    [JSInvokable]
    public void FinishRequest(OpenProjectRequest request)
    {
        lock (_pendingLock)
        {
            if (preferences.Get(nameof(PreferenceKey.PendingOpenProject)) == request.Link)
                preferences.Remove(nameof(PreferenceKey.PendingOpenProject));
        }
    }

    [JSInvokable]
    public async Task<FindProjectResult> FindProject(OpenProjectRequest request)
    {
        var server = lexboxProjectService.Servers().FirstOrDefault(s => s.Id == request.Server.Id)
            ?? throw new ArgumentException("Unknown server");
        if (projectDownloads.Find(request.ProjectId) is { } downloading) return new(FindProjectState.Downloading, downloading);
        if (await FindOnThisDevice(request.ProjectId) is { } local)
        {
            return new(FindProjectState.OnThisDevice, new ProjectModel(local.Data?.Name ?? local.Name, local.Name,
                Crdt: true, Fwdata: false, Lexbox: local.Data?.OriginDomain is not null, Server: lexboxProjectService.GetServer(local.Data), Id: request.ProjectId));
        }

        var client = clientFactory.GetClient(server);
        if (!await client.IsSignedIn())
            return new(networkStatus.IsOnline ? FindProjectState.NotLoggedIn : FindProjectState.Offline);

        // the login holds the list of projects, and they may have joined this one just now
        await client.RefreshToken();
        using var httpClient = await client.CreateHttpClient();
        if (httpClient is null)
            return new(await client.IsSignedIn() ? FindProjectState.Offline : FindProjectState.NotLoggedIn);

        ListProjectsResult list;
        try
        {
            using var timeout = new CancellationTokenSource(RequestTimeout);
            list = await httpClient.GetFromJsonAsync<ListProjectsResult>("api/crdt/listProjectsV2",
                LexboxProjectService.ListProjectsJsonOptions, timeout.Token) ?? new([], false);
        }
        catch (Exception e) when (e is OperationCanceledException or HttpRequestException { StatusCode: null })
        {
            logger.LogInformation(e, "Couldn't reach {Server} to find a project", server.Authority);
            return new(FindProjectState.Offline);
        }
        catch (Exception e)
        {
            logger.LogError(e, "Error finding a project on {Server}", server.Authority);
            return new(FindProjectState.ServerError);
        }
        // the home page may still show the list from before they joined
        lexboxProjectService.InvalidateProjectsCache(server);

        var loggedInAs = await client.GetCurrentName();
        var project = list.Projects.FirstOrDefault(p => p.Id == request.ProjectId);
        if (project is null)
            return new(list.CanDownloadByCode ? FindProjectState.NotAMember : FindProjectState.NotAvailable, LoggedInAs: loggedInAs);
        var model = new ProjectModel(project.Name, project.Code, Crdt: project.IsCrdtProject, Fwdata: false, Lexbox: true, project.Role, server, project.Id);
        var state = !project.IsCrdtProject ? FindProjectState.NotSetUpForFwLite
            : crdtProjectsService.GetProject(project.Code) switch
            {
                null => FindProjectState.CanDownload,
                { Data: null } => FindProjectState.LocalProjectUnreadable,
                _ => FindProjectState.CodeInUse,
            };
        return new(state, model, loggedInAs);
    }

    private async Task<CrdtProject?> FindOnThisDevice(Guid projectId)
    {
        if (crdtProjectsService.GetProject(projectId) is { } project) return project;
        try
        {
            // ids are only known once a project's data is loaded, which can migrate its database
            await Task.Run(async () => await crdtProjectsService.EnsureProjectDataCacheIsLoaded());
        }
        catch (Exception e)
        {
            logger.LogError(e, "Failed to load the data of a project");
        }
        return crdtProjectsService.GetProject(projectId);
    }
}
