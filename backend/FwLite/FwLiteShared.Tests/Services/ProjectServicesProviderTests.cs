using FwLiteShared.Events;
using FwLiteShared.Services;
using FwLiteShared.Sync;
using LcmCrdt;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using MiniLcm;
using MiniLcm.Models;
using MiniLcm.Project;
using MiniLcm.Wrappers;
using Moq;

namespace FwLiteShared.Tests.Services;

public class ProjectServicesProviderTests : IDisposable
{
    private readonly string _projectPath = Directory.CreateTempSubdirectory("fwlite-open-project-").FullName;
    private readonly ServiceProvider _services;
    private readonly ProjectServicesProvider _provider;

    public ProjectServicesProviderTests()
    {
        _services = new ServiceCollection()
            .AddLogging()
            .AddSingleton<IConfiguration>(new ConfigurationRoot([]))
            .AddLcmCrdtClient()
            .Configure<LcmCrdtConfig>(config => config.ProjectPath = _projectPath)
            .BuildServiceProvider();
        var crdtProjects = _services.GetRequiredService<CrdtProjectsService>();
        _provider = new ProjectServicesProvider(crdtProjects, _services, lexboxProjectService: null!,
            [new NoFwDataProjects()], analytics: null!,
            new StartupProjectWarmup(_services, crdtProjects, NullLogger<StartupProjectWarmup>.Instance));
    }

    public void Dispose()
    {
        _services.Dispose();
        Directory.Delete(_projectPath, recursive: true);
    }

    [Fact]
    public async Task OpeningAMissingCrdtProject_ReturnsNull()
    {
        (await _provider.OpenCrdtProject("deleted-project")).Should().BeNull();
    }

    [Fact]
    public async Task OpeningAMissingFwDataProject_ReturnsNull()
    {
        (await _provider.OpenFwDataProject("deleted-project")).Should().BeNull();
    }

    // Closing the page starts a save of the field being typed and closes the project right behind it
    [Fact]
    public async Task ClosingAProject_WaitsForARunningEntrySave()
    {
        var entry = new Entry { Id = Guid.NewGuid(), LexemeForm = { ["en"] = "typed" } };
        var saveCanFinish = new TaskCompletionSource<Entry>();
        var api = new Mock<IMiniLcmApi>();
        api.Setup(a => a.UpdateEntry(It.IsAny<Entry>(), It.IsAny<Entry>(), It.IsAny<IMiniLcmApi>())).Returns(saveCanFinish.Task);
        using var globalEventBus = new GlobalEventBus(NullLogger<GlobalEventBus>.Instance);
        using var eventBus = new ProjectEventBus(globalEventBus, NullLogger<ProjectEventBus>.Instance);
        var project = Mock.Of<IProjectIdentifier>(p => p.Name == "test" && p.DataFormat == ProjectDataFormat.FwData);
        var miniLcm = new MiniLcmJsInvokable(api.Object, Mock.Of<IBackgroundSyncService>(), project,
            NullLogger<MiniLcmJsInvokable>.Instance,
            new MiniLcmApiNotifyWrapperFactory(eventBus),
            _services.GetRequiredService<MiniLcmApiUserFacingWrappers>());
        var serviceScopeDisposed = false;
        var serviceScope = new Mock<IServiceScope>();
        serviceScope.Setup(s => s.Dispose()).Callback(() => serviceScopeDisposed = true);
        var projectScope = new ProjectScope(new AsyncServiceScope(serviceScope.Object), _provider, "test", miniLcm,
            NullLogger<ProjectScope>.Instance);

        var save = miniLcm.UpdateEntry(entry, entry);
        var closing = projectScope.CleanupAsync().AsTask();

        await Task.Delay(100);
        serviceScopeDisposed.Should().BeFalse();
        saveCanFinish.SetResult(entry);
        await save;
        await closing.WaitAsync(TimeSpan.FromSeconds(5));
        serviceScopeDisposed.Should().BeTrue();
    }

    private class NoFwDataProjects : IProjectProvider
    {
        public ProjectDataFormat DataFormat => ProjectDataFormat.FwData;
        public IEnumerable<IProjectIdentifier> ListProjects() => [];
        public IProjectIdentifier? GetProject(string name) => null;
        public ValueTask<IMiniLcmApi> OpenProject(IProjectIdentifier project, IServiceProvider serviceProvider, bool saveChangesOnDispose = true) =>
            throw new NotSupportedException();
        public ValueTask CloseProjectIfUnused(IProjectIdentifier project) => throw new NotSupportedException();
    }
}
