using FwLiteShared.Analytics;
using FwLiteShared.Projects;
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
            new StartupProjectWarmup(_services, crdtProjects, NullLogger<StartupProjectWarmup>.Instance),
            new ProjectSaveQueue());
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
    public async Task ClosingAProject_LetsTheSentSavesFinishInOrder()
    {
        await using var services = await StartWithExampleProject();
        await using var circuit = services.CreateAsyncScope();
        var provider = circuit.ServiceProvider.GetRequiredService<ProjectServicesProvider>();
        var scope = await provider.OpenCrdtProject("example");
        var api = scope!.MiniLcm.Value;
        var before = (await api.GetEntries())[0];

        var refused = api.UpdateEntry(before, new Entry { Id = Guid.NewGuid() });
        var saves = new List<Task>();
        for (var i = 1; i <= 8; i++)
        {
            var after = WithCitationForm(before, $"typed {i}");
            saves.Add(api.UpdateEntry(before, after));
            before = after;
        }
        await scope.CleanupAsync();
        await refused.Awaiting(r => r).Should().ThrowAsync<Exception>();
        await Task.WhenAll(saves);

        var reopened = await provider.OpenCrdtProject("example");
        var saved = await reopened!.MiniLcm.Value.GetEntry(before.Id);
        saved!.CitationForm["de"].Should().Be("typed 8");
        await reopened.CleanupAsync();
    }

    [Fact]
    public async Task ClosingThePageWhileAProjectIsClosing_WaitsForTheRunningSave()
    {
        await using var services = await StartWithExampleProject();
        await using var circuit = services.CreateAsyncScope();
        var provider = circuit.ServiceProvider.GetRequiredService<ProjectServicesProvider>();
        var scope = await provider.OpenCrdtProject("example");
        var api = scope!.MiniLcm.Value;
        var before = (await api.GetEntries())[0];

        var save = api.UpdateEntry(before, WithCitationForm(before, "typed just before leaving the project"));
        var leavingTheProject = scope.CleanupAsync();
        await provider.DisposeAsync();

        save.IsCompletedSuccessfully.Should().BeTrue();
        await leavingTheProject;
        provider._projectScopes.Should().BeEmpty();
    }

    [Fact]
    public async Task ReopeningAProject_ShowsTheEditsThatAreStillBeingSaved()
    {
        await using var services = await StartWithExampleProject();
        await using var closedPage = services.CreateAsyncScope();
        var closed = await closedPage.ServiceProvider.GetRequiredService<ProjectServicesProvider>().OpenCrdtProject("example");
        var before = (await closed!.MiniLcm.Value.GetEntries())[0];
        var saves = new List<Task>();
        for (var i = 1; i <= 8; i++)
        {
            var after = WithCitationForm(before, $"typed {i}");
            saves.Add(closed.MiniLcm.Value.UpdateEntry(before, after));
            before = after;
        }

        await using var newPage = services.CreateAsyncScope();
        var reopened = await newPage.ServiceProvider.GetRequiredService<ProjectServicesProvider>().OpenCrdtProject("example");
        var entry = await reopened!.MiniLcm.Value.GetEntry(before.Id);

        entry!.CitationForm["de"].Should().Be("typed 8");
        await Task.WhenAll(saves);
    }

    [Fact]
    public async Task DeletingAnEntryOrTheProject_LetsTheSentEditsFinishFirst()
    {
        await using var services = await StartWithExampleProject();
        await using var circuit = services.CreateAsyncScope();
        var scope = await circuit.ServiceProvider.GetRequiredService<ProjectServicesProvider>().OpenCrdtProject("example");
        var api = scope!.MiniLcm.Value;
        var before = (await api.GetEntries())[0];

        List<Task> saves = [];
        for (var i = 1; i <= 8; i++)
        {
            var after = WithCitationForm(before, $"typed {i}");
            saves.Add(api.UpdateEntry(before, after));
            before = after;
        }
        saves.Add(api.DeleteEntry(before.Id));
        var leavingTheProject = scope.CleanupAsync();
        await circuit.ServiceProvider.GetRequiredService<CombinedProjectsService>().DeleteProject("example");

        saves.Should().OnlyContain(save => save.IsCompletedSuccessfully);
        await leavingTheProject;
        Directory.GetFiles(_projectPath, "example*").Should().BeEmpty();
    }

    private async Task<ServiceProvider> StartWithExampleProject()
    {
        var environment = new HostingEnvironment { EnvironmentName = Environments.Production };
        var services = new ServiceCollection()
            .AddSingleton<IConfiguration>(new ConfigurationRoot([]))
            .AddSingleton<IHostEnvironment>(environment)
            .AddSingleton<IPreferencesService, InMemoryPreferencesService>()
            .AddFwLiteShared(environment)
            .Configure<LcmCrdtConfig>(config => config.ProjectPath = _projectPath)
            .Configure<AnalyticsConfig>(config => config.Enabled = false)
            .BuildServiceProvider();
        await services.GetRequiredService<BackgroundSyncService>().StartAsync(CancellationToken.None);
        await services.GetRequiredService<CrdtProjectsService>().CreateExampleProject("example");
        return services;
    }

    private static Entry WithCitationForm(Entry entry, string citationForm)
    {
        var changed = entry.Copy();
        changed.CitationForm["de"] = citationForm;
        return changed;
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
