using LcmCrdt.Data;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace LcmCrdt.Tests.Project;

public class CurrentProjectServiceTests : IAsyncLifetime
{
    private readonly Guid _testInstance = Guid.NewGuid();
    private readonly string _testRoot = Path.GetFullPath("current-project-service-tests");
    private string TestProjectPath => Path.Join(_testRoot, _testInstance.ToString("N"));
    private readonly CurrentProjectService _service;
    private readonly ServiceProvider _services;
    private readonly AsyncServiceScope _serviceScope;

    public CurrentProjectServiceTests()
    {
        (_services, _serviceScope, _service) = NewInstance();
    }

    private (ServiceProvider, AsyncServiceScope, CurrentProjectService) NewInstance()
    {
        var services = new ServiceCollection()
            .AddTestLcmCrdtClient()
            .Configure<LcmCrdtConfig>(config =>
            {
                config.ProjectPath = TestProjectPath;
                config.ProjectCacheFileName = "test.cache";
            }).PostConfigure<LcmCrdtConfig>(c => c.EnableProjectDataFileCache = true)
            .BuildServiceProvider();
        var serviceScope = services.CreateAsyncScope();
        return (services, serviceScope, serviceScope.ServiceProvider.GetRequiredService<CurrentProjectService>());
    }

    private async Task<CrdtProject> CreateProject(string? name = null)
    {
        name ??= $"test-{_testInstance:N}";
        return await _serviceScope.ServiceProvider.GetRequiredService<CrdtProjectsService>().CreateExampleProject(name);
    }

    public Task InitializeAsync()
    {
        Directory.CreateDirectory(TestProjectPath);
        return Task.CompletedTask;
    }

    public async Task DisposeAsync()
    {
        await _serviceScope.DisposeAsync();
        await _services.DisposeAsync();
    }

