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
}
