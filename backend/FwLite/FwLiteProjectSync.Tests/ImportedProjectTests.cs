using FwDataMiniLcmBridge;
using FwDataMiniLcmBridge.LcmUtils;
using FwLiteProjectSync.Tests.Fixtures;
using LcmCrdt;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace FwLiteProjectSync.Tests;

public class ImportedProjectTests
{
    [Fact]
    public async Task AnImportedProjectIsNotListedUntilItIsComplete()
    {
        const string folder = nameof(ImportedProjectTests);
        if (Directory.Exists(folder)) Directory.Delete(folder, true);
        using var whileImporting = new LookAtEachMessage();
        await using var services = new ServiceCollection().AddSyncServices(folder)
            .AddLogging(builder => builder.AddProvider(whileImporting).AddFilter<LookAtEachMessage>(null, LogLevel.Information))
            .BuildServiceProvider();
        await using var scope = services.CreateAsyncScope();
        var crdtPath = Directory.CreateDirectory(services.GetRequiredService<IOptions<LcmCrdtConfig>>().Value.ProjectPath).FullName;
        var fwDataPath = Directory.CreateDirectory(services.GetRequiredService<IOptions<FwDataBridgeConfig>>().Value.ProjectsFolder).FullName;
        var fwDataProject = new FwDataProject("imported", fwDataPath);
        scope.ServiceProvider.GetRequiredService<IProjectLoader>().NewProject(fwDataProject, "en", "en");
        var projects = services.GetRequiredService<CrdtProjectsService>();

        var looks = new List<(bool Exists, bool IsUnfinished, bool IsListed)>();
        whileImporting.Look = () => looks.Add((File.Exists(Path.Combine(crdtPath, "imported.sqlite")), IsUnfinished(), projects.ListProjects().Any()));
        await scope.ServiceProvider.GetRequiredService<MiniLcmImport>().Import(fwDataProject);
        whileImporting.Look = null;

        // The last message says that the import is complete
        looks[^1].Should().Be((true, false, true));
        looks[..^1].Count(look => look.Exists).Should().BeGreaterThan(10, "it has to look while the project is filled");
        looks[..^1].Where(look => look.Exists).Should().OnlyContain(look => look.IsUnfinished && !look.IsListed);
        IsUnfinished().Should().BeFalse();
        projects.ListProjects().Should().ContainSingle();

        bool IsUnfinished() => File.Exists(Path.Combine(crdtPath, "imported.sqlite.unfinished"));
    }

    /// <summary>EF logs every command to the database, and the import waits until the look is done</summary>
    private sealed class LookAtEachMessage : ILoggerProvider, ILogger
    {
        private readonly Lock _lock = new();
        private bool _isLooking;
        public Action? Look { get; set; }

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            lock (_lock)
            {
                if (Look is null || _isLooking) return;
                _isLooking = true;
                Look();
                _isLooking = false;
            }
        }

        public ILogger CreateLogger(string categoryName) => this;
        public bool IsEnabled(LogLevel logLevel) => true;
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public void Dispose() { }
    }
}
