using System.Net;
using System.Net.Http.Json;
using FwDataMiniLcmBridge;
using FwHeadless;
using FwHeadless.Routes;
using FwHeadless.Services;
using LcmCrdt;
using LcmCrdt.RemoteSync;
using LexCore.Entities;
using LexCore.Sync;
using LexData;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using MiniLcm.Models;
using Moq;
using SIL.Harmony.Config;

namespace Testing.FwHeadless;

/// <summary>
/// The first time a project is opened after an update, all of it may be rebuilt, which takes minutes for a large one.
/// Runs the real routes and their middleware, with a project that needs a rebuild that can't finish.
/// </summary>
public class MergeRoutesOpenProjectTests : IAsyncLifetime
{
    private const string ProjectCode = "test-project";
    private readonly Guid _projectId = Guid.NewGuid();
    private readonly DateTimeOffset _lastHgCommit = new(2026, 1, 2, 3, 4, 5, TimeSpan.Zero);
    private readonly string _folder = Path.Combine(Path.GetTempPath(), nameof(MergeRoutesOpenProjectTests), Guid.NewGuid().ToString());
    private WebApplication _app = null!;
    private HttpClient _client = null!;
    private string _crdtFile = null!;
    private int _commits;
    private DateTimeOffset _lastCommit;
    private SqliteConnection? _blocker;
    private Action _whileCountingHgCommits = () => { };

    public async Task InitializeAsync()
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        var services = builder.Services;
        services.AddFwHeadless();
        // only the routes: no merges and no background syncs
        services.RemoveAll<IHostedService>();
        services.Configure<FwHeadlessConfig>(c =>
        {
            c.LexboxUrl = "http://localhost/";
            c.LexboxUsername = c.LexboxPassword = "test";
            c.ProjectStorageRoot = _folder;
            c.MediaFileAuthority = "localhost";
        });
        services.AddDbContext<LexBoxDbContext>(o => o.UseSqlite(SqliteLexBoxDb.ConnectionString(Path.Join(_folder, "lexbox.sqlite"))));
        services.AddSingleton(SqliteLexBoxDb.Model);
        var lookup = new Mock<IProjectLookupService>();
        lookup.Setup(l => l.GetProjectCode(_projectId)).ReturnsAsync(ProjectCode);
        lookup.Setup(l => l.ProjectExists(_projectId)).ReturnsAsync(true);
        services.AddSingleton(lookup.Object);
        var sendReceive = new Mock<ISendReceiveService>();
        sendReceive.Setup(s => s.PendingCommitCountIncoming(It.IsAny<FwDataProject>(), ProjectCode)).Callback(() => _whileCountingHgCommits()).ReturnsAsync(3);
        services.AddSingleton(sendReceive.Object);
        services.AddSingleton(new Mock<IProjectMetadataService>().Object);
        var lexbox = new Mock<CrdtHttpSyncService>(NullLogger<CrdtHttpSyncService>.Instance, new Mock<IRefitHttpServiceFactory>().Object, new MemoryCache(new MemoryCacheOptions()));
        lexbox.Setup(l => l.TestAuth(It.IsAny<HttpClient>())).ReturnsAsync(true);
        services.AddSingleton(lexbox.Object);

        _app = builder.Build();
        _app.UseProjectContext();
        _app.MapMergeRoutes();

