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

    private Task<(Guid Id, long Row)[]> Records() =>
        ReadRows("SELECT Id || ' ' || rowid AS Value FROM EntrySearchRecord");

    private Task<(Guid Id, long Row)[]> RememberedRows() =>
        ReadRows("SELECT EntryId || ' ' || RowId AS Value FROM EntrySearchRow");

    // not SqlQueryRaw with a type of our own, that would add it to the db model
    private async Task<(Guid Id, long Row)[]> ReadRows(string sql) =>
        [.. (await _fixture.DbContext.Database.SqlQueryRaw<string>(sql).ToArrayAsync()).Select(r => r.Split(' ')).Select(r => (Guid.Parse(r[0]), long.Parse(r[1])))];

    private async Task Rename(Entry entry, string headword)
    {
        var after = entry.Copy();
        after.LexemeForm["en"] = headword;
        await _fixture.Api.UpdateEntry(entry, after);
    }

    private Task<Entry> NewEntry(string headword) => _fixture.Api.CreateEntry(new Entry { LexemeForm = { ["en"] = headword } });

    private async Task<string[]> Headwords() =>
        await _fixture.DbContext.Database.SqlQueryRaw<string>("SELECT LexemeForm AS Value FROM EntrySearchRecord").ToArrayAsync();

    [Fact]
    public async Task TheRowOfEachRecord_IsKnownAfterEditsDeletesCompactingAndARebuild()
    {
        var (house, star) = (await NewEntry("nyumba"), await NewEntry("nyota"));
        await NewEntry("mti");
        await Rename(house, "mlima");
        await _fixture.Api.DeleteEntry(star.Id);
        (await Headwords()).Should().BeEquivalentTo("mlima", "mti");
        (await RememberedRows()).Should().BeEquivalentTo(await Records());

        await _fixture.DataModel.CompactDatabase();
        (await RememberedRows()).Should().BeEquivalentTo(await Records());

        await using (var service = _fixture.GetService<EntrySearchServiceFactory>().CreateSearchService()) await service.RegenerateEntrySearchTable();
        (await RememberedRows()).Should().BeEquivalentTo(await Records()).And.HaveCount(2);
        await _fixture.DbContext.Database.ExecuteSqlRawAsync("INSERT INTO EntrySearchRecord(EntrySearchRecord) VALUES ('integrity-check')");
    }

    [Fact]
    public async Task AnUpgrade_KnowsTheRowsOfTheRecordsThatAreThere()
    {
        await NewEntry("nyumba");
        await Rename(await NewEntry("nyota"), "mti");
        var db = _fixture.DbContext;
        await db.GetService<IMigrator>().MigrateAsync(db.Database.GetMigrations().Single(m => m.EndsWith("_AddNotesToEntrySearchTable")));

        await db.GetService<IMigrator>().MigrateAsync();

        (await RememberedRows()).Should().BeEquivalentTo(await Records()).And.HaveCount(2);
    }

    /// <summary>An older app writes the records, but doesn't know that their rows are remembered</summary>
    [Fact]
    public async Task ARecordThatAnOlderAppMovedToAnotherRow_IsReplaced_AndTheOneInItsOldRowStays()
    {
        var (house, star) = (await NewEntry("nyumba"), await NewEntry("nyota"));
        var tree = await NewEntry("mti");
        var db = _fixture.DbContext.Database;
        await db.ExecuteSqlAsync($"DELETE FROM EntrySearchRecord WHERE Id IN ({house.Id}, {star.Id}, {tree.Id})");
        foreach (var (id, text) in new[] { (tree.Id, "mti"), (house.Id, "nyumba"), (star.Id, "nyota") })
            await db.ExecuteSqlAsync($"INSERT INTO EntrySearchRecord(Id, Headword, LexemeForm) VALUES ({id}, {text}, {text})");

        await Rename(house, "mlima");
        (await Headwords()).Should().BeEquivalentTo("mti", "mlima", "nyota");
        await _fixture.Api.DeleteEntry(star.Id);
        (await Headwords()).Should().BeEquivalentTo("mti", "mlima");
        await Rename(tree, "mto");
        (await Headwords()).Should().BeEquivalentTo("mto", "mlima");
        (await RememberedRows()).Should().BeEquivalentTo(await Records());
    }
}
