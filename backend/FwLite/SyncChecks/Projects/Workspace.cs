using FwDataMiniLcmBridge.LcmUtils;
using FwDataMiniLcmBridge.Media;
using FwDataMiniLcmBridge;
using FwLiteProjectSync;
using FwLiteProjectSync.Tests.Fixtures;
using LcmCrdt;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using SIL.Harmony.Config;
using SIL.IO;
using SIL.LCModel;
using SyncChecks.Checks;

namespace SyncChecks.Projects;

/// <summary>
/// A temporary folder with FLEx and FwLite projects that a scenario can change freely.
/// Every scenario needs a new one, because the code under test remembers things by path.
/// </summary>
public sealed class Workspace : IAsyncDisposable
{
    public string Folder { get; } = Path.Combine(TestData.WorkspacesFolder, Guid.NewGuid().ToString("N"));
    private readonly ServiceProvider _services;
    private readonly List<AsyncServiceScope> _scopes = [];

    /// <param name="repeatsMerges">Whether the sync repeats merges made in FLEx in FwLite</param>
    /// <param name="configureHarmony">Changes how the FwLite projects are stored</param>
    public Workspace(bool? repeatsMerges = null, Action<HarmonyConfig>? configureHarmony = null)
    {
        Directory.CreateDirectory(FlexFolder);
        Directory.CreateDirectory(FwLiteFolder);
        _services = new ServiceCollection()
            .AddSyncServices(nameof(Workspace), mockFwProjectLoader: false)
            .AddSingleton<IProjectLoader, WorkspaceProjectLoader>()
            .AddSingleton<IMediaAdapter, ReferencedMediaAdapter>()
            .Configure<FwLiteProjectSyncConfig>(c => c.RepeatFieldWorksMergesInCrdt = repeatsMerges ?? RepeatedMerges.ByDefault)
            .AddSingleton<ErrorRecorder>()
            .AddSingleton<ILoggerProvider>(s => s.GetRequiredService<ErrorRecorder>())
            .Configure<FwDataBridgeConfig>(c =>
            {
                c.ProjectsFolder = FlexFolder;
                // Old commits are from before the current version of the FLEx data model
                c.AutoMigrateLcmData = true;
                // As the sync does, so that both copies have the custom texts
                c.ReadCustomFieldValues = true;
            })
            .Configure<LcmCrdtConfig>(c =>
            {
                c.ProjectPath = FwLiteFolder;
                c.ThrowOnModelVersionReconcileFailure = true;
            })
            .PostConfigure<HarmonyConfig>(c => configureHarmony?.Invoke(c))
            .BuildServiceProvider();
    }

    private string FlexFolder => Path.Combine(Folder, "flex");
    private string FwLiteFolder => Path.Combine(Folder, "fwlite");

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

    /// <param name="fill">Adds content to the new project</param>
    public async Task<FlexProject> AddGeneratedProject(string name, string[] analysisWritingSystems, string[] vernacularWritingSystems, Action<LcmCache> fill)
    {
        var project = new FwDataProject(name, FlexFolder);
        // Disposing it waits until liblcm has written the file
        using (var cache = _services.GetRequiredService<IProjectLoader>().NewProject(project, analysisWritingSystems, vernacularWritingSystems)) fill(cache);
        return new FlexProject(project, _services.GetRequiredService<FwDataFactory>());
    }

    /// <summary>Opens a project without FwLite code around it.</summary>
    public LcmCache OpenCache(FlexProject flex) => OpenCache(flex.Project);

    public LcmCache OpenCache(FwDataProject project) => _services.GetRequiredService<IProjectLoader>().LoadCache(project);

    /// <summary>Copies a FLEx project from another workspace, with its synced state.</summary>
    public FlexProject AddCopy(FlexProject original)
    {
        var copy = new FlexProject(new FwDataProject(original.Project.Name, FlexFolder), _services.GetRequiredService<FwDataFactory>(), original);
        DirectoryHelper.Copy(original.Project.ProjectFolder, copy.Project.ProjectFolder);
        File.Copy(original.SyncedStatePath, copy.SyncedStatePath);
        return copy;
    }

    /// <summary>Copies an FwLite project from another workspace.</summary>
    public async Task<FwLiteProject> AddCopy(FwLiteProject original)
    {
        var path = Path.Combine(FwLiteFolder, Path.GetFileName(original.Api.Project.DbPath));
        await original.CopyTo(path);
        return await Open(new CrdtProject(original.Api.Project.Name, path));
    }

    /// <summary>Opens a copy of a database that another version of FwLite may have made.</summary>
    public async Task<FwLiteProject> AddFwLiteProject(string code, string database)
    {
        var path = Path.Combine(FwLiteFolder, $"{code}.sqlite");
        File.Copy(database, path);
        return await Open(new CrdtProject(code, path));
    }

    /// <summary>Creates an FwLite project from a FLEx project that hasn't been synced before.</summary>
    public async Task<FwLiteProject> Import(FlexProject flex, string code)
    {
        using var flexApi = flex.Open();
        var fwLite = await Open(await _services.GetRequiredService<CrdtProjectsService>()
            .CreateProject(new(code, code, FwProjectId: flexApi.ProjectId)));
        await fwLite.Sync(flexApi);
        await fwLite.SaveSyncedState(flex, new(flexApi.GetLexemeFormIds(), flexApi.GetAllomorphIds(), []));
        await flex.CloseAndWaitUntilWritten();
        return fwLite;
    }

    /// <summary>A new device that has downloaded these commits, all at once.</summary>
    public async Task<FwLiteProject> Download(string code, string commits)
    {
        var fwLite = await Open(await _services.GetRequiredService<CrdtProjectsService>().CreateProject(new(code, code)));
        await fwLite.ReceiveCommits(commits);
        return fwLite;
    }

    private async Task<FwLiteProject> Open(CrdtProject project)
    {
        // A scope can only hold one open FwLite project
        var scope = _services.CreateAsyncScope();
        _scopes.Add(scope);
        return new((CrdtMiniLcmApi)await scope.ServiceProvider.OpenCrdtProject(project), scope.ServiceProvider);
    }

    public async ValueTask DisposeAsync()
    {
        foreach (var scope in _scopes) await scope.DisposeAsync();
        await _services.DisposeAsync();
        if (Environment.GetEnvironmentVariable(TestData.KeepWorkspacesVariable) != "1") Directory.Delete(Folder, true);
    }
}
