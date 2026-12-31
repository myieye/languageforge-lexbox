using LcmCrdt.FullTextSearch;
using MiniLcm.Exceptions;
using MiniLcm.Filtering;

namespace LcmCrdt.Tests.FullTextSearch;

/// <summary>Searches in notes (#398) and filters by note (#397) while words are merged (#298), restored (#143) and saved only if nobody changed them (#399)</summary>
public class NotesInTheIndexAfterMergesTests : IAsyncLifetime
{
    private readonly MiniLcmApiFixture _fixture = new();
    private IMiniLcmApi Api => _fixture.Api;

    public Task InitializeAsync() => _fixture.InitializeAsync();
    public Task DisposeAsync() => _fixture.DisposeAsync();

    private static RichMultiString Note(string text) => new() { ["en"] = new RichString(text, "en") };

    private Task<Entry> Word(string headword, string note) => Api.CreateEntry(new Entry
    {
        LexemeForm = { ["en"] = headword }, Note = Note(note), Senses = [new Sense { Gloss = { ["en"] = "meaning of " + headword } }],
    });

    /// <summary>The words that a search in notes, a filter by note and the list by gloss find, which must be the same ones, also with a rebuilt index</summary>
    private async Task<string[]> Find(string query)
    {
        var found = await Search();
        await EntrySearchService.RegenerateEntrySearchTable(_fixture.DbContext);
        (await Search()).Should().Equal(found, "the index was current");
        return found;

        async Task<string[]> Search()
        {
            var words = await Api.SearchEntries(query, new QueryOptions(new SortOptions(SortField.SearchRelevance, "en")) { SearchFields = ExtraSearchFields.AllOnly })
                .Select(e => e.LexemeForm["en"]).ToArrayAsync();
            var filtered = await Api.GetEntries(new QueryOptions(Filter: new EntryFilter { GridifyFilter = $"Note[en]#di*{query}" })).Select(e => e.LexemeForm["en"]).ToArrayAsync();
            var byGloss = await Api.GetGlossRows(query, new GlossRowOptions { SearchFields = ExtraSearchFields.AllOnly }).Select(r => r.Entry.LexemeForm["en"]).Distinct().ToArrayAsync();
            filtered.Should().BeEquivalentTo(words);
            byGloss.Should().BeEquivalentTo(words);
            return words;
        }
    }

    [Fact]
    public async Task AMergedNote_IsFoundInTheWordThatStays_AndAfterAnUndoWhereItWas()
    {
        var (source, target) = (await Word("nyumba", "heard at the market"), await Word("khomo", "from an elder"));
        var result = target.Copy();
        result.Note = Note("from an elder; heard at the market");
        result.Senses.Add(source.Senses[0].Copy());

        await Api.MergeEntries(source, target, result);
        (await Find("market")).Should().Equal("khomo");
        (await Find("elder")).Should().Equal("khomo");

        await Api.UndoMergeEntries(source.Id);
        (await Find("market")).Should().Equal("nyumba");
        (await Find("elder")).Should().Equal("khomo");
    }

    [Fact]
    public async Task ANoteOfADeletedWord_IsFoundOnceTheWordIsBack()
    {
        var word = await Word("nyumba", "heard at the market");
        await Api.DeleteEntry(word.Id);
        (await Find("market")).Should().BeEmpty();

        await _fixture.GetService<EntryRestoreService>().RestoreEntry(word.Id);
        (await Find("market")).Should().Equal("nyumba");
    }

    [Fact]
    public async Task ARefusedNote_IsNotFound()
    {
        var open = await Word("nyumba", "heard at the market");
        await Save("heard from an elder");
        await FluentActions.Awaiting(() => Save("heard on the radio")).Should().ThrowAsync<ChangedMeanwhileException>();

        (await Find("elder")).Should().Equal("nyumba"); // first, because this rebuilds the index
        (await Find("market")).Should().BeEmpty();
        (await Find("radio")).Should().BeEmpty();

        Task Save(string note)
        {
            var after = open.Copy();
            after.Note = Note(note);
            return Api.UpdateEntry(open, after, api: null, onlyIfUnchanged: true);
        }
    }
}
