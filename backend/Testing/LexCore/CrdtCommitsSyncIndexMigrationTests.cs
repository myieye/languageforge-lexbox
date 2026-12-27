using LexCore.Entities;
using LexData;
using LexData.Configuration;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Npgsql;
using SIL.Harmony.Core;
using Testing.Fixtures;

namespace Testing.LexCore;

[Trait("Category", "RequiresDb")]
public class CrdtCommitsSyncIndexMigrationTests : IAsyncLifetime
{
    private const string PreviousMigration = "20261202081050_UpdateQuartzSchema";
    private const string SyncIndex = "IX_CrdtCommits_Sync";
    private const string ProjectIdIndex = "IX_CrdtCommits_ProjectId";
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(30);

    private readonly TestingServicesFixture _testing = TestingServicesFixture.Create($"lexbox-tests-{Guid.NewGuid():N}");
    private readonly List<ServiceProvider> _pods = [];
    private readonly Guid _projectId = Guid.NewGuid();
    private readonly Guid _clientId = Guid.NewGuid();
    private readonly ServiceProvider _services;
    private readonly LexBoxDbContext _dbContext;

    public CrdtCommitsSyncIndexMigrationTests()
    {
        _services = CreatePod();
        _dbContext = _services.GetDbContext();
    }

    public async Task InitializeAsync()
    {
        await _dbContext.GetService<IMigrator>().MigrateAsync(PreviousMigration);
    }

    public async Task DisposeAsync()
    {
        NpgsqlConnection.ClearAllPools();
        await _dbContext.Database.EnsureDeletedAsync();
        foreach (var pod in _pods) await pod.DisposeAsync();
        await _testing.DisposeAsync();
    }

    [Fact]
    public async Task MigratesAnEmptyDatabase()
    {
        await StartPod(_services);

        await AssertMigrated();
    }

    [Fact]
    public async Task MigratesADatabaseWithCommits()
    {
        await SeedCommits(200);

        await StartPod(_services);

        await AssertMigrated();
        (await _dbContext.CrdtCommits(_projectId).CountAsync()).Should().Be(200);
    }

    [Fact]
    public async Task MigratingAgainKeepsTheIndex()
    {
        await SeedCommits(10);
        await StartPod(_services);
        var firstOid = await IndexOid();

        await StartPod(CreatePod());

        await AssertMigrated();
        (await IndexOid()).Should().Be(firstOid);
    }

    [Fact]
    public async Task CanBeRolledBackAndAppliedAgain()
    {
        await SeedCommits(10);
        await StartPod(_services);

        await _dbContext.GetService<IMigrator>().MigrateAsync(PreviousMigration);
        (await Indexes()).Should().Equal((ProjectIdIndex, true));

        await StartPod(CreatePod());
        await AssertMigrated();
    }

    [Fact]
    public async Task KeepsTheIndexWhenOnlyTheHistoryRecordIsMissing()
    {
        await SeedCommits(10);
        await StartPod(_services);
        var firstOid = await IndexOid();
        await Execute("""DELETE FROM "__EFMigrationsHistory" WHERE "MigrationId" LIKE '%AddCrdtCommitsSyncIndex'""");

        await StartPod(CreatePod());

        await AssertMigrated();
        (await IndexOid()).Should().Be(firstOid, "a sync has no other index at this point");
    }

    [Fact]
    public async Task CreatesAMissingDatabase()
    {
        NpgsqlConnection.ClearAllPools();
        await _dbContext.Database.EnsureDeletedAsync();

        await StartPod(CreatePod());

        await AssertMigrated();
    }

    [Fact]
    public async Task UploadsContinueDuringTheBuild()
    {
        await SeedCommits(10);
        await using var blocker = await OldTransaction();
        var pod = StartPod(CreatePod());
        await WaitForHalfBuiltIndex();

        await SeedCommits(5).WaitAsync(Timeout);
        pod.IsCompleted.Should().BeFalse("the build is still waiting for the old transaction");

        await blocker.DisposeAsync();
        await pod.WaitAsync(Timeout);
        await AssertMigrated();
    }

    [Fact]
    public async Task RebuildsAnIndexThatAnInterruptedBuildLeftInvalid()
    {
        await SeedCommits(10);
        using var shutdown = new CancellationTokenSource();
        await using (await OldTransaction())
        {
            var interrupted = StartPod(CreatePod(), shutdown.Token);
            await WaitForHalfBuiltIndex();
            await shutdown.CancelAsync();
            await FluentActions.Awaiting(() => interrupted.WaitAsync(Timeout)).Should().ThrowAsync<OperationCanceledException>();
        }
        (await Indexes()).Should().Equal((ProjectIdIndex, true), (SyncIndex, false));

        await StartPod(CreatePod()).WaitAsync(Timeout);

        await AssertMigrated();
    }

