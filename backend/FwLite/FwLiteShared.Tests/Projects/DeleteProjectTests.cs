using FwLiteShared.Events;
using FwLiteShared.Projects;
using FwLiteShared.Services;
using FwLiteShared.Sync;
using LcmCrdt;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace FwLiteShared.Tests.Projects;

public class DeleteProjectTests : IDisposable
{
    private readonly string _projectPath = Directory.CreateTempSubdirectory("fwlite-delete-project-").FullName;
    private readonly GlobalEventBus _globalBus = new(NullLogger<GlobalEventBus>.Instance);
    private readonly ServiceProvider _services;
    private readonly CrdtProjectsService _crdtProjects;
    private readonly CombinedProjectsService _projects;

    public DeleteProjectTests()
    {
        _services = new ServiceCollection()
            .AddLogging()
            .AddSingleton<IConfiguration>(new ConfigurationRoot([]))
            .AddLcmCrdtClient()
            .Configure<LcmCrdtConfig>(config => config.ProjectPath = _projectPath)
            .BuildServiceProvider();
        _crdtProjects = _services.GetRequiredService<CrdtProjectsService>();
        _projects = new CombinedProjectsService(lexboxProjectService: null!, _crdtProjects, [],
            oAuthClientFactory: null!, folderProjectOpener: null!, keepAwake: null!,
            new ProjectEventBus(_globalBus, NullLogger<ProjectEventBus>.Instance),
            new StartupProjectWarmup(_services, _crdtProjects, NullLogger<StartupProjectWarmup>.Instance),
            cache: null!, new ProjectSaveQueue(NullLogger<ProjectSaveQueue>.Instance),
            new BackgroundSyncService(_crdtProjects, NullLogger<BackgroundSyncService>.Instance, _services), languageCatalog: null!, projectDownloads: null!, _services);
    }

    public void Dispose()
    {
        _services.Dispose();
        _globalBus.Dispose();
        Directory.Delete(_projectPath, recursive: true);
    }

    [Fact]
    public async Task DeletingAProject_TellsTheOtherWindowsOnceItIsGone()
    {
        var project = await _crdtProjects.CreateProject(new("Open elsewhere", "open-elsewhere"));
        var deleted = new List<(string Name, bool FileExists)>();
        using var subscription = _globalBus.OnGlobalEvent.Subscribe(e =>
        {
            if (e is ProjectEvent { Event: ProjectDeletedEvent } projectEvent)
                deleted.Add((projectEvent.Project.Name, File.Exists(project.DbPath)));
        });

        await _projects.DeleteProject("open-elsewhere");

        deleted.Should().Equal(("open-elsewhere", false));
    }

    [Fact]
    public async Task DeletingAProject_WhoseMediaCantBeDeleted_StillTellsTheOtherWindows()
    {
        // As when a recording is still open in another program. Nothing under /proc can be deleted, not even as root.
        if (!OperatingSystem.IsLinux()) return;
        var config = _services.GetRequiredService<IOptions<LcmCrdtConfig>>().Value;
        config.UseProjectFolders = false;
        Directory.CreateSymbolicLink(config.LocalResourceCachePath(), "/proc/self");
        await _crdtProjects.CreateProject(new("Task", "task"));
        var deleted = new List<string>();
        using var subscription = _globalBus.OnGlobalEvent.Subscribe(e =>
        {
            if (e is ProjectEvent { Event: ProjectDeletedEvent } projectEvent) deleted.Add(projectEvent.Project.Name);
        });

        var delete = () => _projects.DeleteProject("task");

        await delete.Should().ThrowAsync<Exception>();
        _crdtProjects.ProjectExists("task").Should().BeFalse();
        deleted.Should().Equal("task");
    }
}
