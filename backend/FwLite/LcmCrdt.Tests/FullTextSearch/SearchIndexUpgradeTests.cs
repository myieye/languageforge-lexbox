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
}
