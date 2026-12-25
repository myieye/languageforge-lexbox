namespace LcmCrdt.Tests.MiniLcmTests;

public class ListOrderTests : IAsyncLifetime
{
    private static readonly Guid LowId = new("00000000-0000-0000-0000-0000000000a1");
    private static readonly Guid HighId = new("00000000-0000-0000-0000-0000000000a2");

    // The same name twice, a name only in the second analysis writing system and a vernacular one, and one without a name
    private static readonly (Guid Id, MultiString Name)[] ExpectedOrder =
    [
        (Guid.NewGuid(), []),
        (Guid.NewGuid(), new() { { "en", "apple" }, { "fr", "zebre" } }),
        (Guid.NewGuid(), new() { { "en", "Banana" } }),
        (LowId, new() { { "en", "cherry" } }),
        (HighId, new() { { "en", "cherry" } }),
        (Guid.NewGuid(), new() { { "en", "" }, { "fr", "datte" }, { "seh", "zebra" } }),
        (Guid.NewGuid(), new() { { "en", "elder" } }),
    ];

    private static readonly int[] CreationOrder = [4, 2, 6, 3, 5, 0, 1];

    private readonly MiniLcmApiFixture _fixture = new();
    private IMiniLcmApi Api => _fixture.Api;

    public async Task InitializeAsync()
    {
        await _fixture.InitializeAsync();
        await Api.CreateWritingSystem(new WritingSystem
        {
            Id = Guid.NewGuid(),
            WsId = "seh",
            Type = WritingSystemType.Vernacular,
            Name = "Sena",
            Abbreviation = "seh",
            Font = "Arial"
        });
        await Api.CreateWritingSystem(new WritingSystem
        {
            Id = Guid.NewGuid(),
            WsId = "fr",
            Type = WritingSystemType.Analysis,
            Name = "French",
            Abbreviation = "fr",
            Font = "Arial"
        });
    }

    public async Task DisposeAsync()
    {
        await _fixture.DisposeAsync();
    }

    [Fact]
    public async Task PartsOfSpeech_AreSortedByName()
    {
        await CreateAll((id, name) => Api.CreatePartOfSpeech(new PartOfSpeech { Id = id, Name = name }));
        await AssertSorted(Api.GetPartsOfSpeech());
    }

    [Fact]
    public async Task Publications_AreSortedByName()
    {
        await CreateAll((id, name) => Api.CreatePublication(new Publication { Id = id, Name = name }));
        await AssertSorted(Api.GetPublications());
    }

    [Fact]
    public async Task ComplexFormTypes_AreSortedByName()
    {
        await CreateAll((id, name) => Api.CreateComplexFormType(new ComplexFormType { Id = id, Name = name }));
        await AssertSorted(Api.GetComplexFormTypes());
    }

    [Fact]
    public async Task SemanticDomains_AreSortedByCode()
    {
        (Guid Id, string Code)[] expected = [(Guid.NewGuid(), "9.1"), (LowId, "9.1.1"), (HighId, "9.1.1"), (Guid.NewGuid(), "9.2")];
        foreach (var i in (int[])[3, 2, 0, 1])
        {
            await Api.CreateSemanticDomain(new SemanticDomain { Id = expected[i].Id, Code = expected[i].Code, Name = new() { { "en", "x" } } });
        }

        var domains = await Api.GetSemanticDomains().ToArrayAsync();
        domains.Select(d => d.Id).Where(id => expected.Any(e => e.Id == id)).Should().Equal(expected.Select(e => e.Id));
    }

    [Fact]
    public async Task ListsAreReadableWithoutWritingSystems()
    {
        var fixture = MiniLcmApiFixture.Create(seedWs: false);
        await fixture.InitializeAsync();
        try
        {
            await fixture.Api.CreatePartOfSpeech(new PartOfSpeech { Id = HighId, Name = { { "en", "a" } } });
            await fixture.Api.CreatePartOfSpeech(new PartOfSpeech { Id = LowId, Name = { { "en", "b" } } });

            (await fixture.Api.GetPartsOfSpeech().ToArrayAsync()).Select(p => p.Id).Should().Equal(LowId, HighId);
        }
        finally
        {
            await fixture.DisposeAsync();
        }
    }

    private static async Task CreateAll(Func<Guid, MultiString, Task> create)
    {
        foreach (var i in CreationOrder) await create(ExpectedOrder[i].Id, ExpectedOrder[i].Name.Copy());
    }

    private static async Task AssertSorted<T>(IAsyncEnumerable<T> list) where T : IObjectWithId
    {
        var ids = await list.Select(item => item.Id).ToArrayAsync();
        ids.Where(id => ExpectedOrder.Any(e => e.Id == id)).Should().Equal(ExpectedOrder.Select(e => e.Id));
    }
}
