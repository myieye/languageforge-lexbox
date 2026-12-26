using LcmCrdt.Changes;

namespace LcmCrdt.Tests.Changes;

public class EmptyTranslationIdRepairTests : IAsyncLifetime
{
    private static readonly Guid ProjectId = Guid.NewGuid();
    private readonly MiniLcmApiFixture _online = MiniLcmApiFixture.Create(projectId: ProjectId);
    private readonly MiniLcmApiFixture _offline = MiniLcmApiFixture.Create(seedWs: false, projectId: ProjectId);

    public async Task InitializeAsync()
    {
        await _online.InitializeAsync();
        await _offline.InitializeAsync();
    }

    public async Task DisposeAsync()
    {
        await _online.DisposeAsync();
        await _offline.DisposeAsync();
    }

    [Fact]
    public async Task EditMadeBeforeTheRepair_IsKeptWhenItArrivesAfterIt()
    {
        var entry = await _online.Api.CreateEntry(new Entry { LexemeForm = { ["en"] = "apple" }, Senses = [new Sense()] });
        var senseId = entry.Senses[0].Id;
        var exampleId = Guid.NewGuid();
        await _online.DataModel.AddChange(Guid.NewGuid(), new CreateExampleSentenceChange(new ExampleSentence { Id = exampleId }, senseId)
        {
            Translations = [new Translation { Text = { ["en"] = new RichString("old", "en") } }]
        });
        await _offline.DataModel.SyncWith(_online.DataModel);

        await _offline.Api.UpdateTranslation(entry.Id, senseId, exampleId, Guid.Empty,
            new UpdateObjectInput<Translation>().Set(t => t.Text["en"], new RichString("edited", "en")));
        var translationId = Guid.NewGuid();
#pragma warning disable CS0618 // Type or member is obsolete
        await _online.Api.SetMissingTranslationIds(new Dictionary<Guid, Guid> { [exampleId] = translationId }, Array.Empty<Translation>().ToLookup(_ => exampleId));
#pragma warning restore CS0618 // Type or member is obsolete
        await _offline.DataModel.SyncWith(_online.DataModel);

        foreach (var api in new[] { _online.Api, _offline.Api })
        {
            var translation = (await api.GetExampleSentence(entry.Id, senseId, exampleId))!.Translations.Should().ContainSingle().Subject;
            translation.Id.Should().Be(translationId);
            translation.Text["en"].Should().BeEquivalentTo(new RichString("edited", "en"));
        }
    }
}
