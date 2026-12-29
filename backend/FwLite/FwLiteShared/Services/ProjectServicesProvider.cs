using System.Collections.Concurrent;
using FwLiteShared.Analytics;
using FwLiteShared.Auth;
using FwLiteShared.Projects;
using FwLiteShared.Sync;
using LcmCrdt;
using LexCore.Utils;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.JSInterop;
using MiniLcm;
using MiniLcm.Models;
using MiniLcm.Project;

namespace FwLiteShared.Services;

//this service is special, it is scoped, but it should not inject any scoped project services
public class ProjectServicesProvider(
    CrdtProjectsService crdtProjectsService,
    IServiceProvider serviceProvider,
    LexboxProjectService lexboxProjectService,
    IEnumerable<IProjectProvider> projectProviders,
    IAnalyticsService analytics,
    StartupProjectWarmup startupProjectWarmup,
    ProjectSaveQueue saveQueue
): IAsyncDisposable
{
    private IProjectProvider? FwDataProjectProvider =>
        projectProviders.FirstOrDefault(p => p.DataFormat == ProjectDataFormat.FwData);
    internal readonly ConcurrentDictionary<ProjectScope, ProjectScope> _projectScopes = new();

    public async ValueTask DisposeAsync()
    {
        // Side by side, so a project whose saves have to wait doesn't keep the others open
        await Task.WhenAll(_projectScopes.Values.Select(projectScope => projectScope.CleanupAsync().AsTask()));
    }

    [JSInvokable]
    public async Task DisposeService(DotNetObjectReference<IAsyncDisposable> service)
    {
        await service.Value.DisposeAsync();
    }

    [JSInvokable]
    public string? TryGetCrdtProjectName(string code)
    {
        var crdtProject = crdtProjectsService.GetProject(code);
        return crdtProject?.Data?.Name;
    }

    /// <returns>null when the project doesn't exist (any more), e.g. the saved last page points at a deleted project</returns>
    [JSInvokable]
    public Task<ProjectScope?> OpenCrdtProject(string code)
    {
        return Task.Run<ProjectScope?>(async () =>
        {
            await startupProjectWarmup.WaitFor(code);
            var project = crdtProjectsService.GetProject(code);
            if (project is null) return null;
            await saveQueue.WaitBrieflyForSentSaves(project);
            var serviceScope = serviceProvider.CreateAsyncScope();
            ProjectScope? scope = null;
            try
            {
                var scopedServices = serviceScope.ServiceProvider;
                var server = lexboxProjectService.GetServer(project.Data);
                var currentProjectService = scopedServices.GetRequiredService<CurrentProjectService>();
                var projectData = await currentProjectService.SetupProjectContext(project);
                scopedServices.GetRequiredService<BackgroundSyncService>().TriggerSync(project);
                var miniLcm = ActivatorUtilities.CreateInstance<MiniLcmJsInvokable>(scopedServices, project);
                scope = ProjectScope.Create(serviceScope, this, projectData.Name, miniLcm);
                scope.ProjectData = projectData;
                scope.Server = server;
                scope.SetCrdtServices(
                    ActivatorUtilities.CreateInstance<HistoryServiceJsInvokable>(scopedServices, project),
                    ActivatorUtilities.CreateInstance<SyncServiceJsInvokable>(scopedServices),
                    ActivatorUtilities.CreateInstance<MediaFilesServiceJsInvokable>(scopedServices)
                );
                _projectScopes.TryAdd(scope, scope);
                MixpanelAnalytics.RecordProjectOpened(analytics, projectData, server);
                return scope;
            }
            catch
            {
                if (scope is not null) await scope.CleanupAsync();
                else await serviceScope.DisposeAsync();
                throw;
            }
        });
    }

    /// <returns>null when the project doesn't exist (any more)</returns>
    [JSInvokable]
    public Task<ProjectScope?> OpenFwDataProject(string projectName)
    {
        return Task.Run<ProjectScope?>(async () =>
        {
            var projectProvider = FwDataProjectProvider ??
                                  throw new InvalidOperationException("FwData Project provider is not available");
            var project = projectProvider.GetProject(projectName);
            if (project is null) return null;
            await saveQueue.WaitBrieflyForSentSaves(project);
            var serviceScope = serviceProvider.CreateAsyncScope();
            ProjectScope? scope = null;
            IMiniLcmApi? api = null;
            try
            {
                var scopedServices = serviceScope.ServiceProvider;
                api = await projectProvider.OpenProject(project, scopedServices);
                var miniLcm = ActivatorUtilities.CreateInstance<MiniLcmJsInvokable>(scopedServices, api, project);
                scope = ProjectScope.Create(serviceScope, this, projectName, miniLcm);
                var openApi = api;
                scope.AfterCleanup = async () =>
                {
                    // The api doesn't come from DI, so nothing else disposes it. Disposing it saves,
                    // and it stops counting as a user of the project, so the project can be closed
                    // now instead of staying loaded until its cache entry expires.
                    openApi.Dispose();
                    await projectProvider.CloseProjectIfUnused(project);
                };
                _projectScopes.TryAdd(scope, scope);
                return scope;
            }
            catch
            {
                if (scope is not null) await scope.CleanupAsync();
                else
                {
                    api?.Dispose();
                    await serviceScope.DisposeAsync();
                }
                throw;
            }
        });
    }
}

