using FwDataMiniLcmBridge;
using FwDataMiniLcmBridge.LcmUtils;
using FwLiteProjectSync.Tests.Fixtures;
using Microsoft.Extensions.DependencyInjection;
using SIL.LCModel;

namespace SyncChecks.GeneratedProjects;

/// <summary>A temporary folder to generate a project in.</summary>
public sealed class GeneratedProjectWorkspace : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("SyncChecks-generated-").FullName;
    private readonly ServiceProvider _services;

    public GeneratedProjectWorkspace()
    {
        _services = new ServiceCollection()
            .AddSyncServices(nameof(GeneratedProjectWorkspace), mockFwProjectLoader: false)
            .Configure<FwDataBridgeConfig>(c => c.ProjectsFolder = _folder)
            .BuildServiceProvider();
    }

    private IProjectLoader Loader => _services.GetRequiredService<IProjectLoader>();

    public FwDataProject NewProject(string name) => new(name, _folder);

    /// <summary>The caller disposes the result, which waits until liblcm has written the file.</summary>
    public LcmCache Create(FwDataProject project, string[] analysisWritingSystems, string[] vernacularWritingSystems) =>
        Loader.NewProject(project, analysisWritingSystems, vernacularWritingSystems);

    public LcmCache Open(FwDataProject project) => Loader.LoadCache(project);

    public void Dispose()
    {
        _services.Dispose();
        Directory.Delete(_folder, true);
    }
}