        var projectFolder = Path.Join(_folder, $"{ProjectCode}-{_projectId:D}");
        Directory.CreateDirectory(projectFolder);
        _crdtFile = Path.Join(projectFolder, "crdt.sqlite");
        await using (var scope = _app.Services.CreateAsyncScope())
        {
            var lexboxDb = scope.ServiceProvider.GetRequiredService<LexBoxDbContext>();
            await lexboxDb.Database.EnsureCreatedAsync();
            lexboxDb.Projects.Add(new Project
            {
                Id = _projectId, Code = ProjectCode, Name = "test", Description = null, Type = ProjectType.FLEx, RetentionPolicy = RetentionPolicy.Dev,
                IsConfidential = null, LastCommit = _lastHgCommit, Organizations = [], Users = []
            });
            await lexboxDb.SaveChangesAsync();
        }
        await CreateProjectThatNeedsARebuild();
        // so that all commits here are newer than the last merge, and are counted
        var snapshot = Path.Join(projectFolder, "fw_snapshot.json");
        await File.WriteAllTextAsync(snapshot, "{}");
        File.SetLastWriteTimeUtc(snapshot, new DateTime(2000, 1, 1, 0, 0, 0, DateTimeKind.Utc));
        await _app.StartAsync();
        var address = _app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.Single();
        _client = new HttpClient { BaseAddress = new Uri(address), Timeout = TimeSpan.FromSeconds(15) };
    }

    private async Task CreateProjectThatNeedsARebuild()
    {
        // under another name first: a project is only migrated once per path and process
        var newFile = _crdtFile + ".new";
        await using (var scope = _app.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<CrdtProjectsService>().CreateProject(new("crdt", "crdt", Id: _projectId, DbPath: newFile,
                AfterCreate: async (provider, _) =>
                {
                    // FwHeadless' appsettings refuse a commit without one. Lexbox's appsettings can also end up in the test folder, those don't.
                    using var author = provider.GetRequiredService<CommitMetadataInterceptor>().Intercept(m => m.AuthorName = "test");
                    var api = provider.GetRequiredService<MiniLcm.IMiniLcmApi>();
                    // no snapshot can be taken without one
                    await api.CreateWritingSystem(new WritingSystem
                    {
                        Id = Guid.NewGuid(), WsId = "en", Type = WritingSystemType.Vernacular, Name = "English", Abbreviation = "en", Font = "Arial"
                    });
                    await api.CreatePartOfSpeech(new PartOfSpeech { Id = Guid.NewGuid(), Name = { ["en"] = "one" } });
                    await api.CreatePartOfSpeech(new PartOfSpeech { Id = Guid.NewGuid(), Name = { ["en"] = "two" } });
                }));
        }
        SqliteConnection.ClearAllPools();
        await using (var connection = new SqliteConnection($"Data Source={newFile};Pooling=False"))
        {
            await connection.OpenAsync();
            await using var command = connection.CreateCommand();
            command.CommandText = "DELETE FROM LocalState WHERE Key = 'harmony:modelVersions'; PRAGMA wal_checkpoint(TRUNCATE);";
            await command.ExecuteNonQueryAsync();
            command.CommandText = "SELECT count(*), max(DateTime) FROM Commits";
            await using var reader = await command.ExecuteReaderAsync();
            await reader.ReadAsync();
            _commits = reader.GetInt32(0);
            _lastCommit = new DateTimeOffset(DateTime.SpecifyKind(reader.GetDateTime(1), DateTimeKind.Utc));
        }
        File.Move(newFile, _crdtFile);
    }

    /// <summary>What a rebuild does to everybody else who writes: it can't start until this ends</summary>
    private async Task BlockTheRebuild()
    {
        _blocker = new SqliteConnection($"Data Source={_crdtFile};Pooling=False");
        await _blocker.OpenAsync();
        await using var command = _blocker.CreateCommand();
        command.CommandText = "BEGIN IMMEDIATE";
        await command.ExecuteNonQueryAsync();
    }

    public async Task DisposeAsync()
    {
        if (_blocker is not null) await _blocker.DisposeAsync();
        _client?.Dispose();
        await _app.DisposeAsync();
        SqliteConnection.ClearAllPools();
        Directory.Delete(_folder, true);
    }

    private string StatusUrl => $"/api/merge/status?projectId={_projectId}";

    private void DeleteDatabase()
    {
        foreach (var file in new[] { "", "-wal", "-shm" }) File.Delete(_crdtFile + file);
    }

    private static async Task Execute(string file, string sql)
    {
        await using var connection = new SqliteConnection($"Data Source={file};Pooling=False");
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        await command.ExecuteNonQueryAsync();
    }

    private async Task<bool> WasRebuilt()
    {
        await using var connection = new SqliteConnection($"Data Source={_crdtFile};Mode=ReadOnly;Pooling=False");
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT count(*) FROM LocalState WHERE Key = 'harmony:modelVersions'";
        return await command.ExecuteScalarAsync() is 1L;
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task TheStatusNeitherWaitsForARebuildNorStartsOne(bool rebuilding)
    {
        if (rebuilding) await BlockTheRebuild();

        var status = await _client.GetFromJsonAsync<ProjectSyncStatus>(StatusUrl);

        _commits.Should().BePositive();
        status.Should().Be(ProjectSyncStatus.ReadyToSync(_commits, 3, _lastCommit, _lastHgCommit));
        (await WasRebuilt()).Should().BeFalse();
    }

    /// <summary>Otherwise the next sync takes the empty file for the project, and fails every time</summary>
    [Fact]
    public async Task TheStatusDoesNotBringBackADatabaseThatIsDeletedMeanwhile()
    {
        _whileCountingHgCommits = DeleteDatabase;

        await _client.GetAsync(StatusUrl);

        File.Exists(_crdtFile).Should().BeFalse();
    }

    [Fact]
    public async Task ReadingTheCommitsOfADeletedDatabaseDoesNotCreateIt()
    {
        DeleteDatabase();

        (await LocalCommits.Read(new CrdtProject("crdt", _crdtFile), _app.Services.GetRequiredService<IOptions<HarmonyConfig>>())).Should().BeNull();

        File.Exists(_crdtFile).Should().BeFalse();
    }

    /// <summary>A connection to a deleted SQLite file goes on working</summary>
    [Fact]
    public async Task TheStatusCountsTheCommitsOfANewDatabaseAfterTheProjectWasDeleted()
    {
        await _client.GetFromJsonAsync<ProjectSyncStatus>(StatusUrl);
        var copy = _crdtFile + ".copy";
        File.Copy(_crdtFile, copy);
        await Execute(copy, "DELETE FROM Commits WHERE Id = (SELECT Id FROM Commits ORDER BY DateTime LIMIT 1); PRAGMA wal_checkpoint(TRUNCATE);");
        DeleteDatabase();
        File.Move(copy, _crdtFile);

        var status = await _client.GetFromJsonAsync<ProjectSyncStatus>(StatusUrl);

        status!.PendingCrdtChanges.Should().Be(_commits - 1);
    }

    /// <summary>So that a first sync that was stopped very early can be started again</summary>
    [Fact]
    public async Task TheStatusOfAProjectWithoutCommitsIsReadyToSync()
    {
        await Execute(_crdtFile, "DELETE FROM Commits");

        var status = await _client.GetFromJsonAsync<ProjectSyncStatus>(StatusUrl);

        status.Should().Be(ProjectSyncStatus.ReadyToSync(0, 3, null, _lastHgCommit));
    }

    [Fact]
    public async Task TheStatusCountsTheCommitsOfADatabaseBeforeAllLaterMigrations()
    {
        DeleteDatabase();
        // Opening a project never creates its file
        await File.Create(_crdtFile).DisposeAsync();
        await using (var scope = _app.Services.CreateAsyncScope())
        {
            scope.ServiceProvider.GetRequiredService<CurrentProjectService>().SetupProjectContextForNewDb(new CrdtProject("crdt", _crdtFile));
            await using var dbContext = await scope.ServiceProvider.GetRequiredService<IDbContextFactory<LcmCrdtDbContext>>().CreateDbContextAsync();
            await dbContext.GetService<IMigrator>().MigrateAsync(dbContext.Database.GetMigrations().First());
        }
        await Execute(_crdtFile, """
            INSERT INTO Commits (Id, Hash, ParentHash, Counter, DateTime, Metadata, ClientId)
            VALUES ('A0000000-0000-0000-0000-000000000000', '', '', 0, '2026-02-03 04:05:06', '{}', 'B0000000-0000-0000-0000-000000000000')
            """);

        var status = await _client.GetFromJsonAsync<ProjectSyncStatus>(StatusUrl);

        status.Should().Be(ProjectSyncStatus.ReadyToSync(1, 3, new DateTimeOffset(2026, 2, 3, 4, 5, 6, TimeSpan.Zero), _lastHgCommit));
    }

    [Fact]
    public async Task ASyncIsQueuedWithoutWaitingForARebuild()
    {
        await BlockTheRebuild();

        (await _client.PostAsync($"/api/merge/execute?projectId={_projectId}", null)).StatusCode.Should().Be(HttpStatusCode.OK);

        (await _client.GetFromJsonAsync<ProjectSyncStatus>(StatusUrl)).Should().Be(ProjectSyncStatus.QueuedToSync);
    }

    [Fact]
    public async Task RegeneratingTheSnapshotStillOpensTheProject()
    {
        var response = await _client.PostAsync($"/api/merge/regenerate-snapshot?projectId={_projectId}&commitId={Guid.NewGuid()}", null);

        // not "Project never synced"
        (await response.Content.ReadFromJsonAsync<string>()).Should().StartWith("Commit ").And.EndWith("not found");
        (await WasRebuilt()).Should().BeTrue();
    }

    [Fact]
    public async Task ANewSnapshotAtAnOldCommitMakesTheLaterCommitsPending()
    {
        await using var connection = new SqliteConnection($"Data Source={_crdtFile};Pooling=False");
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT Id FROM Commits ORDER BY DateTime DESC, Counter DESC, Id DESC LIMIT 1 OFFSET 1";
        var commitBeforeTheLast = Guid.Parse((string)(await command.ExecuteScalarAsync())!);

        var response = await _client.PostAsync($"/api/merge/regenerate-snapshot?projectId={_projectId}&commitId={commitBeforeTheLast}", null);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        (await _client.GetFromJsonAsync<ProjectSyncStatus>(StatusUrl))!.PendingCrdtChanges.Should().Be(1);
    }
}