    [Fact]
    public async Task WaitsForABuildThatOutlivedItsPod()
    {
        await SeedCommits(10);
        await using var blocker = await OldTransaction();
        await using var orphan = await Connect();
        await using var build = new NpgsqlCommand($"""
            CREATE INDEX CONCURRENTLY "{SyncIndex}"
                ON "CrdtCommits" ("ProjectId", "ClientId", "HybridDateTime_DateTime", "HybridDateTime_Counter", "Id")
            """, orphan);
        var orphanedBuild = build.ExecuteNonQueryAsync();
        await WaitForHalfBuiltIndex();
        var pod = StartPod(CreatePod());
        var orphanedOid = await IndexOid();
        await WaitUntil("""SELECT EXISTS (SELECT FROM pg_locks WHERE relation = '"CrdtCommits"'::regclass AND NOT granted)""");

        await blocker.DisposeAsync();

        await orphanedBuild.WaitAsync(Timeout);
        await pod.WaitAsync(Timeout);
        await AssertMigrated();
        (await IndexOid()).Should().Be(orphanedOid, "it doesn't have to be built twice");
    }

    [Fact]
    public async Task SeveralPodsCanStartTogether()
    {
        await SeedCommits(10);
        await using var blocker = await OldTransaction();
        var first = StartPod(CreatePod());
        await WaitForHalfBuiltIndex();
        var others = Enumerable.Range(0, 3).Select(_ => StartPod(CreatePod())).ToArray();
        await Task.Delay(TimeSpan.FromSeconds(2)); //enough for the others to get to the migration if nothing holds them back
        others.Should().OnlyContain(pod => !pod.IsCompleted);

        await blocker.DisposeAsync();

        await Task.WhenAll([first, .. others]).WaitAsync(Timeout);
        await AssertMigrated();
    }

    [Fact]
    public async Task ABuildMayTakeLongerThanTheCommandTimeout()
    {
        await SeedCommits(10);
        await using var blocker = await OldTransaction();
        var pod = StartPod(CreatePod("Command Timeout=1"));
        await WaitForHalfBuiltIndex();

        await Task.Delay(TimeSpan.FromSeconds(3));
        pod.IsCompleted.Should().BeFalse();

        await blocker.DisposeAsync();
        await pod.WaitAsync(Timeout);
        await AssertMigrated();
    }

    [Fact]
    public async Task SyncStateIsReadFromTheIndexAlone()
    {
        await SeedCommits(200);
        await StartPod(_services);
        await Execute("""VACUUM ANALYZE "CrdtCommits";""");

        //the query of Harmony's GetSyncState
        var plan = await Explain(_dbContext.CrdtCommits(_projectId)
            .Select(c => new SimpleCommit(c.ClientId, c.Id, c.HybridDateTime.DateTime)));

        plan.Should().Contain($"""Index Only Scan using "{SyncIndex}" """);
    }

    [Fact]
    public async Task MissingCommitsOfAClientAreReadInOrder()
    {
        await SeedCommits(200);
        await StartPod(_services);
        await Execute("""VACUUM ANALYZE "CrdtCommits";""");

        var after = DateTimeOffset.UnixEpoch.AddMinutes(5);
        var plan = await Explain(_dbContext.CrdtCommits(_projectId)
            .Where(c => c.ClientId == _clientId)
            .DefaultOrder()
            .Where(c => c.HybridDateTime.DateTime > after));

        plan.Should().Contain($"""Index Scan using "{SyncIndex}" """).And.NotContain("Sort").And.NotContain("Filter");
    }

    private ServiceProvider CreatePod(string extraConnectionOptions = "")
    {
        var pod = _testing.ConfigureServices(services =>
            services.PostConfigure<DbConfig>(config => config.LexBoxConnectionString += ";" + extraConnectionOptions));
        _pods.Add(pod);
        return pod;
    }

    private static async Task StartPod(ServiceProvider pod, CancellationToken cancellationToken = default)
    {
        await pod.GetServices<IHostedService>().OfType<DbStartupService>().Single().StartAsync(cancellationToken);
    }

