using System.Text.Json;
using System.Text.Json.Nodes;
using LcmCrdt.Changes;
using LcmCrdt.Data;
using LcmCrdt.FullTextSearch;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using MiniLcm.Media;
using SIL.Harmony;
using SIL.Harmony.Changes;
using SIL.Harmony.Db;
using SIL.Harmony.Resource;
using SystemTextJsonPatch;

namespace LcmCrdt.Tests;

/// <summary>Opens a project that the last release (model version 2) wrote, which rebuilds it.</summary>
public class ModelVersionRebuildTests : IAsyncLifetime
{
    private const string ModelVersionsKey = "harmony:modelVersions";
    private const int LastReleasedVersion = 2;

    private readonly MiniLcmApiFixture _oldApp = MiniLcmApiFixture.Create(fileBacked: true);
    private readonly string _folder = Directory.CreateTempSubdirectory("rebuild-tests").FullName;
    private readonly List<LogEntry> _errors = [];
    private Entry _entry = null!;

    public async Task InitializeAsync()
    {
        await _oldApp.InitializeAsync();
        _entry = await _oldApp.Api.CreateEntry(new Entry
        {
            LexemeForm = { ["en"] = "word" },
            Senses = [new Sense { Id = Guid.NewGuid(), Gloss = { ["en"] = "gloss" }, Definition = { ["en"] = new RichString("before", "en") } }]
        });
    }

    public async Task DisposeAsync()
    {
        await _oldApp.DisposeAsync();
        SqliteConnection.ClearAllPools();
        Directory.Delete(_folder, true);
    }

    [Fact]
    public async Task RepairsAnEditThatAnOlderAppStoredButCouldNotRead()
    {
        await ReceiveADefinitionTheOldAppCanNotRead();
        await StoreLastReleasedVersion();

        await using var app = await Open(await CopyDatabase());

        (await DefinitionIn(app)).Should().Be("formatted");
        await using var dbContext = await NewDbContext(app);
        (await dbContext.Set<EntrySearchRecord>().SingleAsync()).Definition.Should().Be("formatted");
        _errors.Should().BeEmpty();
    }

    /// <summary>The release before the last one doesn't know plugins, so it stored their changes without applying them.</summary>
    [Fact]
    public async Task AppliesNewKindsOfChangesThatAnOlderAppStored()
    {
        var plugin = Guid.NewGuid();
        await _oldApp.DataModel.AddChange(Guid.NewGuid(), new CreatePluginChange(plugin, new Plugin { Name = "plugin", MediaUri = MediaUri.NotFound }));
        await _oldApp.DataModel.AddChange(Guid.NewGuid(), new EditPluginChange(plugin, new Plugin { Name = "edited", MediaUri = MediaUri.NotFound, Contexts = ["entry"] }));
        (await OlderApp.StoreChanges(_oldApp, version: 1)).Should().BeEquivalentTo(nameof(CreatePluginChange), nameof(EditPluginChange));
        await _oldApp.DbContext.Database.ExecuteSqlAsync($"DELETE FROM Plugin WHERE Id = {plugin}");
        await _oldApp.DbContext.Database.ExecuteSqlAsync($"DELETE FROM Snapshots WHERE EntityId = {plugin}");
        await OlderApp.StoreModelVersion(_oldApp.DataModel, version: 1);

        await using var app = await Open(await CopyDatabase());

        _errors.Should().BeEmpty();
        var upgraded = await app.GetRequiredService<DataModel>().GetLatest<Plugin>(plugin);
        upgraded!.Name.Should().Be("edited");
        upgraded.Contexts.Should().Equal("entry");
    }

    [Fact]
    public async Task KeepsWhatIsOnlyOnThisDevice()
    {
        var comment = Guid.NewGuid();
        _oldApp.DbContext.UnreadComments.Add(new UnreadComment { CommentId = comment, CommentThreadId = Guid.NewGuid(), MarkedUnreadAt = DateTimeOffset.UtcNow });
        _oldApp.DbContext.Add(new LocalResource { Id = Guid.NewGuid(), LocalPath = "recording.wav" });
        await _oldApp.DbContext.SaveChangesAsync();
        await _oldApp.DataModel.SetLocalState("app:key", "value");
        var projectData = await _oldApp.DbContext.ProjectData.AsNoTracking().SingleAsync();
        await StoreLastReleasedVersion();
        var snapshotsBefore = await SnapshotIds(_oldApp.DbContext);

        await using var app = await Open(await CopyDatabase());
        await using var dbContext = await NewDbContext(app);

        (await SnapshotIds(dbContext)).Should().HaveSameCount(snapshotsBefore).And.NotIntersectWith(snapshotsBefore);
        (await dbContext.UnreadComments.SingleAsync()).CommentId.Should().Be(comment);
        (await dbContext.Set<LocalResource>().SingleAsync()).LocalPath.Should().Be("recording.wav");
        (await app.GetRequiredService<DataModel>().GetLocalState<string>("app:key")).Should().Be("value");
        (await dbContext.ProjectData.SingleAsync()).Should().Be(projectData);
        (await dbContext.Set<EntrySearchRecord>().CountAsync()).Should().Be(1);
    }

