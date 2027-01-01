namespace LcmCrdt.Tests.Data;

public class MovedIntoDeletedTests : IAsyncLifetime
{
    private readonly MiniLcmApiFixture _fixture = MiniLcmApiFixture.Create();

    public Task InitializeAsync() => _fixture.InitializeAsync();
    public Task DisposeAsync() => _fixture.DisposeAsync();

    [Fact]
    public async Task AllowsMoreDeletedThingsThanSqliteAllowsParameters()
    {
        var ids = Enumerable.Range(0, 33_000).Select(_ => Guid.NewGuid()).ToArray();

        var found = await _fixture.Api.FindMovedIntoDeleted(ids, new Dictionary<Guid, Guid>());

        found.Parts.Should().BeEmpty();
        found.Deleted.Should().HaveCount(ids.Length);
    }
}