    private async Task SeedCommits(int count)
    {
        await using var dbContext = await _services.GetRequiredService<IDbContextFactory<LexBoxDbContext>>().CreateDbContextAsync();
        if (!await dbContext.Projects.AnyAsync(p => p.Id == _projectId))
        {
            dbContext.Add(new Project
            {
                Id = _projectId,
                Code = "sync-index-test",
                Name = "Sync index test",
                Type = ProjectType.FLEx,
                RetentionPolicy = RetentionPolicy.Dev,
                IsConfidential = null,
                Users = [],
                Organizations = [],
                LastCommit = null,
            });
        }
        dbContext.AddRange(Enumerable.Range(0, count).Select(i => new ServerCommit(Guid.NewGuid())
        {
            ProjectId = _projectId,
            ClientId = i % 2 == 0 ? _clientId : Guid.NewGuid(),
            HybridDateTime = new HybridDateTime(DateTimeOffset.UnixEpoch.AddMinutes(i / 4), i % 4),
            Metadata = new CommitMetadata(),
        }));
        await dbContext.SaveChangesAsync();
    }

    private async Task<NpgsqlConnection> Connect()
    {
        var connection = new NpgsqlConnection(_services.GetRequiredService<Microsoft.Extensions.Options.IOptions<DbConfig>>().Value.LexBoxConnectionString);
        await connection.OpenAsync();
        return connection;
    }

    /// <summary>A concurrent index build can't finish while an older transaction still has a snapshot</summary>
    private async Task<NpgsqlConnection> OldTransaction()
    {
        var connection = await Connect();
        await using var command = new NpgsqlCommand("BEGIN ISOLATION LEVEL REPEATABLE READ; SELECT 1;", connection);
        await command.ExecuteNonQueryAsync();
        return connection;
    }

    private Task WaitForHalfBuiltIndex() => WaitUntil(
        $"""SELECT EXISTS (SELECT FROM pg_index JOIN pg_class ON oid = indexrelid WHERE relname = '{SyncIndex}' AND NOT indisvalid)""");

    private async Task WaitUntil(string sql)
    {
        await using var connection = await Connect();
        using var timeout = new CancellationTokenSource(Timeout);
        while (true)
        {
            await using var command = new NpgsqlCommand(sql, connection);
            if (await command.ExecuteScalarAsync(timeout.Token) is true) return;
            await Task.Delay(50, timeout.Token);
        }
    }

    private async Task Execute(string sql)
    {
        await using var connection = await Connect();
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync();
    }

    private async Task<List<(string Name, bool Valid)>> Indexes()
    {
        await using var connection = await Connect();
        await using var command = new NpgsqlCommand("""
            SELECT relname::text, indisvalid FROM pg_index JOIN pg_class ON oid = indexrelid
            WHERE indrelid = '"CrdtCommits"'::regclass AND NOT indisprimary ORDER BY relname
            """, connection);
        await using var reader = await command.ExecuteReaderAsync();
        var indexes = new List<(string, bool)>();
        while (await reader.ReadAsync()) indexes.Add((reader.GetString(0), reader.GetBoolean(1)));
        return indexes;
    }

    private async Task<uint> IndexOid()
    {
        await using var connection = await Connect();
        await using var command = new NpgsqlCommand($"""SELECT '"{SyncIndex}"'::regclass::oid""", connection);
        return (uint)(await command.ExecuteScalarAsync())!;
    }

    private async Task AssertMigrated()
    {
        (await Indexes()).Should().Equal((SyncIndex, true));
        (await _dbContext.Database.GetPendingMigrationsAsync()).Should().BeEmpty();
    }

    private async Task<string> Explain(IQueryable<object> query) => await ExplainSql(query.ToQueryString());
    private async Task<string> Explain(IQueryable<SimpleCommit> query) => await ExplainSql(query.ToQueryString());

    private async Task<string> ExplainSql(string queryString)
    {
        //ToQueryString lists the parameters as comments, "-- @name='value'"
        var lines = queryString.Split('\n');
        var sql = string.Join('\n', lines.Where(l => !l.StartsWith("--")));
        foreach (var parameter in lines.Where(l => l.StartsWith("-- @")))
        {
            var (name, value) = (parameter[3..parameter.IndexOf('=')], parameter.Split('\'')[1]);
            sql = sql.Replace(name, $"'{value}'");
        }
        await using var connection = await Connect();
        //the test's table is so small that Postgres would rather read all of it
        await using var command = new NpgsqlCommand($"SET enable_seqscan = off; SET enable_bitmapscan = off; EXPLAIN {sql}", connection);
        await using var reader = await command.ExecuteReaderAsync();
        var plan = new List<string>();
        while (await reader.ReadAsync()) plan.Add(reader.GetString(0));
        return string.Join('\n', plan);
    }
}
