using LexData;
using LexData.Configuration;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Npgsql;
using Testing.Fixtures;

namespace Testing.LexCore;

[Trait("Category", "RequiresDb")]
public class MigrationLockTests : IAsyncLifetime
{
    private const string TwoMigrationsAgo = "20261202081050_UpdateQuartzSchema";
    private const string OneMigrationAgo = "20261227071739_AddCrdtCommitsSyncIndex";
    private const string Waiting = "SELECT count(*) FROM pg_stat_activity WHERE datname = current_database() AND wait_event_type = 'Lock' AND wait_event = 'advisory'";
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(60);

    private readonly TestingServicesFixture _testing = TestingServicesFixture.Create($"lexbox-tests-{Guid.NewGuid():N}");
    private readonly List<ServiceProvider> _pods = [];

    public Task InitializeAsync() => Task.CompletedTask;

    public async Task DisposeAsync()
    {
        NpgsqlConnection.ClearAllPools();
        await CreatePod().Database.EnsureDeletedAsync();
        foreach (var pod in _pods) await pod.DisposeAsync();
        await _testing.DisposeAsync();
    }

    [Fact]
    public async Task PodsCanStartTogetherWithoutADatabase()
    {
        //which of them are too late varies
        for (var i = 0; i < 5; i++)
        {
            await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => DbStartupService.MigrateOneAtATime(CreatePod()))).WaitAsync(Timeout);
            await AssertMigrated();
            NpgsqlConnection.ClearAllPools();
            await CreatePod().Database.EnsureDeletedAsync();
        }
    }

    [Fact]
    public async Task APodThatDiesLeavesItsLockToTheNext()
    {
        await MigrateTo(TwoMigrationsAgo);
        await SlowDown("CREATE INDEX", 60);
        var dying = DbStartupService.MigrateOneAtATime(CreatePod());
        await WaitUntil("SELECT EXISTS (SELECT FROM pg_stat_activity WHERE datname = current_database() AND wait_event = 'PgSleep')");
        var next = DbStartupService.MigrateOneAtATime(CreatePod());
        await WaitUntil($"SELECT ({Waiting}) = 1");

        await Execute("DROP EVENT TRIGGER slow_down");
        await Execute("SELECT pg_terminate_backend(pid) FROM pg_stat_activity WHERE datname = current_database() AND wait_event = 'PgSleep'");

        await FluentActions.Awaiting(() => dying.WaitAsync(Timeout)).Should().ThrowAsync<NpgsqlException>();
        await next.WaitAsync(Timeout);
        await AssertMigrated();
    }

    [Fact]
    public async Task AFailedMigrationGivesTheLockBackAndSaysWhatFailed()
    {
        await MigrateTo(OneMigrationAgo);
        await Execute("""CREATE TABLE "ProjectLinks" (); """);
        var pod = CreatePod();

        (await FluentActions.Awaiting(() => DbStartupService.MigrateOneAtATime(pod)).Should().ThrowAsync<PostgresException>())
            .Which.SqlState.Should().Be(PostgresErrorCodes.DuplicateTable);

        await Execute("""DROP TABLE "ProjectLinks"; """);
        await DbStartupService.MigrateOneAtATime(CreatePod()).WaitAsync(Timeout);
        await AssertMigrated();
    }

    private LexBoxDbContext CreatePod()
    {
        var pod = _testing.ConfigureServices();
        _pods.Add(pod);
        return pod.GetDbContext();
    }

    private Task MigrateTo(string migration) => CreatePod().GetService<IMigrator>().MigrateAsync(migration);

    private Task SlowDown(string tag, int seconds) => Execute($"""
        CREATE FUNCTION slow_down() RETURNS event_trigger LANGUAGE plpgsql AS $$ BEGIN PERFORM pg_sleep({seconds}); END $$;
        CREATE EVENT TRIGGER slow_down ON ddl_command_end WHEN TAG IN ('{tag}') EXECUTE FUNCTION slow_down();
        """);

    private async Task<NpgsqlConnection> Connect()
    {
        var connection = new NpgsqlConnection(_pods[0].GetRequiredService<IOptions<DbConfig>>().Value.LexBoxConnectionString);
        await connection.OpenAsync();
        return connection;
    }

    private async Task Execute(string sql)
    {
        await using var connection = await Connect();
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync();
    }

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

    private async Task AssertMigrated()
    {
        (await CreatePod().Database.GetPendingMigrationsAsync()).Should().BeEmpty();
    }
}
