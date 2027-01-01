using LcmCrdt.FullTextSearch;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace LcmCrdt.Tests.FullTextSearch;

public class SearchIndexUpgradeTests : IAsyncLifetime
{
    private readonly MiniLcmApiFixture _fixture = MiniLcmApiFixture.Create(fileBacked: true);
    public Task InitializeAsync() => _fixture.InitializeAsync();
    public Task DisposeAsync() => _fixture.DisposeAsync();

    [Fact]
    public async Task AProjectFromBeforeTheExampleColumns_IsSearchableAfterItsNextOpen()
    {
        var entry = await _fixture.Api.CreateEntry(new Entry
        {
            LexemeForm = { ["en"] = "word" },
            Senses =
            [
                new Sense
                {
                    Gloss = { ["en"] = "tamba" },
                    ExampleSentences = [new ExampleSentence { Sentence = { ["en"] = new RichString("a wanderer", "en") } }]
                }
            ]
        });
        var db = _fixture.DbContext;
        var migrator = db.GetService<IMigrator>();
        var migrations = db.Database.GetMigrations().ToArray();
        await migrator.MigrateAsync(migrations[Array.FindIndex(migrations, m => m.EndsWith("AddExamplesToEntrySearchTable")) - 1]);
        await db.Database.ExecuteSqlAsync($"INSERT INTO EntrySearchRecord(Id, Headword, LexemeForm, CitationForm, Definition, Gloss) VALUES ({entry.Id}, 'word', 'word', '', '', 'tamba')");

        // what opening a project does
        await migrator.MigrateAsync();
        await using (var service = _fixture.GetService<EntrySearchServiceFactory>().CreateSearchService())
            await service.RegenerateIfMissing();

        (await _fixture.Api.SearchEntries("tamba").Select(e => e.Id).ToArrayAsync()).Should().Equal(entry.Id);
        var extra = new QueryOptions { SearchFields = ExtraSearchFields.AllOnly };
        (await _fixture.Api.SearchEntries("wander", extra).Select(e => e.Id).ToArrayAsync()).Should().Equal(entry.Id);
    }

    private async Task<Entry> CreateEntryWithACustomText()
    {
        var field = new CustomFieldDefinition
        {
            Id = CustomFieldDefinition.MakeId(CustomFieldClass.Entry, CustomFieldType.PlainMultiText, "Region"),
            Class = CustomFieldClass.Entry, Type = CustomFieldType.PlainMultiText, Name = "Region", Label = "Region", ValuesAreSynced = true
        };
        await _fixture.Api.CreateCustomFieldDefinition(field);
        return await _fixture.Api.CreateEntry(new Entry
        {
            LexemeForm = { ["en"] = "word" }, CustomFields = new() { Texts = { [field.Id] = new() { ["en"] = new RichString("a wanderer", "en") } } }
        });
    }

    private async Task<Guid[]> OpenAndSearch(string query)
    {
        await _fixture.DbContext.GetService<IMigrator>().MigrateAsync();
        await using (var service = _fixture.GetService<EntrySearchServiceFactory>().CreateSearchService())
            await service.RegenerateIfMissing();
        return await _fixture.Api.SearchEntries(query, new QueryOptions { SearchFields = ExtraSearchFields.AllOnly }).Select(e => e.Id).ToArrayAsync();
    }

    [Fact]
    public async Task AProjectFromBeforeTheCustomFieldsColumn_IsSearchableAfterItsNextOpen()
    {
        var entry = await CreateEntryWithACustomText();
        var db = _fixture.DbContext;
        await db.GetService<IMigrator>().MigrateAsync("20261224174825_AddCustomFields");
        await db.Database.ExecuteSqlAsync($"INSERT INTO EntrySearchRecord(Id, Headword, LexemeForm, CitationForm, Definition, Gloss, Example, Translation) VALUES ({entry.Id}, 'word', 'word', '', '', '', '', '')");

        (await OpenAndSearch("wander")).Should().Equal(entry.Id);
    }

    [Fact]
    public async Task ARowWrittenByAnAppFromBeforeCustomFields_IsCompletedAtTheNextOpen()
    {
        var entry = await CreateEntryWithACustomText();
        await _fixture.DbContext.Database.ExecuteSqlAsync($"UPDATE EntrySearchRecord SET CustomFields = NULL, Note = NULL");

        (await OpenAndSearch("wander")).Should().Equal(entry.Id);
    }

    private Task<Entry> CreateEntryWithANote() => _fixture.Api.CreateEntry(new Entry { LexemeForm = { ["en"] = "word" }, Note = { ["en"] = new RichString("a wanderer", "en") } });

    [Fact]
    public async Task AProjectFromBeforeTheNoteColumn_IsSearchableAfterItsNextOpen()
    {
        var entry = await CreateEntryWithANote();
        var db = _fixture.DbContext;
        await db.GetService<IMigrator>().MigrateAsync(db.Database.GetMigrations().Single(m => m.EndsWith("_AddCustomFieldsToEntrySearchTable")));
        await db.Database.ExecuteSqlAsync($"INSERT INTO EntrySearchRecord(Id, Headword, LexemeForm, CitationForm, Definition, Gloss, Example, Translation, CustomFields, FoldedCore, FoldedExtra) VALUES ({entry.Id}, 'word', 'word', '', '', '', '', '', '', '', '')");

        (await OpenAndSearch("wander")).Should().Equal(entry.Id);
    }

