using SIL.Harmony.Config;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using SIL.Harmony.Core;
using SIL.Harmony.Db;

namespace LcmCrdt.Tests.Data;

[Collection("MigrationTests")]
public partial class MigrationTests : IAsyncLifetime
{
    private readonly RegressionTestHelper _helper = new("MigrationTest");
    private static readonly JsonSerializerOptions IndentedHarmonyJsonOptions = new(TestJsonOptions.Harmony())
    {
        WriteIndented = true
    };

    //only the snapshot's own id, nested entity ids are indented further
    [GeneratedRegex("""^    "Id": "[0-9a-f-]{36}",$""")]
    private static partial Regex SnapshotIdLine();

    [ModuleInitializer]
    internal static void Init()
    {
        VerifySystemJson.Initialize();
        VerifierSettings.OmitContentFromException();
    }

    public Task InitializeAsync()
    {
        return Task.CompletedTask;
    }

    public async Task DisposeAsync()
    {
        await _helper.DisposeAsync();
    }

    [Theory]
    [InlineData(RegressionTestHelper.RegressionVersion.v1)]
    [InlineData(RegressionTestHelper.RegressionVersion.v2)]
    public async Task GetEntries_WorksAfterMigrationFromScriptedDb(RegressionTestHelper.RegressionVersion regressionVersion)
    {
        await _helper.InitializeAsync(regressionVersion);
        var api = _helper.Services.GetRequiredService<IMiniLcmApi>();
        var hasEntries = false;
        await foreach (var entry in api.GetEntries(new(Count: 100)))
        {
            hasEntries = true;
            entry.Should().NotBeNull();
        }

        hasEntries.Should().BeTrue();
    }

    // every table that points at a snapshot is a projected table
    private const string ProjectedForeignKeysSql = """
        SELECT t.name || '.' || fk."from" || ' ' || fk.on_delete AS "Value"
        FROM sqlite_schema t JOIN pragma_foreign_key_list(t.name) fk
        WHERE t.type = 'table' AND fk."table" <> 'Snapshots'
          AND t.name IN (SELECT s.name FROM sqlite_schema s JOIN pragma_foreign_key_list(s.name) p WHERE p."table" = 'Snapshots')
        """;

    /// <summary>
    /// If this fails after adding a migration, EF probably rebuilt a table from a model that still had the delete action
    /// </summary>
    [Theory]
    [InlineData(RegressionTestHelper.RegressionVersion.v1)]
    [InlineData(RegressionTestHelper.RegressionVersion.v2)]
    public async Task ProjectedForeignKeysHaveNoDeleteActionAfterAllMigrations(RegressionTestHelper.RegressionVersion regressionVersion)
    {
        await _helper.InitializeAsync(regressionVersion);
        await using var dbContext = await _helper.Services.GetRequiredService<ICrdtDbContextFactory>().CreateDbContextAsync();
        Task<List<string>> Query(string sql) => dbContext.Database.SqlQueryRaw<string>(sql).ToListAsync();

        var foreignKeys = await Query(ProjectedForeignKeysSql);
        foreignKeys.Should().Contain("ExampleSentence.SenseId NO ACTION");
        foreignKeys.Should().OnlyContain(fk => fk.EndsWith(" NO ACTION"));
        (await Query("""SELECT integrity_check AS "Value" FROM pragma_integrity_check""")).Should().Equal("ok");
        (await Query("""SELECT "table" AS "Value" FROM pragma_foreign_key_check""")).Should().BeEmpty();
    }

