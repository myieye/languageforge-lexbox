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
    private const string BuildIsRunning = "SELECT EXISTS (SELECT FROM pg_stat_activity WHERE datname = current_database() AND wait_event = 'PgSleep')";
    private const string BuildByHand = """
        CREATE INDEX CONCURRENTLY "IX_CrdtCommits_Sync"
            ON "CrdtCommits" ("ProjectId", "ClientId", "HybridDateTime_DateTime", "HybridDateTime_Counter", "Id");
        """;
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
    public async Task SeveralPodsCanMigrateTogether()
    {
        await SeedCommits(10);
        await SlowDownIndexBuild(seconds: 2);

        await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => Migrate(CreatePod().GetDbContext()))).WaitAsync(Timeout);

        await AssertMigrated();
    }

    [Fact]
    public async Task SeveralPodsCanDoSeveralMigrationsTogether()
    {
        await _dbContext.GetService<IMigrator>().MigrateAsync("20260916045229_AddOptedOutOfAnalyticsColumnToUser");

        await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => Migrate(CreatePod().GetDbContext()))).WaitAsync(Timeout);

        await AssertMigrated();
    }

    [Fact]
    public async Task SeveralPodsCanStartTogether()
    {
        //the first start adds what the pods seed, and the others write it again
        for (var start = 0; start < 5; start++)
        {
            await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => StartPod(CreatePod()))).WaitAsync(Timeout);
        }

        await AssertMigrated();
    }

    [Fact]
    public async Task SeveralPodsCanStartTogetherWithoutADatabase()
    {
        //which of them are too late, and how Postgres tells them, varies
        for (var start = 0; start < 5; start++)
        {
            NpgsqlConnection.ClearAllPools();
            await _dbContext.Database.EnsureDeletedAsync();

            await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => StartPod(CreatePod()))).WaitAsync(Timeout);

            await AssertMigrated();
        }
    }

    [Fact]
    public async Task AWaitingPodDoesNotBlockABuildThatIsConcurrent()
    {
        await DbStartupService.OneAtATime(_dbContext, async () =>
        {
            var waiting = DbStartupService.OneAtATime(CreatePod().GetDbContext(), () => Task.CompletedTask);
            await Task.Delay(TimeSpan.FromSeconds(1));
            waiting.IsCompleted.Should().BeFalse();

            await _dbContext.Database.ExecuteSqlRawAsync(BuildByHand);

            waiting.IsCompleted.Should().BeFalse();
        });
        (await Indexes()).Should().Contain((SyncIndex, true));
    }

    [Fact]
    public async Task AKilledMigrationLeavesNothingBehind()
    {
        await SeedCommits(10);
        await SlowDownIndexBuild(seconds: 60);
        var killed = StartPod(CreatePod());
        await WaitUntil(BuildIsRunning);

        await Execute("SELECT pg_terminate_backend(pid) FROM pg_stat_activity WHERE datname = current_database() AND wait_event = 'PgSleep'");

        await FluentActions.Awaiting(() => killed.WaitAsync(Timeout)).Should().ThrowAsync<NpgsqlException>();
        (await Indexes()).Should().Equal((ProjectIdIndex, true));

        await Execute("DROP EVENT TRIGGER slow_index_build");
        await StartPod(CreatePod());
        await AssertMigrated();
    }

    [Fact]
    public async Task ABuildMayTakeLongerThan30Seconds()
    {
        await SeedCommits(10);
        await SlowDownIndexBuild(seconds: 32);

        await StartPod(CreatePod());

        await AssertMigrated();
    }

    [Fact]
    public async Task KeepsAnIndexThatWasBuiltByHand()
    {
        await SeedCommits(10);
        await Execute(BuildByHand);
        var oid = await IndexOid();

        await StartPod(_services);

        await AssertMigrated();
        (await IndexOid()).Should().Be(oid);
    }

    [Fact]
    public async Task RefusesAnInvalidIndex()
    {
        await SeedCommits(10);
        await using (await OldTransaction())
        {
            await FluentActions.Awaiting(() => Execute("SET statement_timeout = '1s'", BuildByHand))
                .Should().ThrowAsync<PostgresException>();
        }
        (await Indexes()).Should().Equal((ProjectIdIndex, true), (SyncIndex, false));

        await FluentActions.Awaiting(() => StartPod(CreatePod()))
            .Should().ThrowAsync<PostgresException>().WithMessage($"*{SyncIndex} is invalid*");
        (await Indexes()).Should().Equal((ProjectIdIndex, true), (SyncIndex, false));

        await Execute($"""DROP INDEX "{SyncIndex}" """);
        await StartPod(CreatePod());
        await AssertMigrated();
    }

    [Fact]
    public async Task GivesUpWhenALongDownloadIsInTheWay()
    {
        await SeedCommits(10);
        await using (await OldTransaction("""SELECT count(*) FROM "CrdtCommits";"""))
        {
            (await FluentActions.Awaiting(() => StartPod(CreatePod()).WaitAsync(Timeout))
                .Should().ThrowAsync<PostgresException>()).Which.SqlState.Should().Be(PostgresErrorCodes.LockNotAvailable);
            (await Indexes()).Should().Equal((ProjectIdIndex, true));
        }

        await StartPod(CreatePod());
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

    private ServiceProvider CreatePod()
    {
        var pod = _testing.ConfigureServices();
        _pods.Add(pod);
        return pod;
    }

    private static Task Migrate(LexBoxDbContext dbContext) => DbStartupService.OneAtATime(dbContext, () => dbContext.Database.MigrateAsync());

    private static async Task StartPod(ServiceProvider pod)
    {
        await pod.GetServices<IHostedService>().OfType<DbStartupService>().Single().StartAsync(CancellationToken.None);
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

    /// <summary>Keeps its snapshot, which a concurrent build waits for, and its locks</summary>
    private async Task<NpgsqlConnection> OldTransaction(string query = "SELECT 1;")
    {
        var connection = await Connect();
        await using var command = new NpgsqlCommand($"BEGIN ISOLATION LEVEL REPEATABLE READ; {query}", connection);
        await command.ExecuteNonQueryAsync();
        return connection;
    }

    /// <summary>Sleeps at the end of the build, inside its transaction. Not for the indexes of later migrations</summary>
    private Task SlowDownIndexBuild(int seconds) => Execute($"""
        CREATE FUNCTION slow_index_build() RETURNS event_trigger LANGUAGE plpgsql AS $$ BEGIN
            IF EXISTS (SELECT FROM pg_event_trigger_ddl_commands() WHERE object_identity LIKE '%{SyncIndex}%') THEN PERFORM pg_sleep({seconds}); END IF;
        END $$;
        CREATE EVENT TRIGGER slow_index_build ON ddl_command_end WHEN TAG IN ('CREATE INDEX') EXECUTE FUNCTION slow_index_build();
        """);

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

    private async Task Execute(params string[] commands)
    {
        await using var connection = await Connect();
        foreach (var sql in commands)
        {
            await using var command = new NpgsqlCommand(sql, connection);
            await command.ExecuteNonQueryAsync();
        }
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
