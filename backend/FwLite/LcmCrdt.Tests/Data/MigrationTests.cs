using SIL.Harmony.Config;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.RegularExpressions;
using LcmCrdt.Changes;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using SIL.Harmony.Changes;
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

    private const string BeforeNoActionMigration = "20261216124754_NativeCommitIndexes";

    [Theory]
    [InlineData(RegressionTestHelper.RegressionVersion.v1)]
    [InlineData(RegressionTestHelper.RegressionVersion.v2)]
    public async Task ForeignKeysAfterMigrationFromScriptedDb(RegressionTestHelper.RegressionVersion regressionVersion)
    {
        await _helper.InitializeAsync(regressionVersion);
        await using var dbContext = await CreateDbContext();

        await AssertForeignKeysMigrated(dbContext);
        (await Query(dbContext, """SELECT "table" AS "Value" FROM pragma_foreign_key_check""")).Should().BeEmpty();
    }

    [Theory]
    [InlineData(RegressionTestHelper.RegressionVersion.v1)]
    [InlineData(RegressionTestHelper.RegressionVersion.v2)]
    public async Task SenseMovedOffADeletedEntry_KeepsItsExampleSentenceAfterMigrationFromScriptedDb(RegressionTestHelper.RegressionVersion regressionVersion)
    {
        await _helper.InitializeAsync(regressionVersion);

        await AssertMovedSenseKeepsItsExampleSentence();
    }

    /// <summary>Downgrades first: opening a scripted db also regenerates its snapshots, which would hide the bad rows.</summary>
    [Fact]
    public async Task ForeignKeyMigration_KeepsRowsThatAlreadyViolateTheKeys()
    {
        await _helper.InitializeAsync(RegressionTestHelper.RegressionVersion.v2);
        await using var dbContext = await CreateDbContext();
        await DowngradeToCascadingKeys(dbContext);
        var orphanId = Guid.NewGuid();
        await dbContext.Database.OpenConnectionAsync();
        await dbContext.Database.ExecuteSqlRawAsync("PRAGMA foreign_keys = OFF;");
        await dbContext.Database.ExecuteSqlAsync($"""
            INSERT INTO "ExampleSentence" ("Id", "SenseId", "Order", "Sentence", "Translations")
            VALUES ({orphanId}, {Guid.NewGuid()}, 1, {"{}"}, {"[]"})
            """);
        await dbContext.Database.ExecuteSqlRawAsync("PRAGMA foreign_keys = ON;");
        await dbContext.Database.CloseConnectionAsync();

        await dbContext.Database.MigrateAsync();

        await AssertForeignKeysMigrated(dbContext);
        (await Query(dbContext, """SELECT "table" AS "Value" FROM pragma_foreign_key_check""")).Should().Equal("ExampleSentence");
        await AssertMovedSenseKeepsItsExampleSentence();
        (await dbContext.ExampleSentences.AnyAsync(e => e.Id == orphanId)).Should().BeTrue();
        await _helper.Services.GetRequiredService<DataModel>().RegenerateSnapshots();
        (await Query(dbContext, """SELECT "table" AS "Value" FROM pragma_foreign_key_check""")).Should().BeEmpty();
    }

    /// <summary>The copy, taken before the commit, is what an app killed during the migration leaves on disk.</summary>
    [Fact]
    public async Task ForeignKeyMigration_LeavesTheOldSchemaWhenInterrupted()
    {
        await _helper.InitializeAsync(RegressionTestHelper.RegressionVersion.v2);
        await using var dbContext = await CreateDbContext();
        await DowngradeToCascadingKeys(dbContext);
        const string commit = "COMMIT;";
        var script = dbContext.GetService<IMigrator>().GenerateScript(BeforeNoActionMigration);
        script.Split(commit).Should().HaveCount(2, "the edit and its history row must be in one transaction");
        var dbPath = dbContext.Database.GetDbConnection().DataSource;
        var copyPath = Path.ChangeExtension(dbPath, ".interrupted.sqlite");
        string[] suffixes = ["", "-wal", "-journal"];
        try
        {
            await using (var connection = new SqliteConnection($"Data Source={dbPath};Pooling=False"))
            {
                await connection.OpenAsync();
                await using var command = connection.CreateCommand();
                //a tiny cache writes the changed pages to disk before the commit
                command.CommandText = "PRAGMA cache_size = 1;" + script[..script.IndexOf(commit, StringComparison.Ordinal)];
                await command.ExecuteNonQueryAsync();
                foreach (var suffix in suffixes.Where(s => File.Exists(dbPath + s))) File.Copy(dbPath + suffix, copyPath + suffix);
            }

            await using var copy = new SqliteConnection($"Data Source={copyPath};Pooling=False");
            await copy.OpenAsync();
            (await CountCascades(copy)).Should().Be(6);
            await using var rerun = copy.CreateCommand();
            rerun.CommandText = script;
            await rerun.ExecuteNonQueryAsync();
            (await CountCascades(copy)).Should().Be(0);
        }
        finally
        {
            foreach (var suffix in suffixes) File.Delete(copyPath + suffix);
        }

        static async Task<long> CountCascades(SqliteConnection connection)
        {
            await using var command = connection.CreateCommand();
            command.CommandText = """
                SELECT count(*) FROM sqlite_schema m JOIN pragma_foreign_key_list(m.name) f
                WHERE m.name IN ('ComplexFormComponents', 'ExampleSentence', 'Sense', 'UserComment') AND f.on_delete = 'CASCADE'
                """;
            return (long)(await command.ExecuteScalarAsync())!;
        }
    }

    /// <summary>
    /// A migration dated before this one but released after it runs last on existing projects. If it rebuilds a table,
    /// EF uses the keys of its own designer file, so the cascades come back there, and only there: a new project runs them in order.
    /// </summary>
    [Fact]
    public async Task NoMigrationIsAddedJustBeforeTheForeignKeyMigration()
    {
        await _helper.InitializeAsync(RegressionTestHelper.RegressionVersion.v2);
        await using var dbContext = await CreateDbContext();

        dbContext.Database.GetMigrations().TakeWhile(id => !id.EndsWith("_ProjectedForeignKeysNoAction"))
            .Last().Should().Be(BeforeNoActionMigration, "a new migration has to be generated on top of the foreign key migration");
    }

    private Task<LcmCrdtDbContext> CreateDbContext()
    {
        return _helper.Services.GetRequiredService<IDbContextFactory<LcmCrdtDbContext>>().CreateDbContextAsync();
    }

    private static async Task DowngradeToCascadingKeys(LcmCrdtDbContext dbContext)
    {
        await dbContext.GetService<IMigrator>().MigrateAsync(BeforeNoActionMigration);
        (await ProjectedForeignKeys(dbContext)).Where(key => key.EndsWith("CASCADE")).Should().HaveCount(6);
    }

    private static Task<List<string>> Query(LcmCrdtDbContext dbContext, string sql)
    {
        return dbContext.Database.SqlQueryRaw<string>(sql).ToListAsync();
    }

    private static Task<List<string>> ProjectedForeignKeys(LcmCrdtDbContext dbContext)
    {
        return Query(dbContext, """
            SELECT m.name || '.' || f."from" || ' ' || f.on_delete AS "Value"
            FROM sqlite_schema m JOIN pragma_foreign_key_list(m.name) f
            WHERE m.name IN ('ComplexFormComponents', 'ExampleSentence', 'Sense', 'UserComment')
            """);
    }

    private static async Task AssertForeignKeysMigrated(LcmCrdtDbContext dbContext)
    {
        (await ProjectedForeignKeys(dbContext)).Should().BeEquivalentTo(
            "ComplexFormComponents.ComplexFormEntryId NO ACTION",
            "ComplexFormComponents.ComponentEntryId NO ACTION",
            "ComplexFormComponents.ComponentSenseId NO ACTION",
            "ComplexFormComponents.SnapshotId SET NULL",
            "ExampleSentence.SenseId NO ACTION",
            "ExampleSentence.SnapshotId SET NULL",
            "Sense.EntryId NO ACTION",
            "Sense.PartOfSpeechId SET NULL",
            "Sense.SnapshotId SET NULL",
            "UserComment.CommentThreadId NO ACTION",
            "UserComment.SnapshotId SET NULL");
        (await Query(dbContext, """SELECT integrity_check AS "Value" FROM pragma_integrity_check""")).Should().Equal("ok");
    }

    private async Task AssertMovedSenseKeepsItsExampleSentence()
    {
        await using var dbContext = await CreateDbContext();
        (await dbContext.Database.SqlQueryRaw<long>("""SELECT foreign_keys AS "Value" FROM pragma_foreign_keys""").SingleAsync())
            .Should().Be(1, "keys that aren't enforced never cascade");
        var example = await dbContext.ExampleSentences.FirstAsync(e => dbContext.Senses.Any(s => s.Id == e.SenseId));
        var sense = await dbContext.Senses.SingleAsync(s => s.Id == example.SenseId);
        var newEntry = await _helper.Services.GetRequiredService<IMiniLcmApi>()
            .CreateEntry(new Entry { Id = Guid.NewGuid(), LexemeForm = { { "en", "new entry" } } });

        //one commit, so one batch of projected rows
        await _helper.Services.GetRequiredService<DataModel>().AddChanges(Guid.NewGuid(),
            [new MoveSenseToEntryChange(sense.Id, newEntry.Id, 1), new DeleteChange<Entry>(sense.EntryId)], new CommitMetadata());

        (await dbContext.Senses.SingleAsync(s => s.Id == sense.Id)).EntryId.Should().Be(newEntry.Id);
        (await dbContext.ExampleSentences.AnyAsync(e => e.Id == example.Id)).Should().BeTrue();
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
