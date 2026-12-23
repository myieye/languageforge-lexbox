using FwLiteShared.Analytics;
using FwLiteShared.Services;
using FwLiteShared.Sync;
using FwLiteShared.Tests.AppUpdate;
using LcmCrdt;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Hosting.Internal;
using Microsoft.Extensions.Logging.Abstractions;
using MiniLcm;
using MiniLcm.Models;
using MiniLcm.Project;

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

    [Fact]
    public async Task ClosingAProject_LetsARunningSaveFinish()
    {
        var environment = new HostingEnvironment { EnvironmentName = Environments.Production };
        await using var services = new ServiceCollection()
            .AddSingleton<IConfiguration>(new ConfigurationRoot([]))
            .AddSingleton<IHostEnvironment>(environment)
            .AddSingleton<IPreferencesService, InMemoryPreferencesService>()
            .AddFwLiteShared(environment)
            .Configure<LcmCrdtConfig>(config => config.ProjectPath = _projectPath)
            .Configure<AnalyticsConfig>(config => config.Enabled = false)
            .BuildServiceProvider();
        await services.GetRequiredService<BackgroundSyncService>().StartAsync(CancellationToken.None);
        await services.GetRequiredService<CrdtProjectsService>().CreateExampleProject("example");
        await using var circuit = services.CreateAsyncScope();
        var provider = circuit.ServiceProvider.GetRequiredService<ProjectServicesProvider>();
        var scope = await provider.OpenCrdtProject("example");
        var api = scope!.MiniLcm.Value;
        var before = (await api.GetEntries())[0];
        var after = before.Copy();
        after.CitationForm["de"] = "typed just before closing";

        var save = api.UpdateEntry(before, after);
        await scope.CleanupAsync();
        await save;

        var reopened = await provider.OpenCrdtProject("example");
        var saved = await reopened!.MiniLcm.Value.GetEntry(before.Id);
        saved!.CitationForm["de"].Should().Be("typed just before closing");
        await reopened.CleanupAsync();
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