    [Fact]
    public async Task AFailedRebuildIsReportedAndChangesNothing_AndTheNextOneRepairs()
    {
        await ReceiveADefinitionTheOldAppCanNotRead();
        await StoreLastReleasedVersion();
        var snapshotsBefore = await SnapshotIds(_oldApp.DbContext);
        var projectId = (await _oldApp.DbContext.ProjectData.SingleAsync()).Id;

        string afterFailure;
        await using (var app = await OpenAndFailRebuild(await CopyDatabase()))
        {
            (await DefinitionIn(app)).Should().Be("before", "the project opens as it was");
            await using var dbContext = await NewDbContext(app);
            (await SnapshotIds(dbContext)).Should().Equal(snapshotsBefore);
            var error = _errors.Should().ContainSingle().Subject;
            error.Exception.Should().BeOfType<InvalidOperationException>().Which.Message.Should().Be(FailingInterceptor.Message);
            error.Arguments["ProjectId"].Should().Be(projectId);
            error.Arguments["StoredModelVersion"].Should().Be(LastReleasedVersion);
            error.Arguments["CurrentModelVersion"].Should().Be(_oldApp.HarmonyConfig.CurrentModelVersion);
            afterFailure = await CopyDatabase(dbContext);
        }

        await using var nextStart = await Open(afterFailure);
        (await DefinitionIn(nextStart)).Should().Be("formatted");
    }

    /// <summary>Killed when the rebuild had written everything, and maybe also before that, when it was migrating.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AnAppKilledDuringTheRebuild_RebuildsOnTheNextStart(bool killedWhileMigratingToo)
    {
        await ReceiveADefinitionTheOldAppCanNotRead();
        await StoreLastReleasedVersion();
        var path = await CopyDatabase();
        if (killedWhileMigratingToo) await TakeMigrationLock(path);

        var killed = new KilledApp(path, Path.Combine(_folder, "killed.sqlite"));
        await using (await Open(path, services => services.AddSingleton<IProjectedEntityInterceptor>(killed)))
        {
            killed.Copied.Should().BeTrue();
        }
        await using var nextStart = await Open(killed.CopyPath);

        (await DefinitionIn(nextStart)).Should().Be("formatted");
        (await nextStart.GetRequiredService<DataModel>().GetLocalState<JsonNode>(ModelVersionsKey))!["Version"]!.GetValue<int>()
            .Should().Be(_oldApp.HarmonyConfig.CurrentModelVersion);
        _errors.Should().BeEmpty();
    }

    /// <summary>
    /// The old app stored a new kind of change without a snapshot, and the rebuild that would read it failed. An edit of
    /// that word then can't be applied, and must not be lost or half stored.
    /// </summary>
    [Fact]
    public async Task AfterAFailedRebuild_AnEditOfAMissingWordWaitsForTheNextOne()
    {
        var word = await _oldApp.Api.CreateEntry(new Entry { LexemeForm = { ["en"] = "missing" } });
        await StoreLastReleasedVersion();
        await _oldApp.DbContext.Database.ExecuteSqlAsync($"DELETE FROM Entry WHERE Id = {word.Id}");
        await _oldApp.DbContext.Database.ExecuteSqlAsync($"DELETE FROM Snapshots WHERE EntityId = {word.Id}");
        var edit = Received(word.Id, new JsonPatchChange<Entry>(word.Id, new JsonPatchDocument<Entry>().Replace(e => e.LexemeForm["en"], "edited")));

        string afterFailure;
        await using (var app = await OpenAndFailRebuild(await CopyDatabase()))
        {
            var download = () => ((ISyncable)app.GetRequiredService<DataModel>()).AddRangeFromSync(edit());
            await download.Should().ThrowAsync<NotSupportedException>();
            await using var dbContext = await NewDbContext(app);
            (await dbContext.Set<Commit>().AnyAsync(c => c.Id == edit()[0].Id)).Should().BeFalse("it is downloaded again");
            afterFailure = await CopyDatabase(dbContext);
        }

        await using var nextStart = await Open(afterFailure);
        await ((ISyncable)nextStart.GetRequiredService<DataModel>()).AddRangeFromSync(edit());
        (await nextStart.GetRequiredService<IMiniLcmApi>().GetEntry(word.Id))!.LexemeForm["en"].Should().Be("edited");
    }

