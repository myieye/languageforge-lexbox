namespace LcmCrdt.Tests.MiniLcmTests;

public class ReversalIndexTests : ReversalIndexTestsBase
{
    private readonly MiniLcmApiFixture _fixture = new();
    private double _order;

    protected override async Task<IMiniLcmApi> NewApi()
    {
        await _fixture.InitializeAsync();
        return _fixture.Api;
    }

    public override async Task DisposeAsync()
    {
        await base.DisposeAsync();
        await _fixture.DisposeAsync();
    }

    protected override async Task<Guid> CreateReversalEntry(string index, MultiString form, Guid? parentId = null, params Guid[] senseIds)
    {
        var id = Guid.NewGuid();
        await Api.CreateReversalEntries([new() { Id = id, WritingSystem = index, Form = form, ParentId = parentId, Order = parentId is null ? 0 : ++_order, SenseIds = [.. senseIds] }]);
        return id;
    }

    [Fact]
    public async Task AnEntryWhoseParentDoesNotCountIsShownAtTheTop()
    {
        var spanish = await CreateReversalEntry("es", new MultiString { { "es", "fruta" } });
        var deleted = await CreateReversalEntry("en", new MultiString { { "en", "plant" } });
        var apple = await CreateReversalEntry("en", new MultiString { { "en", "apple" } }, spanish);
        var tree = await CreateReversalEntry("en", new MultiString { { "en", "tree" } }, deleted);
        await Api.DeleteReversalEntries([deleted]);

        (await Api.FindReversalEntries("en")).Should().Equal(apple, tree);
        (await Api.GetReversalIndexRows("es", [spanish])).Single().Subentries.Should().BeEmpty();
    }

    [Fact]
    public async Task ARecordingIsNotShownAsText()
    {
        var id = await CreateReversalEntry("en", new MultiString { { "en-Zxxx-x-audio", "recording.wav" } });

        (await Api.GetReversalIndexRows("en", [id])).Single().Text.Should().BeNull();
        (await Api.FindReversalEntries("en", "recording")).Should().BeEmpty();
    }

    [Fact]
    public async Task AnIndexWhoseWritingSystemIsNotInTheProjectIsSorted()
    {
        var b = await CreateReversalEntry("pt", new MultiString { { "pt", "b" } });
        var a = await CreateReversalEntry("pt", new MultiString { { "pt", "a" } });

        (await Api.FindReversalEntries("pt")).Should().Equal(a, b);
    }

    [Fact]
    public async Task SortsByTheCollationOfTheIndex()
    {
        await Api.CreateWritingSystem(new() { Id = Guid.NewGuid(), Type = WritingSystemType.Analysis, WsId = "de", Name = "German", Abbreviation = "de", Font = "Arial", IcuCollationRules = "&z < a" });
        var a = await CreateReversalEntry("de", new MultiString { { "de", "a" } });
        var z = await CreateReversalEntry("de", new MultiString { { "de", "z" } });

        (await Api.FindReversalEntries("de")).Should().Equal(z, a);
    }

    [Fact]
    public async Task AMergedSenseLeadsToTheWordItIsInNow()
    {
        var words = new List<Entry>();
        foreach (var word in new[] { "one", "two", "three" })
            words.Add(await Api.CreateEntry(new() { LexemeForm = { { "en", word } }, Senses = [new() { Gloss = { { "en", word } } }] }));
        var ids = words.Select(w => w.Senses[0].Id).ToArray();
        var first = await CreateReversalEntry("en", new MultiString { { "en", "first" } }, null, ids[0]);
        var all = await CreateReversalEntry("en", new MultiString { { "en", "all" } }, null, ids);
        async Task<Guid[]> Senses(Guid row) => [.. (await Api.GetReversalIndexRows("en", [row])).Single().Words.Select(w => w.SenseId)];

        await Merge(0, 1);
        (await Senses(first)).Should().Equal(ids[1]);
        (await Senses(all)).Should().Equal(ids[1], ids[2]);
        await Merge(1, 2);
        (await Senses(first)).Should().Equal(ids[2]);
        (await Senses(all)).Should().Equal(ids[2]);
        (await Api.GetReversalIndexRows("en", [first])).Single().Words.Single().EntryId.Should().Be(words[2].Id);

        await Api.UndoMergeEntries(words[1].Id);
        (await Senses(first)).Should().Equal(ids[1]);
        await Api.UndoMergeEntries(words[0].Id);
        (await Senses(first)).Should().Equal(ids[0]);
        (await Senses(all)).Should().Equal(ids);

        await Merge(0, 1);
        await Api.DeleteSense(words[1].Id, ids[1]);
        (await Senses(first)).Should().BeEmpty();

        async Task Merge(int from, int into)
        {
            var (source, target) = ((await Api.GetEntry(words[from].Id))!, (await Api.GetEntry(words[into].Id))!);
            var result = target.Copy();
            result.Senses = [target.Senses.Single(s => s.Id == ids[into])];
            await Api.MergeEntries(source, target, result, new Dictionary<Guid, Guid> { [ids[from]] = ids[into] });
        }
    }

    [Fact]
    public async Task AMovedSenseLeadsToItsNewWord()
    {
        var from = await Api.CreateEntry(new() { LexemeForm = { { "en", "from" } }, Senses = [new() { Gloss = { { "en", "gloss" } } }] });
        var to = await Api.CreateEntry(new() { LexemeForm = { { "en", "to" } } });
        var id = await CreateReversalEntry("en", new MultiString { { "en", "word" } }, null, from.Senses[0].Id);
        await Api.MoveSense(to.Id, from.Senses[0].Id, new MiniLcm.SyncHelpers.BetweenPosition(null, null), MoveKind.Reparent);
        (await Api.GetReversalIndexRows("en", [id])).Single().Words.Single().EntryId.Should().Be(to.Id);
    }
}
