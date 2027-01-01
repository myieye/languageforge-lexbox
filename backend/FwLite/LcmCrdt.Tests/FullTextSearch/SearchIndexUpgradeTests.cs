using Microsoft.EntityFrameworkCore;

namespace LcmCrdt.Tests.FullTextSearch;

public class SearchIndexUpgradeTests : IAsyncLifetime
{
    private readonly MiniLcmApiFixture _fixture = MiniLcmApiFixture.Create(fileBacked: true);
    public Task InitializeAsync() => _fixture.InitializeAsync();
    public Task DisposeAsync() => _fixture.DisposeAsync();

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
}
