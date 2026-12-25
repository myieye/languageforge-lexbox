namespace LcmCrdt.Tests.MiniLcmTests;

public class ReversalEntryTests : MiniLcmTestBase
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

    // An empty result would look like a project without reversal entries, and a sync would delete them in FieldWorks.
    [Fact]
    public async Task ReadingReversalEntriesIsNotSupported()
    {
        await ShouldNotBeSupported(async () => await Api.GetReversalEntries().ToArrayAsync());
        await ShouldNotBeSupported(async () => await Api.GetReversalEntry(Guid.NewGuid()));
        await ShouldNotBeSupported(async () => await Api.GetReversalEntriesForSense(Guid.NewGuid()).ToArrayAsync());

        static async Task ShouldNotBeSupported(Func<Task> read) =>
            await read.Should().ThrowAsync<NotSupportedException>().WithMessage("Reversal entries*");
    }
}