public class ProjectScope
{
    private static readonly ObjectFactory<ProjectScope> ProjectScopeFactory =
        ActivatorUtilities.CreateFactory<ProjectScope>(
        [
            typeof(AsyncServiceScope),
            typeof(ProjectServicesProvider),
            typeof(string),
            typeof(MiniLcmJsInvokable)
        ]);
    public static ProjectScope Create(
        AsyncServiceScope serviceScope,
        ProjectServicesProvider projectServicesProvider,
        string projectName,
        MiniLcmJsInvokable miniLcm)
    {
        return ProjectScopeFactory.Invoke(serviceScope.ServiceProvider,
        [
            serviceScope,
            projectServicesProvider,
            projectName,
            miniLcm
        ]);
    }

    public ProjectScope(AsyncServiceScope serviceScope,
        ProjectServicesProvider projectServicesProvider,
        string projectName,
        MiniLcmJsInvokable miniLcm,
        ILogger<ProjectScope> logger)
    {
        ProjectName = projectName;
        MiniLcm = DotNetObjectReference.Create(miniLcm);
        // Only once: a page can close while the project it just left is still finishing a save.
        Task? cleanup = null;
        Cleanup = DotNetObjectReference.Create(Defer.Async(() => cleanup ??= DisposeAll()));

        async Task DisposeAll()
        {
            logger.LogInformation("Disposing project scope {ProjectName}", projectName);
            HistoryService?.Dispose();
            SyncService?.Dispose();
            MediaFilesService?.Dispose();

            await miniLcm.WaitForSentSaves();
            // An error must not skip the rest of this cleanup, or the other scopes' cleanup on shutdown
            try
            {
                MiniLcm.Value.Dispose();
                MiniLcm.Dispose();
                await serviceScope.DisposeAsync();
            }
            catch (Exception e)
            {
                logger.LogError(e, "Error disposing project scope {ProjectName}", projectName);
            }
            try
            {
                if (AfterCleanup is not null) await AfterCleanup();
            }
            catch (Exception e)
            {
                logger.LogError(e, "Error after disposing project scope {ProjectName}", projectName);
            }
            //cleanup the dotnet object reference, this will not trigger this callback again
            Cleanup?.Dispose();
            Cleanup = null;
            projectServicesProvider._projectScopes.TryRemove(this, out _);
        }
    }

    public void SetCrdtServices(
        HistoryServiceJsInvokable historyService,
        SyncServiceJsInvokable syncService,
        MediaFilesServiceJsInvokable mediaFilesService)
    {
        HistoryService = DotNetObjectReference.Create(historyService);
        SyncService = DotNetObjectReference.Create(syncService);
        MediaFilesService = DotNetObjectReference.Create(mediaFilesService);
    }

    public ValueTask CleanupAsync()
    {
        return Cleanup?.Value.DisposeAsync() ?? ValueTask.CompletedTask;
    }

    public DotNetObjectReference<IAsyncDisposable>? Cleanup { get; set; }
    // Runs after the scope is disposed. Internal, so it isn't serialized to JS.
    internal Func<Task>? AfterCleanup { get; set; }
    public string ProjectName { get; set; }
    public LexboxServer? Server { get; set; }
    public ProjectData? ProjectData { get; set; }
    public DotNetObjectReference<MiniLcmJsInvokable> MiniLcm { get; set; }
    public DotNetObjectReference<HistoryServiceJsInvokable>? HistoryService { get; set; }
    public DotNetObjectReference<SyncServiceJsInvokable>? SyncService { get; set; }
    public DotNetObjectReference<MediaFilesServiceJsInvokable>? MediaFilesService { get; set; }
}