    [Fact]
    public void ProjectThrowsWhenNotSetup()
    {
        var act = () => _service.Project;
        act.Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public void ProjectWorksWhenSetup()
    {
        _service.SetupProjectContextForNewDb(new CrdtProject("sena-3", "test.sqlite"));
        _service.Project.Should().NotBeNull();
    }

    [Fact]
    public async Task SetupProjectContext_RetriesAfterAFailedMigration()
    {
        var source = await CreateProject("migration-retry-source");
        var project = new CrdtProject("migration-retry", Path.Join(TestProjectPath, "migration-retry.sqlite"));
        await File.WriteAllTextAsync(project.DbPath, "this is not a sqlite database, so migrating it fails");

        var firstOpen = async () => await _service.SetupProjectContext(project);
        await firstOpen.Should().ThrowAsync<Exception>();

        // The problem goes away (e.g. another process released its lock): opening again must not reuse the failure
        SqliteConnection.ClearAllPools();
        File.Copy(source.DbPath, project.DbPath, overwrite: true);
        var (_, _, service) = NewInstance();
        var projectData = await service.SetupProjectContext(project);
        projectData.Name.Should().Be("migration-retry-source");
    }

    [Theory]
    [InlineData("2020-01-01 00:00:00+00:00")]
    // the clock was set back after the crash
    [InlineData("2999-01-01 00:00:00+00:00")]
    public async Task SetupProjectContext_OpensAProjectWhoseMigrationWasKilled(string lockTimestamp)
    {
        var project = CopyProject(await CreateProject("killed-migration-source"), "killed-migration");
        await using var connection = new SqliteConnection(LcmCrdtKernel.DbConnectionString(project.DbPath));
        await connection.OpenAsync();
        await TakeMigrationLock(connection, lockTimestamp);

        var (_, _, service) = NewInstance();
        var projectData = await service.SetupProjectContext(project).AsTask().WaitAsync(TimeSpan.FromSeconds(30));

        projectData.Name.Should().Be("killed-migration-source");
        (await HasMigrationLock(connection)).Should().BeFalse();
    }

    [Theory]
    [InlineData(7, 1)]
    // one transaction longer than the time after which an idle lock counts as left over
    [InlineData(1, 8)]
    public async Task SetupProjectContext_WaitsForAMigrationInAnotherProcess(int transactions, int secondsPerTransaction)
    {
        var project = CopyProject(await CreateProject("live-migration-source"), "live-migration");
        await using var connection = new SqliteConnection(LcmCrdtKernel.DbConnectionString(project.DbPath));
        await connection.OpenAsync();
        await TakeMigrationLock(connection);

        var (_, _, service) = NewInstance();
        var open = Task.Run(async () => await service.SetupProjectContext(project));
        for (var i = 0; i < transactions; i++)
        {
            await using var transaction = (SqliteTransaction)await connection.BeginTransactionAsync();
            await Execute(connection, $"CREATE TABLE step{i} (Id INTEGER)", transaction);
            await Task.Delay(TimeSpan.FromSeconds(secondsPerTransaction));
            await transaction.CommitAsync();
            (await HasMigrationLock(connection)).Should().BeTrue();
        }
        open.IsCompleted.Should().BeFalse();

        await Execute(connection, """DELETE FROM "__EFMigrationsLock" """);
        await open.WaitAsync(TimeSpan.FromSeconds(30));
    }

    [Fact]
    public async Task TwoProcessesCanRecoverTheSameKilledMigration()
    {
        // contexts used directly, because opening the project twice in one process shares one migration
        var project = new CrdtProject("two-processes", Path.Join(TestProjectPath, "two-processes.sqlite"));
        await LcmCrdtKernel.CreateDbFile(project.DbPath);
        await using var first = await NewDbContext(project);
        await using var second = await NewDbContext(project);
        await first.GetService<IMigrator>().MigrateAsync("20250115085006_InitialCreate");
        await using var connection = new SqliteConnection(LcmCrdtKernel.DbConnectionString(project.DbPath));
        await connection.OpenAsync();
        await TakeMigrationLock(connection);

        await Task.WhenAll(Task.Run(() => Migrate(first)), Task.Run(() => Migrate(second))).WaitAsync(TimeSpan.FromSeconds(60));

        (await first.Database.GetPendingMigrationsAsync()).Should().BeEmpty();
        (await HasMigrationLock(connection)).Should().BeFalse();

        static async Task Migrate(LcmCrdtDbContext dbContext)
        {
            await LeftoverMigrationLock.Remove(dbContext, NullLogger.Instance);
            await dbContext.Database.MigrateAsync();
        }
    }

    [Fact]
    public async Task RemovingALeftoverMigrationLockDoesNotCreateTheDb()
    {
        var project = new CrdtProject("missing", Path.Join(TestProjectPath, "missing.sqlite"));
        await using var dbContext = await NewDbContext(project);

        await LeftoverMigrationLock.Remove(dbContext, NullLogger.Instance);

        File.Exists(project.DbPath).Should().BeFalse();
    }

    [Fact]
    public async Task ProjectDataWorksWhenSetup()
    {
        var project = await CreateProject("test-data-setup-works");
        await _service.SetupProjectContext(project);
        _service.ProjectData.Should().NotBeNull();
        _service.ProjectData.Name.Should().Be("test-data-setup-works");
    }

    [Fact]
    public async Task CanGetProjectDataWithoutSetupInNewInstance()
    {
        var project = await CreateProject("test-data-setup-works-in-new-instance");
        await _service.SetupProjectContext(project);
        var (_, _, service) = NewInstance();
        service.SetupProjectContextForNewDb(project);
        service.ProjectData.Should().NotBeNull();
        service.ProjectData.Name.Should().Be("test-data-setup-works-in-new-instance");
    }

    // A queued sync still has a project the user deleted in the meantime. An empty file left at its path would count
    // as a local project and stop the user from downloading it again.
    [Fact]
    public async Task OpeningADeletedProjectDoesNotCreateItsFile()
    {
        var project = await CreateProject("deleted-before-open");
        await _serviceScope.ServiceProvider.GetRequiredService<CrdtProjectsService>().DeleteProject(project.Name);

        var open = async () => await _service.SetupProjectContext(project);

        await open.Should().ThrowAsync<SqliteException>();
        File.Exists(project.DbPath).Should().BeFalse();
    }

    [Fact]
    public async Task UsingAProjectDeletedWhileItWasOpenDoesNotCreateItsFile()
    {
        var project = await CreateProject("deleted-while-open");
        await _service.SetupProjectContext(project);
        await _serviceScope.ServiceProvider.GetRequiredService<CrdtProjectsService>().DeleteProject(project.Name);

        var use = async () => await _service.RefreshProjectData();

        await use.Should().ThrowAsync<SqliteException>();
        File.Exists(project.DbPath).Should().BeFalse();
    }

    [Fact]
    public async Task ANewProjectUsesWriteAheadLogging()
    {
        // Without it, a sync and the UI block each other
        var project = await CreateProject("journal-mode");
        await using var connection = new SqliteConnection(LcmCrdtKernel.DbConnectionString(project.DbPath));
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = "PRAGMA journal_mode";
        (await command.ExecuteScalarAsync()).Should().Be("wal");
    }

    private async Task<LcmCrdtDbContext> NewDbContext(CrdtProject project)
    {
        var (_, scope, service) = NewInstance();
        service.SetupProjectContextForNewDb(project);
        return await scope.ServiceProvider.GetRequiredService<IDbContextFactory<LcmCrdtDbContext>>().CreateDbContextAsync();
    }

    private CrdtProject CopyProject(CrdtProject source, string name)
    {
        var project = new CrdtProject(name, Path.Join(TestProjectPath, $"{name}.sqlite"));
        SqliteConnection.ClearAllPools();
        File.Copy(source.DbPath, project.DbPath);
        return project;
    }

    private static Task TakeMigrationLock(SqliteConnection connection, string timestamp = "2020-01-01 00:00:00+00:00") =>
        Execute(connection, $"""INSERT INTO "__EFMigrationsLock" ("Id", "Timestamp") VALUES (1, '{timestamp}')""");

    private static async Task<bool> HasMigrationLock(SqliteConnection connection) =>
        await Execute(connection, """SELECT count(*) FROM "__EFMigrationsLock" """) is not 0L;

    private static async Task<object?> Execute(SqliteConnection connection, string sql, SqliteTransaction? transaction = null)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.Transaction = transaction;
        return await command.ExecuteScalarAsync();
    }
}
