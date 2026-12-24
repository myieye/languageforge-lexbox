using FwDataMiniLcmBridge;
using FwDataMiniLcmBridge.LcmUtils;
using FwDataMiniLcmBridge.Media;
using FwLiteProjectSync.Tests.Fixtures;
using LcmCrdt;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using SyncChecks.Checks;

namespace SyncChecks.Projects;

/// <summary>
/// A temporary folder with FLEx and FwLite projects that a scenario can change freely.
/// Every scenario needs a new one, because the code under test remembers things by path.
/// </summary>
public sealed class Workspace : IAsyncDisposable
{
    private readonly string _folder = Path.Combine(TestData.WorkspacesFolder, Guid.NewGuid().ToString("N"));
    private readonly ServiceProvider _services;
    private readonly List<AsyncServiceScope> _scopes = [];

    public Workspace()
    {
        Directory.CreateDirectory(FlexFolder);
        Directory.CreateDirectory(FwLiteFolder);
        _services = new ServiceCollection()
            .AddSyncServices(nameof(Workspace), mockFwProjectLoader: false)
            .AddSingleton<IProjectLoader, WorkspaceProjectLoader>()
            .AddSingleton<IMediaAdapter, ReferencedMediaAdapter>()
            .AddSingleton<ErrorRecorder>()
            .AddSingleton<ILoggerProvider>(s => s.GetRequiredService<ErrorRecorder>())
            .Configure<FwDataBridgeConfig>(c =>
            {
                c.ProjectsFolder = FlexFolder;
                // Old commits are from before the current version of the FLEx data model
                c.AutoMigrateLcmData = true;
            })
            .Configure<LcmCrdtConfig>(c =>
            {
                c.ProjectPath = FwLiteFolder;
                c.ThrowOnModelVersionReconcileFailure = true;
            })
            .BuildServiceProvider();
    }

    private string FlexFolder => Path.Combine(_folder, "flex");
    private string FwLiteFolder => Path.Combine(_folder, "fwlite");

    /// <param name="createFiles">Puts the project's files in place</param>
    public async Task<FlexProject> AddFlexProject(string name, Action<FwDataProject> createFiles)
    {
        var project = new FwDataProject(name, FlexFolder);
        createFiles(project);
        var flex = new FlexProject(project, _services.GetRequiredService<FwDataFactory>());
        // Migrates the files if they are from an older FLEx, so that a sync isn't blamed for that
        using (var api = flex.Open()) _ = api.ProjectId;
        await flex.CloseAndWaitUntilWritten();
        return flex;
    }

    /// <summary>Creates an FwLite project from a FLEx project that hasn't been synced before.</summary>
    public async Task<FwLiteProject> Import(FlexProject flex, string code)
    {
        // A scope can only hold one open FwLite project
        var scope = _services.CreateAsyncScope();
        _scopes.Add(scope);
        using var flexApi = flex.Open();
        var project = await scope.ServiceProvider.GetRequiredService<CrdtProjectsService>()
            .CreateProject(new(code, code, FwProjectId: flexApi.ProjectId));
        var fwLite = new FwLiteProject((CrdtMiniLcmApi)await scope.ServiceProvider.OpenCrdtProject(project), scope.ServiceProvider);
        await fwLite.Sync(flexApi);
        await fwLite.SaveSyncedState(flex);
        await flex.CloseAndWaitUntilWritten();
        return fwLite;
    }

    public async ValueTask DisposeAsync()
    {
        foreach (var scope in _scopes) await scope.DisposeAsync();
        await _services.DisposeAsync();
        if (Environment.GetEnvironmentVariable(TestData.KeepWorkspacesVariable) != "1") Directory.Delete(_folder, true);
    }
}
