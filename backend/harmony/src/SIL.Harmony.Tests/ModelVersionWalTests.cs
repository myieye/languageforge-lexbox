using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SIL.Harmony.Config;
using SIL.Harmony.Tests.DynamicChanges;

namespace SIL.Harmony.Tests;

/// <summary>An upgrade can rebuild every snapshot in one transaction, which leaves a log as big as all of them</summary>
public class ModelVersionWalTests : DataModelTestBase
{
    public ModelVersionWalTests() : base(saveToDisk: true, configure: OldApp)
    {
        DbContext.Database.ExecuteSqlRaw("PRAGMA journal_mode=WAL;");
    }

    private static void OldApp(IServiceCollection services) => services.Configure<HarmonyConfig>(config => config.SampleAtVersionZero());

    private static void NewApp(IServiceCollection services)
    {
        OldApp(services);
        services.Configure<HarmonyConfig>(config => config.ModelVersionBuilder.AddMajor(1, "Rewrite"));
    }

    private string WalPath => DbContext.Database.GetDbConnection().DataSource + "-wal";

    private async Task<DataModelTestBase> Upgrade()
    {
        await DataModel.ReconcileModelVersions();
        for (var i = 0; i < 20; i++) await WriteNextChange(SetWord(Guid.NewGuid(), $"word {i}"));
        return new DataModelTestBase(new SqliteConnection(DbContext.Database.GetDbConnection().ConnectionString), NewApp);
    }

    [Fact]
    public async Task AnUpgradeThatRebuilds_TruncatesTheWriteAheadLog()
    {
        await using var newApp = await Upgrade();
        new FileInfo(WalPath).Length.Should().BeGreaterThan(0);

        (await newApp.ModelVersionService.ReconcileModelVersions()).FullRegeneration.Should().BeTrue();

        new FileInfo(WalPath).Length.Should().Be(0);
    }

    [Fact]
    public async Task AnUpgradeThatFails_TruncatesTheWriteAheadLog()
    {
        await using var newApp = await Upgrade();
        await DbContext.Database.ExecuteSqlRawAsync(
            "CREATE TRIGGER Full BEFORE INSERT ON Snapshots BEGIN SELECT RAISE(ABORT, 'no space'); END;", TestContext.Current.CancellationToken);
        new FileInfo(WalPath).Length.Should().BeGreaterThan(0);

        var upgrade = () => newApp.ModelVersionService.ReconcileModelVersions();

        (await upgrade.Should().ThrowAsync<Exception>()).Which.ToString().Should().Contain("no space");
        new FileInfo(WalPath).Length.Should().Be(0);
        DbContext.Snapshots.Count().Should().Be(20, "the upgrade was taken back");
    }

    /// <summary>Another process can have the file open, and can be in the middle of a read</summary>
    [Fact]
    public async Task AnUpgradeWhileSomebodyReads_WorksAndDoesntWait()
    {
        await using var newApp = await Upgrade();
        await using var other = new SqliteConnection(DbContext.Database.GetDbConnection().ConnectionString + ";Pooling=False");
        await other.OpenAsync(TestContext.Current.CancellationToken);
        await using var read = other.BeginTransaction(deferred: true);
        await using var command = other.CreateCommand();
        command.CommandText = "SELECT count(*) FROM Snapshots";
        command.Transaction = read;
        (await command.ExecuteScalarAsync(TestContext.Current.CancellationToken)).Should().Be(20L);

        var upgrade = newApp.ModelVersionService.ReconcileModelVersions();

        (await upgrade.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken)).FullRegeneration.Should().BeTrue();
        new FileInfo(WalPath).Length.Should().BeGreaterThan(0, "the reader still needs it");
        (await command.ExecuteScalarAsync(TestContext.Current.CancellationToken)).Should().Be(20L);
        DbContext.Snapshots.Count().Should().Be(20);
    }

    [Fact]
    public async Task OpeningWithoutAnUpgrade_LeavesTheWriteAheadLogAlone()
    {
        await using var newApp = await Upgrade();
        await newApp.ModelVersionService.ReconcileModelVersions();
        await WriteNextChange(SetWord(Guid.NewGuid(), "another word"));
        var length = new FileInfo(WalPath).Length;

        await newApp.ModelVersionService.ReconcileModelVersions();

        length.Should().BeGreaterThan(0);
        new FileInfo(WalPath).Length.Should().Be(length);
    }
}
