using FwLiteShared.Sync;
using LcmCrdt;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace FwLiteShared.Tests.Sync;

public class BackgroundSyncServiceTests : IDisposable
{
    private readonly DirectoryInfo _folder = Directory.CreateTempSubdirectory("background-sync-tests");
    private readonly SyncLog _syncs = new();
    private Action _duringSync = () => { };

    private BackgroundSyncService CreateService()
    {
        // Setting up the project is the first thing a sync does. It fails here, which ends that sync and logs its project.
        var services = new ServiceCollection()
            .AddScoped<CurrentProjectService>(_ =>
            {
                _duringSync();
                throw new InvalidOperationException("no real sync in this test");
            })
            .BuildServiceProvider();
        return new BackgroundSyncService(null!, _syncs, services);
    }

    // The service refuses triggers until it runs, which is a moment after StartAsync returns
    private async Task StartWith(BackgroundSyncService service, string code)
    {
        await service.StartAsync(default);
        for (var i = 0; ; i++)
        {
            try
            {
                service.TriggerSync(Project(code));
                return;
            }
            catch (InvalidOperationException) when (i < 300)
            {
                await Task.Delay(50);
            }
        }
    }

    // A new object each time, as every request to the web API looks up its project
    private CrdtProject Project(string code)
    {
        // The service skips a project whose file is gone
        var path = Path.Combine(_folder.FullName, $"{code}.sqlite");
        if (!File.Exists(path)) File.WriteAllText(path, "");
        return new(code, path);
    }

    public void Dispose() => _folder.Delete(true);

    [Fact]
    public async Task ManyTriggersBeforeASyncStartsNeedOneSync()
    {
        // Another project's sync keeps the service busy until everything is triggered
        using var service = CreateService();
        _duringSync = () =>
        {
            _duringSync = () => { };
            for (var i = 0; i < 20; i++) service.TriggerSync(Project("bulk"));
            service.TriggerSync(Project("other"));
        };
        await StartWith(service, "first");

        await _syncs.WaitFor("other");
        _syncs.Projects.Should().Equal("first", "bulk", "other");
        await service.StopAsync(default);
    }

    [Fact]
    public async Task ATriggerDuringASyncStartsAnotherOne()
    {
        // The running sync may have read the changes already
        using var service = CreateService();
        _duringSync = () =>
        {
            _duringSync = () => { };
            service.TriggerSync(Project("edited"));
            service.TriggerSync(Project("last"));
        };
        await StartWith(service, "edited");

        await _syncs.WaitFor("last");
        _syncs.Projects.Should().Equal("edited", "edited", "last");
        await service.StopAsync(default);
    }

    [Fact]
    public async Task AProjectDeletedWhileItWaitsIsSkippedAndCanSyncAgainLater()
    {
        using var service = CreateService();
        _duringSync = () =>
        {
            _duringSync = () => { };
            var deleted = Project("deleted");
            service.TriggerSync(deleted);
            File.Delete(deleted.DbPath);
            service.TriggerSync(Project("other"));
        };
        await StartWith(service, "first");
        await _syncs.WaitFor("other");
        _syncs.Projects.Should().Equal("first", "other");

        service.TriggerSync(Project("deleted"));

        await _syncs.WaitFor("deleted");
        await service.StopAsync(default);
    }

    private class SyncLog : ILogger<BackgroundSyncService>
    {
        private readonly List<string> _projects = [];
        public string[] Projects { get { lock (_projects) return [.. _projects]; } }

        public async Task WaitFor(string project)
        {
            for (var i = 0; i < 300 && !Projects.Contains(project); i++) await Task.Delay(50);
            Projects.Should().Contain(project);
        }

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (logLevel != LogLevel.Error) return;
            lock (_projects) _projects.Add(formatter(state, exception).Split(' ').Last());
        }

        public bool IsEnabled(LogLevel logLevel) => true;
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
    }
}
