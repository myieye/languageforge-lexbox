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
}
