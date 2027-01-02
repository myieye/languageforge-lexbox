using MiniLcm.Exceptions;

namespace LcmCrdt.Tests.MiniLcmTests;

public class ExampleSentenceTests : ExampleSentenceTestsBase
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
    public async Task CreateExampleSentence_RejectsIdOfDeletedExampleSentence()
    {
        var entry = await Api.CreateEntry(new Entry
        {
            Senses = [new Sense { ExampleSentences = [new ExampleSentence { Sentence = { { "en", new RichString("deleted", "en") } } }] }]
        });
        var sense = entry.Senses[0];
        var exampleId = sense.ExampleSentences[0].Id;
        await Api.DeleteExampleSentence(entry.Id, sense.Id, exampleId);

        var act = () => Api.CreateExampleSentence(entry.Id, sense.Id, new ExampleSentence { Id = exampleId });

        await act.Should().ThrowAsync<DuplicateObjectException>();
        (await Api.GetExampleSentence(entry.Id, sense.Id, exampleId)).Should().BeNull();
    }
}