    [Fact]
    public async Task AProjectWhoseVersionsCanNotBeReadStillOpens()
    {
        await _oldApp.DataModel.SetLocalState(ModelVersionsKey, "not versions");

        await using var app = await Open(await CopyDatabase());

        (await DefinitionIn(app)).Should().Be("before");
        _errors.Should().ContainSingle().Which.Arguments["StoredModelVersion"].Should().BeNull();
    }

    [Fact]
    public async Task TwoAppsOpenTheSameProject_OneRebuildsItAndBothSeeTheResult()
    {
        await ReceiveADefinitionTheOldAppCanNotRead();
        await StoreLastReleasedVersion();
        var path = await CopyDatabase();
        await using var first = NewApp();
        await using var second = NewApp();
        var firstModel = await ModelOf(first, path);
        // Harmony's lock is per connection string, so another spelling of the path stands for another process
        var secondModel = await ModelOf(second, Path.Combine(_folder, ".", Path.GetFileName(path)));

        var results = await Task.WhenAll(
            Task.Run(firstModel.ReconcileModelVersions),
            Task.Run(secondModel.ReconcileModelVersions));

        results.Where(r => r.FullRegeneration).Should().ContainSingle();
        foreach (var model in new[] { firstModel, secondModel })
        {
            (await model.GetLatest<Sense>(_entry.Senses[0].Id))!.Definition["en"].GetPlainText().Should().Be("formatted");
        }
    }

    /// <summary>
    /// Going back to a build without a table, Harmony has to recognize it by its key (see CrdtRepository.EmptyUnknownProjectedTables).
    /// So every table that our migrations made for an object has to have that key, and no other table.
    /// </summary>
    [Fact]
    public async Task OlderAppsRecognizeOurProjectedTables()
    {
        var model = _oldApp.DbContext.Model;
        var projected = _oldApp.HarmonyConfig.ObjectTypes.Select(t => model.FindEntityType(t)!.GetTableName());

        var recognized = await _oldApp.DbContext.Database.SqlQueryRaw<string>(
            """
            SELECT t.name AS Value FROM sqlite_master t JOIN pragma_foreign_key_list(t.name) fk
            WHERE t.type = 'table' AND fk."from" = 'SnapshotId' AND fk."table" = 'Snapshots' AND fk.on_delete = 'SET NULL'
              AND EXISTS (SELECT 1 FROM pragma_index_list(t.name) i WHERE i."unique" AND NOT i.partial
                AND (SELECT group_concat(ifnull(c.name, '')) FROM pragma_index_info(i.name) c) = 'SnapshotId')
            """).ToArrayAsync();

        recognized.Should().BeEquivalentTo(projected);
    }

    private async Task ReceiveADefinitionTheOldAppCanNotRead()
    {
        var senseId = _entry.Senses[0].Id;
        var patch = new JsonPatchDocument<Sense>().Replace(s => s.Definition["en"],
            new RichString([new RichSpan { Text = "formatted", Ws = "en", Bold = RichTextToggle.On }]));
        await ((ISyncable)_oldApp.DataModel).AddRangeFromSync(Received(senseId, new JsonPatchChange<Sense>(senseId, patch))());
        // What the last release makes of it: the change is there, but its snapshot and row don't have it
        await _oldApp.DbContext.Database.ExecuteSqlRawAsync("UPDATE Snapshots SET Entity = replace(Entity, 'formatted', 'before')");
        await _oldApp.DbContext.Database.ExecuteSqlRawAsync("UPDATE Sense SET Definition = replace(Definition, 'formatted', 'before')");
        await _oldApp.DbContext.Database.ExecuteSqlRawAsync("UPDATE EntrySearchRecord SET Definition = replace(Definition, 'formatted', 'before')");
    }

    /// <summary>A commit of the last release as Lexbox sends it: in camelCase, which is also how it gets stored.</summary>
    private static Func<Commit[]> Received(Guid entityId, IChange change)
    {
        var commitId = Guid.NewGuid();
        var commit = new
        {
            Id = commitId,
            ClientId = Guid.NewGuid(),
            HybridDateTime = new { DateTime = DateTimeOffset.UtcNow.AddHours(1), Counter = 0 },
            Metadata = new { },
            ChangeEntities = new[]
            {
                new { Index = 0, CommitId = commitId, EntityId = entityId, AuthoredModelVersion = LastReleasedVersion, Change = change }
            }
        };
        var options = TestJsonOptions.Sync();
        var json = JsonSerializer.Serialize(new[] { commit }, options);
        return () => JsonSerializer.Deserialize<Commit[]>(json, options)!;
    }

    private Task StoreLastReleasedVersion() => OlderApp.StoreModelVersion(_oldApp.DataModel, LastReleasedVersion);

