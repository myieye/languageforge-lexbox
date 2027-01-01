using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using SIL.Harmony.Config;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using LcmCrdt.Changes;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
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

    /// <summary>Between any two migrations of an old project. The rebuild comes after them, so it has to happen after the recovery.</summary>
    [Theory]
    [InlineData("AddSemanticDomainExtendedFields")]
    [InlineData("HarmonyCheckpointsAndModelVersions")]
    [InlineData("RemoveCommitHashChain")]
    [InlineData("AddVariants")]
    public async Task AnAppKilledBetweenMigrations_MigratesAndRebuildsOnTheNextStart(string lastMigration)
    {
        await _helper.InitializeAsync(RegressionTestHelper.RegressionVersion.v2, async dbContext =>
        {
            var migration = dbContext.Database.GetMigrations().Single(m => m.EndsWith($"_{lastMigration}"));
            await dbContext.GetService<IMigrator>().MigrateAsync(migration);
            await dbContext.Database.ExecuteSqlRawAsync(
                """INSERT INTO "__EFMigrationsLock" ("Id", "Timestamp") VALUES (1, '2020-01-01 00:00:00+00:00')""");
        });

        await using var dbContext = await _helper.Services.GetRequiredService<IDbContextFactory<LcmCrdtDbContext>>().CreateDbContextAsync();
        (await dbContext.Database.GetPendingMigrationsAsync()).Should().BeEmpty();
        var stored = await _helper.Services.GetRequiredService<DataModel>().GetLocalState<JsonNode>("harmony:modelVersions");
        stored!["Version"]!.GetValue<int>().Should().Be(_helper.Services.GetRequiredService<IOptions<HarmonyConfig>>().Value.CurrentModelVersion);
        var entries = await _helper.Services.GetRequiredService<IMiniLcmApi>().GetEntries().ToArrayAsync();
        entries.Should().NotBeEmpty();
    }

    /// <summary>What release 1 has on top of develop. Some migrations of later releases are dated before its last one.</summary>
    private static readonly string[] Release1 = ["RemoveCommitHashChain", "NativeCommitIndexes", "ProjectedForeignKeysNoAction", "ComponentSenseWithoutForeignKey"];

    /// <summary>Entity Framework applies what is missing whatever its date, so a migration can come after one that is dated later.</summary>
    [Fact]
    public async Task AProjectOfRelease1_GetsTheSameSchemaAsOneOfDevelop()
    {
        await _helper.InitializeAsync(RegressionTestHelper.RegressionVersion.v2, dbContext => dbContext.Database.MigrateAsync());
        await using var ofRelease1 = new RegressionTestHelper("MigrationOrderTest");
        await ofRelease1.InitializeAsync(RegressionTestHelper.RegressionVersion.v2, async dbContext =>
        {
            var migrator = dbContext.GetService<IMigrator>();
            var all = dbContext.Database.GetMigrations().ToArray();
            await migrator.MigrateAsync(all.Single(m => m.EndsWith("_AddPlugins")));
            foreach (var migration in Release1.Select(name => all.Single(m => m.EndsWith($"_{name}"))))
            {
                // Only this one: the migrator would apply those between them too
                var sql = migrator.GenerateScript(all[Array.IndexOf(all, migration) - 1], migration, MigrationsSqlGenerationOptions.NoTransactions);
                await dbContext.Database.OpenConnectionAsync();
                await using var command = dbContext.Database.GetDbConnection().CreateCommand();
                command.CommandText = sql;
                await command.ExecuteNonQueryAsync();
            }
            var last = all.Single(m => m.EndsWith($"_{Release1[^1]}"));
            (await dbContext.Database.GetPendingMigrationsAsync()).Should().Contain(m => m.CompareTo(last) < 0);
        });

        (await Schema(ofRelease1)).Should().BeEquivalentTo(await Schema(_helper));
        (await ofRelease1.Services.GetRequiredService<IMiniLcmApi>().GetEntries().ToArrayAsync())
            .Should().BeEquivalentTo(await _helper.Services.GetRequiredService<IMiniLcmApi>().GetEntries().ToArrayAsync());

        static async Task<string[]> Schema(RegressionTestHelper helper)
        {
            await using var dbContext = await helper.Services.GetRequiredService<IDbContextFactory<LcmCrdtDbContext>>().CreateDbContextAsync();
            (await dbContext.Database.GetPendingMigrationsAsync()).Should().BeEmpty();
            return await dbContext.Database.SqlQueryRaw<string>("SELECT type || ' ' || name || ' ' || coalesce(sql, '') AS Value FROM sqlite_schema").ToArrayAsync();
        }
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
    private const string NoActionMigration = "20261223181313_ProjectedForeignKeysNoAction";
    private const string ComponentSenseMigration = "20261227142704_ComponentSenseWithoutForeignKey";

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
        await using var dbContext = await CreateDbContext();

        var foreignKeys = await Query(dbContext, ProjectedForeignKeysSql);
        foreignKeys.Should().Contain("ExampleSentence.SenseId NO ACTION");
        foreignKeys.Should().OnlyContain(fk => fk.EndsWith(" NO ACTION"));
        foreignKeys.Should().Contain("ComplexFormComponents.ComponentEntryId NO ACTION");
        foreignKeys.Should().NotContain(fk => fk.StartsWith("ComplexFormComponents.ComponentSenseId"), "its sense may be one that this version can't read");
        (await Query(dbContext, """SELECT integrity_check AS "Value" FROM pragma_integrity_check""")).Should().Equal("ok");
        (await Query(dbContext, """SELECT "table" AS "Value" FROM pragma_foreign_key_check""")).Should().BeEmpty();
    }

    /// <summary>
    /// A migration that is dated before one of these but released later runs after it on existing projects. If it rebuilds a table, EF takes the keys of its own
    /// designer file, so the delete actions or the key on ComponentSenseId come back there. The test above can't notice: a new project runs them by their dates.
    /// </summary>
    [Fact]
    public async Task NoMigrationThatRebuildsATable_IsDatedBeforeTheForeignKeyMigrations()
    {
        await _helper.InitializeAsync(RegressionTestHelper.RegressionVersion.v2);
        await using var dbContext = await CreateDbContext();
        var assembly = dbContext.GetService<IMigrationsAssembly>();
        var ids = assembly.Migrations.Keys.Order(StringComparer.Ordinal).ToArray();

        ids.TakeWhile(id => id != NoActionMigration).Should().HaveCount(30, "all of these were released with it or before. Date a new migration after the newest one");
        var between = ids.SkipWhile(id => id != NoActionMigration).Skip(1).TakeWhile(id => id != ComponentSenseMigration);
        foreach (var id in between)
        {
            assembly.CreateMigration(assembly.Migrations[id], dbContext.Database.ProviderName!).UpOperations.Should()
                .OnlyContain(o => o is CreateTableOperation || o is AddColumnOperation || o is CreateIndexOperation || o is SqlOperation, id);
        }
    }

    [Fact]
    public async Task ProjectedForeignKeysNoAction_ReachesConnectionsThatAreAlreadyOpen()
    {
        await _helper.InitializeAsync();
        await using var dbContext = await CreateDbContext();
        await DowngradeToCascadingKeys(dbContext);
        await using var otherDbContext = await CreateDbContext();
        await otherDbContext.Database.OpenConnectionAsync();
        (await Query(otherDbContext, ProjectedForeignKeysSql)).Should().Contain("ExampleSentence.SenseId CASCADE");

        await dbContext.Database.MigrateAsync();

        (await Query(otherDbContext, ProjectedForeignKeysSql)).Should().Contain("ExampleSentence.SenseId NO ACTION")
            .And.NotContain(fk => fk.StartsWith("ComplexFormComponents.ComponentSenseId"));
    }

    /// <summary>The connection has the insert prepared with the key, and no reason of its own to read the schema again.</summary>
    [Fact]
    public async Task ComponentSenseWithoutForeignKey_ReachesStatementsThatAreAlreadyPrepared()
    {
        await _helper.InitializeAsync(RegressionTestHelper.RegressionVersion.v2);
        await using var dbContext = await CreateDbContext();
        await dbContext.GetService<IMigrator>().MigrateAsync(NoActionMigration);
        await using var other = new SqliteConnection($"Data Source={dbContext.Database.GetDbConnection().DataSource};Pooling=False");
        await other.OpenAsync();
        await using var insert = other.CreateCommand();
        insert.CommandText = """
            PRAGMA foreign_keys = ON;
            INSERT INTO "ComplexFormComponents" ("Id", "ComplexFormEntryId", "ComponentEntryId", "ComponentSenseId", "Order")
            SELECT 'A', "Id", "Id", 'no such sense', 1 FROM "Entry" LIMIT 1
            """;
        await insert.PrepareAsync();
        await insert.Awaiting(i => i.ExecuteNonQueryAsync()).Should().ThrowAsync<SqliteException>().WithMessage("*FOREIGN KEY*");

        await dbContext.Database.MigrateAsync();

        (await insert.ExecuteNonQueryAsync()).Should().Be(1);
    }

    /// <summary>EF writes the statements of a migration with the line breaks of the system that runs it.</summary>
    [Fact]
    public async Task ComponentSenseWithoutForeignKey_FindsTheKeyInADatabaseMadeOnWindows()
    {
        await _helper.InitializeAsync(RegressionTestHelper.RegressionVersion.v2);
        await using var dbContext = await CreateDbContext();
        await dbContext.GetService<IMigrator>().MigrateAsync(NoActionMigration);
        await dbContext.Database.OpenConnectionAsync();
        await dbContext.Database.ExecuteSqlRawAsync("""
            PRAGMA writable_schema = ON;
            UPDATE sqlite_schema SET sql = replace(replace(sql, char(13), ''), char(10), char(13, 10)) WHERE type = 'table' AND name = 'ComplexFormComponents';
            PRAGMA writable_schema = RESET;
            """);
        await dbContext.Database.CloseConnectionAsync();
        (await Query(dbContext, ProjectedForeignKeysSql)).Should().Contain("ComplexFormComponents.ComponentSenseId NO ACTION");

        await dbContext.Database.MigrateAsync();

        (await Query(dbContext, ProjectedForeignKeysSql)).Should().NotContain(fk => fk.StartsWith("ComplexFormComponents.ComponentSenseId"));
        (await Query(dbContext, """SELECT integrity_check AS "Value" FROM pragma_integrity_check""")).Should().Equal("ok");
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
    public async Task ProjectedForeignKeysNoAction_KeepsRowsThatAlreadyViolateTheKeys()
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

        (await Query(dbContext, ProjectedForeignKeysSql)).Should().OnlyContain(fk => fk.EndsWith(" NO ACTION"));
        (await Query(dbContext, """SELECT "table" AS "Value" FROM pragma_foreign_key_check""")).Should().Equal("ExampleSentence");
        await AssertMovedSenseKeepsItsExampleSentence();
        (await dbContext.ExampleSentences.AnyAsync(e => e.Id == orphanId)).Should().BeTrue();
        await _helper.Services.GetRequiredService<DataModel>().RegenerateSnapshots();
        (await Query(dbContext, """SELECT "table" AS "Value" FROM pragma_foreign_key_check""")).Should().BeEmpty();
    }

    /// <summary>The copy, taken before the commit, is what an app killed during the migration leaves on disk.</summary>
    [Theory]
    [InlineData(BeforeNoActionMigration, NoActionMigration, "ExampleSentence.SenseId CASCADE")]
    [InlineData("20261225063426_AddReversalEntries", ComponentSenseMigration, "ComplexFormComponents.ComponentSenseId NO ACTION")]
    public async Task ForeignKeyMigrationsLeaveTheOldSchemaWhenInterrupted(string from, string to, string oldKey)
    {
        await _helper.InitializeAsync(RegressionTestHelper.RegressionVersion.v2);
        await using var dbContext = await CreateDbContext();
        await dbContext.GetService<IMigrator>().MigrateAsync(from);
        const string commit = "COMMIT;";
        var script = dbContext.GetService<IMigrator>().GenerateScript(from, to);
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
            (await Keys(copy)).Should().Contain(oldKey);
            await using var rerun = copy.CreateCommand();
            rerun.CommandText = script;
            await rerun.ExecuteNonQueryAsync();
            (await Keys(copy)).Should().NotContain(oldKey).And.Contain("ComplexFormComponents.ComponentEntryId NO ACTION");
        }
        finally
        {
            foreach (var suffix in suffixes) File.Delete(copyPath + suffix);
        }

        static async Task<List<string>> Keys(SqliteConnection connection)
        {
            await using var command = connection.CreateCommand();
            command.CommandText = ProjectedForeignKeysSql;
            await using var reader = await command.ExecuteReaderAsync();
            List<string> keys = [];
            while (await reader.ReadAsync()) keys.Add(reader.GetString(0));
            return keys;
        }
    }

    [Theory]
    [InlineData(null)]
    [InlineData("""DELETE FROM "ExampleSentence" WHERE "Id" = {0}""")]
    [InlineData("""UPDATE "ExampleSentence" SET "SnapshotId" = NULL, "Sentence" = '{{}}' WHERE "Id" = {0}""")]
    public async Task ProjectedForeignKeysNoAction_RebuildsSnapshotsOnlyWhenAProjectedRowIsWrong(string? damageExample)
    {
        await _helper.InitializeAsync();
        var api = _helper.Services.GetRequiredService<IMiniLcmApi>();
        await using var dbContext = await CreateDbContext();
        var before = await TakeProjectSnapshot(api);
        var example = before.Entries.SelectMany(e => e.Senses).SelectMany(s => s.ExampleSentences).First();

        await DowngradeToCascadingKeys(dbContext);
        if (damageExample is not null) (await dbContext.Database.ExecuteSqlRawAsync(damageExample, example.Id)).Should().Be(1);
        await dbContext.Database.MigrateAsync();
        var result = await _helper.Services.GetRequiredService<DataModel>().ReconcileModelVersions();

        result.FullRegeneration.Should().Be(damageExample is not null);
        (await TakeProjectSnapshot(api)).Should().BeEquivalentTo(before);
    }

    private Task<LcmCrdtDbContext> CreateDbContext()
    {
        return _helper.Services.GetRequiredService<IDbContextFactory<LcmCrdtDbContext>>().CreateDbContextAsync();
    }

    private static async Task DowngradeToCascadingKeys(LcmCrdtDbContext dbContext)
    {
        await dbContext.GetService<IMigrator>().MigrateAsync(BeforeNoActionMigration);
        (await Query(dbContext, ProjectedForeignKeysSql)).Should().Contain("ExampleSentence.SenseId CASCADE");
    }

    private static Task<List<string>> Query(LcmCrdtDbContext dbContext, string sql)
    {
        return dbContext.Database.SqlQueryRaw<string>(sql).ToListAsync();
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
    public async Task ObjectsFromBeforeCustomFields_HaveAnEmptyMapAndCanBeEdited(RegressionTestHelper.RegressionVersion regressionVersion)
    {
        await _helper.InitializeAsync(regressionVersion);
        await using var dbContext = await CreateDbContext();
        // Goes back and up again: opening a scripted db also regenerates its snapshots, which would hide rows with the column's default
        var migrator = dbContext.GetService<IMigrator>();
        await migrator.MigrateAsync("NativeCommitIndexes");
        await dbContext.Database.ExecuteSqlAsync($"UPDATE \"Snapshots\" SET \"Entity\" = json_remove(\"Entity\", '$.Obj.CustomFields')");
        await migrator.MigrateAsync();
        foreach (var table in new[] { "Entry", "Sense", "ExampleSentence" })
        {
            var values = await dbContext.Database.SqlQueryRaw<string>($"SELECT DISTINCT \"CustomFields\" AS \"Value\" FROM \"{table}\"").ToArrayAsync();
            values.Should().Equal(["{}"], table);
        }

        var api = _helper.Services.GetRequiredService<IMiniLcmApi>();
        var entry = (await api.GetAllEntries().ToArrayAsync()).First(e => e.Senses.Any(s => s.ExampleSentences.Count > 0));
        var sense = entry.Senses.First(s => s.ExampleSentences.Count > 0);
        entry.CustomFields!.Texts.Should().BeEmpty();
        var field = new CustomFieldDefinition
        {
            Id = CustomFieldDefinition.MakeId(CustomFieldClass.Sense, CustomFieldType.SingleText, "Test"),
            Class = CustomFieldClass.Sense, Type = CustomFieldType.SingleText, Name = "Test", Label = "Test"
        };
        await api.CreateCustomFieldDefinition(field);
        await api.SetCustomFieldTexts<Sense>(entry.Id, sense.Id, [new(field.Id, "en", new RichString("text"))]);
        await api.UpdateEntry(entry.Id, new UpdateObjectInput<Entry>().Set(e => e.CitationForm["en"], "edited"));
        await api.UpdateExampleSentence(entry.Id, sense.Id, sense.ExampleSentences[0].Id, new UpdateObjectInput<ExampleSentence>().Set(e => e.Reference, new RichString("edited", "en")));

        var updated = (await api.GetEntry(entry.Id))!;
        updated.CitationForm["en"].Should().Be("edited");
        updated.CustomFields!.Texts.Should().BeEmpty();
        updated.Senses.Single(s => s.Id == sense.Id).CustomFields!.Texts.Keys.Should().Equal(field.Id);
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
            await api.GetWritingSystems(),
            await api.GetVariantTypes()
                .OrderBy(t => t.Id)
                .ToArrayAsync(),
            await api.GetCustomFieldDefinitions()
                .OrderBy(f => f.Id)
                .ToArrayAsync());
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
