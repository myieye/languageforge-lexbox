namespace LcmCrdt.Tests.MiniLcmTests;

// HomographReactions numbers homographs as LibLCM does. An explicit number is taken as it is, FwData would correct it at once.
// More cases, also for several devices: LcmCrdt.Tests/Homographs
public class HomographNumberTests : HomographNumberTestsBase
{
    private readonly MiniLcmApiFixture _fixture = new();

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

    [Fact]
    public async Task CreateEntry_RespectsExplicitHomographNumber()
    {
        var entry = await Api.CreateEntry(new() { LexemeForm = { { "en", "explicit" } }, HomographNumber = 5 });
        entry.HomographNumber.Should().Be(5);
    }

    [Fact]
    public async Task BulkCreateEntries_KeepsTheNumbersOfFieldWorks_AlsoWrongOnes()
    {
        int[] numbers = [0, 0, 5, 5];
        Entry[] entries = [.. numbers.Select(n => new Entry { Id = Guid.NewGuid(), LexemeForm = { { "en", "imported" } }, HomographNumber = n })];

        await Api.BulkCreateEntries(entries.ToAsyncEnumerable());

        foreach (var entry in entries) (await Api.GetEntry(entry.Id))!.HomographNumber.Should().Be(entry.HomographNumber);
    }

    [Fact]
    public async Task BulkCreateEntries_AfterAnImportThatStoppedHalfWay_KeepsTheNumbersOfFieldWorks()
    {
        Entry[] entries = [.. Enumerable.Range(0, 2).Select(_ => new Entry { Id = Guid.NewGuid(), LexemeForm = { { "en", "resumed" } } })];
        await Api.BulkCreateEntries(entries[..1].ToAsyncEnumerable());

        await Api.BulkCreateEntries(entries[1..].ToAsyncEnumerable());

        foreach (var entry in entries) (await Api.GetEntry(entry.Id))!.HomographNumber.Should().Be(0);
    }

    [Fact]
    public async Task UpdateEntry_RespectsExplicitHomographNumber()
    {
        var before = await Api.CreateEntry(new() { LexemeForm = { { "en", "u" } }, HomographNumber = 1 });
        var updated = await Api.UpdateEntry(before, before with { HomographNumber = 7 });
        updated.HomographNumber.Should().Be(7);
    }
}