    [Fact]
    public async Task ARowWrittenByAnAppFromBeforeNotes_IsCompletedAtTheNextOpen()
    {
        var entry = await CreateEntryWithANote();
        await _fixture.DbContext.Database.ExecuteSqlAsync($"UPDATE EntrySearchRecord SET Note = NULL");

        (await OpenAndSearch("wander")).Should().Equal(entry.Id);
    }

    [Fact]
    public async Task ATableWithAColumnOfANewerApp_LosesItsValueWhenATextChangesThatThisAppDoesNotIndex()
    {
        var entry = await _fixture.Api.CreateEntry(new Entry { LexemeForm = { ["en"] = "word" }, LiteralMeaning = { ["en"] = new RichString("old", "en") } });
        var db = _fixture.DbContext;
        var columns = await db.Database.SqlQueryRaw<string>("SELECT name AS Value FROM pragma_table_info('EntrySearchRecord')").ToArrayAsync();
        var known = string.Join(", ", columns);
        // as if a newer app indexed the literal meaning
        await db.Database.ExecuteSqlRawAsync($"""
            CREATE TEMP TABLE Known AS SELECT {known} FROM EntrySearchRecord;
            DROP TABLE EntrySearchRecord;
            CREATE VIRTUAL TABLE EntrySearchRecord USING fts5({string.Join(", ", columns.Select(c => c == "Id" ? "Id UNINDEXED" : c))}, LiteralMeaning, tokenize="trigram remove_diacritics 1");
            INSERT INTO EntrySearchRecord({known}, LiteralMeaning) SELECT {known}, 'old' FROM Known;
            DROP TABLE Known;
            """);

        var after = entry.Copy();
        after.LiteralMeaning["en"] = new RichString("new", "en");
        await _fixture.Api.UpdateEntry(entry, after);

        // null is how the newer app sees at its next open that it has to fill the table again
        (await db.Database.SqlQueryRaw<string?>("SELECT LiteralMeaning AS Value FROM EntrySearchRecord").ToArrayAsync()).Should().Equal([null]);
    }

    [Fact]
    public async Task ATableWithAColumnOfANewerAppBeforeTheId_KeepsOneRecordForEachWord()
    {
        var entry = await _fixture.Api.CreateEntry(new Entry { LexemeForm = { ["en"] = "word" } });
        await _fixture.Api.CreateEntry(new Entry { LexemeForm = { ["en"] = "other" } });
        var db = _fixture.DbContext;
        var columns = await db.Database.SqlQueryRaw<string>("SELECT name AS Value FROM pragma_table_info('EntrySearchRecord')").ToArrayAsync();
        columns[^1].Should().Be("Id", "the index of the migration is on the last column");
        var known = string.Join(", ", columns);
        await db.Database.ExecuteSqlRawAsync($"""
            CREATE TEMP TABLE Known AS SELECT {known} FROM EntrySearchRecord;
            DROP TABLE EntrySearchRecord;
            CREATE VIRTUAL TABLE EntrySearchRecord USING fts5({string.Join(", ", columns.Select(c => c == "Id" ? "LiteralMeaning, Id UNINDEXED" : c))}, tokenize="trigram remove_diacritics 1");
            INSERT INTO EntrySearchRecord({known}) SELECT {known} FROM Known;
            DROP TABLE Known;
            """);

        var after = entry.Copy();
        after.LexemeForm["en"] = "changed";
        await _fixture.Api.UpdateEntry(entry, after);

        (await db.Database.SqlQueryRaw<string>("SELECT LexemeForm AS Value FROM EntrySearchRecord").ToArrayAsync()).Should().BeEquivalentTo("changed", "other");
    }

    [Fact]
    public async Task TheIndexOfTheIds_IsRightAfterEditsAndCompacting()
    {
        var entries = new List<Entry>();
        foreach (var headword in new[] { "nyumba", "nyota", "mti" }) entries.Add(await _fixture.Api.CreateEntry(new Entry { LexemeForm = { ["en"] = headword } }));
        var after = entries[0].Copy();
        after.LexemeForm["en"] = "mlima";
        await _fixture.Api.UpdateEntry(entries[0], after);
        await _fixture.Api.DeleteEntry(entries[1].Id);
        await _fixture.DataModel.CompactDatabase();
        await using (var service = _fixture.GetService<EntrySearchServiceFactory>().CreateSearchService()) await service.RegenerateEntrySearchTable();
        var db = _fixture.DbContext.Database;

        (await db.SqlQueryRaw<string>("SELECT integrity_check AS Value FROM pragma_integrity_check").ToArrayAsync()).Should().Equal("ok");
        await db.ExecuteSqlRawAsync("INSERT INTO EntrySearchRecord(EntrySearchRecord) VALUES ('integrity-check')");
        (await db.SqlQueryRaw<string>("SELECT c11 AS Value FROM EntrySearchRecord_content INDEXED BY IX_EntrySearchRecord_Id").ToArrayAsync())
            .Should().BeEquivalentTo(entries[0].Id.ToString().ToUpperInvariant(), entries[2].Id.ToString().ToUpperInvariant());
    }
}
