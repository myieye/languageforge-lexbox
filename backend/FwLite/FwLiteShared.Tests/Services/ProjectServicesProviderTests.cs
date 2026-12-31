using System.Collections.Concurrent;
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
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using MiniLcm;
using MiniLcm.Models;
using MiniLcm.Project;

namespace FwLiteShared.Tests.Services;

public class ProjectServicesProviderTests : IDisposable
{
    private readonly string _projectPath = Directory.CreateTempSubdirectory("fwlite-open-project-").FullName;
    private readonly FakeTimeProvider _time = new();
    private readonly QueueLog _queueLog = new();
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
            new ProjectSaveQueue(NullLogger<ProjectSaveQueue>.Instance));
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

        var refused = api.UpdateEntryOverNewer(before, new Entry { Id = Guid.NewGuid() });
        var saves = new List<Task>();
        for (var i = 1; i <= 8; i++)
        {
            var after = WithCitationForm(before, $"typed {i}");
            saves.Add(api.UpdateEntryOverNewer(before, after));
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

        var save = api.UpdateEntryOverNewer(before, WithCitationForm(before, "typed just before leaving the project"));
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
            saves.Add(closed.MiniLcm.Value.UpdateEntryOverNewer(before, after));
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
            saves.Add(api.UpdateEntryOverNewer(before, after));
            before = after;
        }
        saves.Add(api.DeleteEntry(before.Id));
        var leavingTheProject = scope.CleanupAsync();
        await circuit.ServiceProvider.GetRequiredService<CombinedProjectsService>().DeleteProject("example");

        saves.Should().OnlyContain(save => save.IsCompletedSuccessfully);
        await leavingTheProject;
        Directory.GetFiles(_projectPath, "example*").Should().BeEmpty();
    }

    [Fact]
    public async Task ClosingThePageDuringALongSync_LetsTheSentSavesFinish()
    {
        await using var services = await StartWithExampleProject();
        var circuit = services.CreateAsyncScope();
        var scope = await circuit.ServiceProvider.GetRequiredService<ProjectServicesProvider>().OpenCrdtProject("example");
        var api = scope!.MiniLcm.Value;
        var before = (await api.GetEntries())[0];
        var sync = HoldUpSaves(services);

        var save = api.UpdateEntryOverNewer(before, WithCitationForm(before, "typed during a sync"));
        var closing = circuit.DisposeAsync().AsTask();
        _time.Advance(TimeSpan.FromHours(1));
        await Task.WhenAny(closing, Task.Delay(200));
        closing.IsCompleted.Should().BeFalse();

        sync.SetResult(true);
        await closing;
        await save;
        await using var newPage = services.CreateAsyncScope();
        var reopened = await newPage.ServiceProvider.GetRequiredService<ProjectServicesProvider>().OpenCrdtProject("example");
        (await reopened!.MiniLcm.Value.GetEntry(before.Id))!.CitationForm["de"].Should().Be("typed during a sync");
    }

    [Fact]
    public async Task SavesThatFailAfterThePageClosed_AreLoggedAndTheOthersAreSaved()
    {
        await using var services = await StartWithExampleProject();
        var circuit = services.CreateAsyncScope();
        var scope = await circuit.ServiceProvider.GetRequiredService<ProjectServicesProvider>().OpenCrdtProject("example");
        var api = scope!.MiniLcm.Value;
        var before = (await api.GetEntries())[0];
        var deleted = before.Copy();
        deleted.Id = Guid.NewGuid();
        var sync = HoldUpSaves(services);

        var refused = api.UpdateEntryOverNewer(deleted, WithCitationForm(deleted, "refused"));
        var saved = api.UpdateEntryOverNewer(before, WithCitationForm(before, "typed next"));
        var refusedLast = api.UpdateEntryOverNewer(deleted, WithCitationForm(deleted, "refused last"));
        var closing = circuit.DisposeAsync().AsTask();
        sync.SetResult(true);
        await closing;

        (await saved).Saved.CitationForm["de"].Should().Be("typed next");
        _queueLog.Errors.Should().Equal(refused.Exception!.InnerException, refusedLast.Exception!.InnerException);
    }

    [Fact]
    public async Task ReopeningAProjectDuringALongSync_OpensItAfterAWhile()
    {
        await using var services = await StartWithExampleProject();
        var sync = HoldUpSaves(services);
        await using var circuit = services.CreateAsyncScope();

        var opening = circuit.ServiceProvider.GetRequiredService<ProjectServicesProvider>().OpenCrdtProject("example");
        while (!opening.IsCompleted)
        {
            _time.Advance(TimeSpan.FromSeconds(30));
            await Task.WhenAny(opening, Task.Delay(50));
        }

        (await opening).Should().NotBeNull();
        sync.SetResult(true);
    }

    [Fact]
    public async Task QuittingTheApp_LetsTheSentSavesFinish()
    {
        await using var services = await StartWithExampleProject();
        // not disposed, because that would wait forever if the test fails
        var circuit = services.CreateAsyncScope();
        var scope = await circuit.ServiceProvider.GetRequiredService<ProjectServicesProvider>().OpenCrdtProject("example");
        var api = scope!.MiniLcm.Value;
        var before = (await api.GetEntries())[0];
        var sync = HoldUpSaves(services);
        var save = api.UpdateEntryOverNewer(before, WithCitationForm(before, "typed just before quitting"));

        // the web host cancels the token when it has waited long enough
        var quitting = StopHostedServices(services, new CancellationToken(canceled: true));
        _time.Advance(TimeSpan.FromMinutes(4));
        await Task.WhenAny(quitting, Task.Delay(200));
        quitting.IsCompleted.Should().BeFalse();
        sync.SetResult(true);
        await quitting;

        save.IsCompletedSuccessfully.Should().BeTrue();
    }

    [Fact]
    public async Task QuittingTheApp_GivesUpOnASaveThatHangs()
    {
        await using var services = await StartWithExampleProject();
        HoldUpSaves(services);

        var quitting = StopHostedServices(services, CancellationToken.None);
        while (!quitting.IsCompleted)
        {
            _time.Advance(TimeSpan.FromMinutes(5));
            await Task.WhenAny(quitting, Task.Delay(50));
        }

        await quitting;
    }

    /// <summary>Nothing runs on the UI thread of an app any more once its last window is closed.</summary>
    [Fact]
    public async Task SavesDontNeedTheThreadTheyWereSentFrom()
    {
        await using var services = await StartWithExampleProject();
        var circuit = services.CreateAsyncScope();
        var scope = await circuit.ServiceProvider.GetRequiredService<ProjectServicesProvider>().OpenCrdtProject("example");
        var api = scope!.MiniLcm.Value;
        var before = (await api.GetEntries())[0];
        var first = WithCitationForm(before, "typed 1");

        var testContext = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(new ClosedWindow());
        Task[] saves = [api.UpdateEntryOverNewer(before, first), api.UpdateEntryOverNewer(first, WithCitationForm(first, "typed 2"))];
        SynchronizationContext.SetSynchronizationContext(testContext);

        await Task.WhenAll(saves).WaitAsync(TimeSpan.FromSeconds(30));
    }

    private class ClosedWindow : SynchronizationContext
    {
        public override void Post(SendOrPostCallback d, object? state) { }
    }

    /// <summary>What a sync does that holds the database; complete the result to end it.</summary>
    private static TaskCompletionSource<bool> HoldUpSaves(IServiceProvider services)
    {
        var sync = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var project = services.GetRequiredService<CrdtProjectsService>().GetProject("example")!;
        _ = services.GetRequiredService<ProjectSaveQueue>().Run(project, () => sync.Task);
        return sync;
    }

    private static async Task StopHostedServices(IServiceProvider services, CancellationToken token)
    {
        foreach (var service in services.GetServices<IHostedService>()) await service.StopAsync(token);
    }

    private async Task<ServiceProvider> StartWithExampleProject()
    {
        var environment = new HostingEnvironment { EnvironmentName = Environments.Production };
        var services = new ServiceCollection()
            .AddSingleton<IConfiguration>(new ConfigurationRoot([]))
            .AddSingleton<IHostEnvironment>(environment)
            .AddSingleton<IPreferencesService, InMemoryPreferencesService>()
            .AddFwLiteShared(environment)
            .AddSingleton<TimeProvider>(_time)
            .AddSingleton<ILogger<ProjectSaveQueue>>(_queueLog)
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

    private class QueueLog : ILogger<ProjectSaveQueue>
    {
        public ConcurrentQueue<Exception?> Errors { get; } = [];
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;
        public void Log<TState>(LogLevel level, EventId id, TState state, Exception? e, Func<TState, Exception?, string> format)
        {
            if (level >= LogLevel.Warning) Errors.Enqueue(e);
        }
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
