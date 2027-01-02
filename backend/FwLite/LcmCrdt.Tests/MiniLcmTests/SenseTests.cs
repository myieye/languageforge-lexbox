using MiniLcm.Exceptions;

namespace LcmCrdt.Tests.MiniLcmTests;

public class SenseTests : SenseTestsBase
{
    private readonly MiniLcmApiFixture _fixture = new();

    protected override async Task<IMiniLcmApi> NewApi()
    {
        await _fixture.InitializeAsync();
        var api = _fixture.Api;
        return api;
    }

    public override async Task DisposeAsync()
    {
        await base.DisposeAsync();
        await _fixture.DisposeAsync();
    }

    [Fact]
    public async Task CreateSense_RejectsIdOfDeletedSense()
    {
        var entry = await Api.CreateEntry(new Entry { Senses = [new Sense { Gloss = { { "en", "deleted" } } }] });
        var senseId = entry.Senses[0].Id;
        await Api.DeleteSense(entry.Id, senseId);

        var act = () => Api.CreateSense(entry.Id, new Sense { Id = senseId, Gloss = { { "en", "new" } } });

        await act.Should().ThrowAsync<DuplicateObjectException>();
        (await Api.GetSense(entry.Id, senseId)).Should().BeNull();
    }
}
