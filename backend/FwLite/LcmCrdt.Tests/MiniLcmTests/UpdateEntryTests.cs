namespace LcmCrdt.Tests.MiniLcmTests;

public class UpdateEntryTests : UpdateEntryTestsBase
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

    /// <summary>
    /// The editor saves again when it doesn't know whether the first try arrived. FieldWorks projects refuse that, LCM itself does.
    /// </summary>
    [Fact]
    public async Task UpdateEntry_AddingASenseAndExampleAgain_ChangesNothing()
    {
        var before = await Api.CreateEntry(new() { LexemeForm = { { "en", "word" } }, Senses = [new Sense { Gloss = { { "en", "old sense" } } }] });
        var after = before.Copy();
        after.Senses[0].ExampleSentences.Add(new() { Id = Guid.NewGuid(), Sentence = { { "en", new RichString("example", "en") } } });
        after.Senses.Add(new() { Id = Guid.NewGuid(), Gloss = { { "en", "new sense" } } });
        var first = await Api.UpdateEntry(before.Copy(), after.Copy());

        var second = await Api.UpdateEntry(before.Copy(), after.Copy());

        second.Should().BeEquivalentTo(first);
        second.Senses.Should().HaveCount(2);
    }
}