    [Fact]
    public async Task ProjectedForeignKeysNoAction_ReachesConnectionsThatAreAlreadyOpen()
    {
        await _helper.InitializeAsync();
        await using var dbContext = await _helper.Services.GetRequiredService<IDbContextFactory<LcmCrdtDbContext>>().CreateDbContextAsync();
        await dbContext.GetService<IMigrator>().MigrateAsync("20261216124754_NativeCommitIndexes");
        await using var otherDbContext = await _helper.Services.GetRequiredService<IDbContextFactory<LcmCrdtDbContext>>().CreateDbContextAsync();
        await otherDbContext.Database.OpenConnectionAsync();
        Task<List<string>> QueryOther() => otherDbContext.Database.SqlQueryRaw<string>(ProjectedForeignKeysSql).ToListAsync();
        (await QueryOther()).Should().Contain("ExampleSentence.SenseId CASCADE");

        await dbContext.Database.MigrateAsync();

        (await QueryOther()).Should().Contain("ExampleSentence.SenseId NO ACTION");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ProjectedForeignKeysNoAction_RebuildsSnapshotsOnlyWhenAProjectedRowIsMissing(bool rowIsMissing)
    {
        await _helper.InitializeAsync();
        var api = _helper.Services.GetRequiredService<IMiniLcmApi>();
        var dataModel = _helper.Services.GetRequiredService<DataModel>();
        await using var dbContext = await _helper.Services.GetRequiredService<IDbContextFactory<LcmCrdtDbContext>>().CreateDbContextAsync();
        var before = await TakeProjectSnapshot(api);
        var example = before.Entries.SelectMany(e => e.Senses).SelectMany(s => s.ExampleSentences).First();

        await dbContext.Database.ExecuteSqlAsync($"DELETE FROM __EFMigrationsHistory WHERE MigrationId LIKE '%_ProjectedForeignKeysNoAction'");
        if (rowIsMissing) await dbContext.ExampleSentences.Where(e => e.Id == example.Id).ExecuteDeleteAsync();
        await dbContext.Database.MigrateAsync();
        var result = await dataModel.ReconcileModelVersions();

        result.FullRegeneration.Should().Be(rowIsMissing);
        (await TakeProjectSnapshot(api)).Should().BeEquivalentTo(before);
    }

    [Theory]
    [InlineData(RegressionTestHelper.RegressionVersion.v1)]
    [InlineData(RegressionTestHelper.RegressionVersion.v2)]
    [Trait("Category", "Verified")]
    public async Task VerifyAfterMigrationFromScriptedDb(RegressionTestHelper.RegressionVersion regressionVersion)
    {
        await _helper.InitializeAsync(regressionVersion);
        var api = _helper.Services.GetRequiredService<IMiniLcmApi>();
        var harmonyConfig = _helper.Services.GetRequiredService<IOptions<HarmonyConfig>>().Value;

        await using var dbContext = await _helper.Services.GetRequiredService<ICrdtDbContextFactory>().CreateDbContextAsync();
        var snapshots = await dbContext.Snapshots.AsNoTracking()
            .OrderBy(s => s.TypeName)
            .ThenBy(s => s.EntityId)
            .ThenBy(c => c.Commit.HybridDateTime.DateTime)
            .ThenBy(c => c.Commit.HybridDateTime.Counter)
            .ThenBy(c => c.Commit.Id)
            .ToArrayAsync();

        var entityIdToTypeName = snapshots
            .GroupBy(s => s.EntityId)
            .ToDictionary(g => g.Key, g => g.First().TypeName);
        var changes = (await dbContext.Commits.AsNoTracking().Include(c => c.ChangeEntities)
            .ToArrayAsync())
            .SelectMany(c => c.ChangeEntities.Select(changeEntity => new { ChangeEntity = changeEntity, c.HybridDateTime }))
            .OrderBy(s => entityIdToTypeName[s.ChangeEntity.EntityId])
            .ThenBy(c => c.ChangeEntity.EntityId)
            .ThenBy(c => c.HybridDateTime.DateTime)
            .ThenBy(c => c.HybridDateTime.Counter)
            .ThenBy(c => c.ChangeEntity.CommitId)
            .Select(c => c.ChangeEntity)
            .ToArray();
        var project = await TakeProjectSnapshot(api);

        var snapshotsJson = JsonSerializer.Serialize(snapshots, IndentedHarmonyJsonOptions);
        var changesJson = JsonSerializer.Serialize(changes, IndentedHarmonyJsonOptions);
        var projectJson = JsonSerializer.Serialize(project, IndentedHarmonyJsonOptions);

        await Task.WhenAll(
            Verify(snapshotsJson)
                .UseStrictJson()
                //a major model version regenerates the snapshots on open, giving them new ids
                .ScrubLinesWithReplace(line => SnapshotIdLine().Replace(line, "    \"Id\": \"Guid_Scrubbed\","))
                .UseFileName($"MigrationTests_FromScriptedDb.{regressionVersion}.Snapshots"),
            Verify(changesJson)
                .UseStrictJson()
                .UseFileName($"MigrationTests_FromScriptedDb.{regressionVersion}.ChangeEntities"),
            Verify(projectJson)
                .UseStrictJson()
                .UseFileName($"MigrationTests_FromScriptedDb.{regressionVersion}.ProjectSnapshot")
        );
    }


    [Theory]
    [InlineData(RegressionTestHelper.RegressionVersion.v1)]
    [InlineData(RegressionTestHelper.RegressionVersion.v2)]
    [Trait("Category", "Verified")]
    public async Task VerifyRegeneratedSnapshotsAfterMigrationFromScriptedDb(RegressionTestHelper.RegressionVersion regressionVersion)
    {
        await _helper.InitializeAsync(regressionVersion);
        var api = _helper.Services.GetRequiredService<IMiniLcmApi>();
        var harmonyConfig = _helper.Services.GetRequiredService<IOptions<HarmonyConfig>>().Value;

        await using var dbContext = await _helper.Services.GetRequiredService<ICrdtDbContextFactory>().CreateDbContextAsync();
        await using var dataModel = _helper.Services.GetRequiredService<DataModel>();
        var syncable = dataModel as ISyncable;

        var noOpCommit = FakeCommit.NoOp(new HybridDateTime(DateTimeOffset.MinValue, 0));
        await syncable.AddRangeFromSync([noOpCommit]);

        var commits = await dbContext.Commits.AsNoTracking().ToArrayAsync();
        var commitIdToHybridDateTime = commits.ToDictionary(c => c.Id, c => c.HybridDateTime);

        var latestSnapshots = (await dataModel.GetLatestSnapshots()
            .ToArrayAsync())
            .OrderBy(s => s.TypeName)
            .ThenBy(s => s.EntityId)
            .ThenBy(c => commitIdToHybridDateTime[c.CommitId].DateTime)
            .ThenBy(c => commitIdToHybridDateTime[c.CommitId].Counter)
            .ThenBy(c => c.CommitId);

        // this happens to result in null properties being omitted, which is probably fine
        // strangely VerifyJson(string).UseStrictJson() keeps null properties, but omits empty arrays and objects, which seems bizarre
        var snapshotsJson = JsonSerializer.SerializeToDocument(latestSnapshots, IndentedHarmonyJsonOptions);

        // it would be nice to only scrub the snapshot Guid, because those are the only ones that should be different,
        // but Verify doesn't have a way to do that, so we just let it scrub all of them
        await Verify(snapshotsJson)
            .UseStrictJson()
            .UseFileName($"VerifyRegeneratedSnapshotsAfterMigrationFromScriptedDb.{regressionVersion}");
    }

    private static async Task<ProjectSnapshot> TakeProjectSnapshot(IMiniLcmReadApi api)
    {
        return new ProjectSnapshot(
            await api.GetAllEntries()
                .OrderBy(e => e.Id)
                .ToArrayAsync(),
            await api.GetPartsOfSpeech()
                .OrderBy(p => p.Id)
                .ToArrayAsync(),
            await api.GetPublications()
                .OrderBy(p => p.Id)
                .ToArrayAsync(),
            await api.GetSemanticDomains()
                .OrderBy(d => d.Id)
                .ToArrayAsync(),
            await api.GetComplexFormTypes()
                .OrderBy(c => c.Id)
                .ToArrayAsync(),
            await api.GetMorphTypes()
                .OrderBy(m => m.Id)
                .ToArrayAsync(),
            await api.GetWritingSystems());
    }

    private class FakeCommit : Commit
    {
        public static Commit NoOp(HybridDateTime hybridDateTime)
        {
            return new FakeCommit(Guid.NewGuid(), hybridDateTime)
            {
                ClientId = Guid.NewGuid(),
                ChangeEntities = [],
            };
        }

        [SetsRequiredMembers]
        public FakeCommit(Guid id, HybridDateTime hybridDateTime) : base(id, hybridDateTime)
        {
            HybridDateTime = hybridDateTime;
        }
    }
}