    /// <summary>A copy, because a process migrates and rebuilds each path only once.</summary>
    private async Task<string> CopyDatabase(LcmCrdtDbContext? source = null)
    {
        var path = Path.Combine(_folder, $"{Guid.NewGuid():N}.sqlite");
        source ??= _oldApp.DbContext;
        await source.Database.OpenConnectionAsync();
        await using var copy = new SqliteConnection($"Data Source={path}");
        await copy.OpenAsync();
        ((SqliteConnection)source.Database.GetDbConnection()).BackupDatabase(copy);
        return path;
    }

    /// <summary>What an app leaves behind that is killed while it migrates</summary>
    private static async Task TakeMigrationLock(string path)
    {
        await using var connection = new SqliteConnection($"Data Source={path}");
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = """INSERT INTO "__EFMigrationsLock" ("Id", "Timestamp") VALUES (1, '2020-01-01 00:00:00+00:00')""";
        await command.ExecuteNonQueryAsync();
    }

    private ServiceProvider NewApp(Action<IServiceCollection>? configure = null)
    {
        var services = new ServiceCollection().AddTestLcmCrdtClient();
        services.Configure<LcmCrdtConfig>(config => config.ProjectPath = _folder);
        services.AddLogging(builder => builder.AddProvider(new ErrorCollector(_errors)));
        configure?.Invoke(services);
        return services.BuildServiceProvider();
    }

    private Task<ServiceProvider> OpenAndFailRebuild(string path) =>
        Open(path, services => services.AddScoped<IProjectedEntityInterceptor, FailingInterceptor>());

    private async Task<ServiceProvider> Open(string path, Action<IServiceCollection>? configure = null)
    {
        var app = NewApp(configure);
        // scoped services from the root, so that disposing it is enough
        await app.OpenCrdtProject(new CrdtProject("rebuild", path));
        return app;
    }

    private static async Task<DataModel> ModelOf(ServiceProvider app, string path)
    {
        app.GetRequiredService<CurrentProjectService>().SetupProjectContextForNewDb(new CrdtProject("rebuild", path));
        await app.GetRequiredService<CurrentProjectService>().RefreshProjectData();
        return app.GetRequiredService<DataModel>();
    }

    private static Task<LcmCrdtDbContext> NewDbContext(IServiceProvider app) =>
        app.GetRequiredService<IDbContextFactory<LcmCrdtDbContext>>().CreateDbContextAsync();

    private async Task<string> DefinitionIn(IServiceProvider app) =>
        (await app.GetRequiredService<IMiniLcmApi>().GetEntry(_entry.Id))!.Senses.Single().Definition["en"].GetPlainText();

    private static async Task<Guid[]> SnapshotIds(LcmCrdtDbContext dbContext) =>
        await ((ICrdtDbContext)dbContext).Snapshots.Select(s => s.Id).OrderBy(id => id).ToArrayAsync();

    /// <summary>Fails when the rebuild has written everything and only has to commit.</summary>
    private class FailingInterceptor : IProjectedTablesRebuiltInterceptor
    {
        public const string Message = "the rebuild was cut off";
        public ValueTask OnProjectedTablesRebuilt(ICrdtDbContext dbContext) => throw new InvalidOperationException(Message);
        public ValueTask OnProjectedEntitiesChanged(ProjectedEntityBatch batch) => ValueTask.CompletedTask;
    }

    /// <summary>Copies the files when the rebuild has written everything and only has to commit, as a killed app would leave them.</summary>
    private class KilledApp(string path, string copyPath) : IProjectedTablesRebuiltInterceptor
    {
        public string CopyPath => copyPath;
        public bool Copied { get; private set; }

        public async ValueTask OnProjectedTablesRebuilt(ICrdtDbContext dbContext)
        {
            foreach (var suffix in new[] { "", "-wal", "-journal" })
            {
                if (!File.Exists(path + suffix)) continue;
                await using var source = new FileStream(path + suffix, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                await using var copy = File.Create(copyPath + suffix);
                await source.CopyToAsync(copy);
            }
            Copied = true;
        }

        public ValueTask OnProjectedEntitiesChanged(ProjectedEntityBatch batch) => ValueTask.CompletedTask;
    }

    private record LogEntry(Exception? Exception, Dictionary<string, object?> Arguments);

    private sealed class ErrorCollector(List<LogEntry> errors) : ILoggerProvider, ILogger
    {
        public ILogger CreateLogger(string categoryName) => this;
        public void Dispose() { }
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => logLevel >= LogLevel.Error;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (!IsEnabled(logLevel)) return;
            errors.Add(new LogEntry(exception, ((IReadOnlyList<KeyValuePair<string, object?>>)state!).ToDictionary()));
        }
    }
}
