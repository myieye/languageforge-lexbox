namespace LcmCrdt.Tests.MiniLcmTests;

public class PartOfSpeechTests : PartOfSpeechTestsBase
{
    private readonly MiniLcmApiFixture _fixture = new();

    protected override async Task<IMiniLcmApi> NewApi()
    {
        await _fixture.InitializeAsync();
        var api = _fixture.Api;
        return api;
    }

    [Fact]
    public async Task CreatePartOfSpeech_TwiceWithTheSameId_KeepsTheFirst()
    {
        // two devices adding the same standard item offline both send a create
        var adverbId = new Guid("46e4fe08-ffa0-4c8b-bf98-2c56f38904d9");
        await Api.CreatePartOfSpeech(new() { Id = adverbId, Name = { { "en", "Adverb" } }, Predefined = true });
        await Api.CreatePartOfSpeech(new() { Id = adverbId, Name = { { "en", "Second" } }, Predefined = true });

        var adverb = await Api.GetPartsOfSpeech().Where(pos => pos.Id == adverbId).SingleAsync();
        adverb.Name["en"].Should().Be("Adverb");
    }

    [Fact]
    public async Task CreatePartOfSpeech_AfterItWasDeleted_BringsItBack()
    {
        var adverbId = new Guid("46e4fe08-ffa0-4c8b-bf98-2c56f38904d9");
        var adverb = new PartOfSpeech { Id = adverbId, Name = { { "en", "Adverb" } }, Predefined = true };
        await Api.CreatePartOfSpeech(adverb);
        await Api.DeletePartOfSpeech(adverbId);

        await Api.CreatePartOfSpeech(adverb);

        (await Api.GetPartOfSpeech(adverbId))!.Name["en"].Should().Be("Adverb");
    }

    public override async Task DisposeAsync()
    {
        await base.DisposeAsync();
        await _fixture.DisposeAsync();
    }
}
