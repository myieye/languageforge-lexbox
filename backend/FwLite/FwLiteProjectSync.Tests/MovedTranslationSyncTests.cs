using FwLiteProjectSync.Tests.Fixtures;
using LexCore.Sync;
using Microsoft.Extensions.DependencyInjection;
using MiniLcm;
using MiniLcm.Models;

namespace FwLiteProjectSync.Tests;

/// <summary>
/// When Chorus merges a moved sense with an edit in it, both entries keep the sense, and liblcm's FixFwData gives equal ids of examples and translations a new one.
/// So a translation can be in an example with another id than before.
/// </summary>
[Trait("Category", "Integration")]
public class MovedTranslationSyncTests(SyncFixture fixture) : IClassFixture<SyncFixture>, IAsyncLifetime
{
    private readonly Guid _entryId = Guid.NewGuid();
    private readonly Guid _senseId = Guid.NewGuid();
    private readonly Guid _oldExampleId = Guid.NewGuid();
    private readonly Guid _translationId = Guid.NewGuid();

    public async Task InitializeAsync()
    {
        fixture.DeleteSyncSnapshot();
        await fixture.FwDataApi.CreateEntry(new Entry
        {
            Id = _entryId, LexemeForm = { ["en"] = "word" },
            Senses = [new Sense { Id = _senseId, Gloss = { ["en"] = "gloss" }, ExampleSentences = [NewExample(_oldExampleId, "translation")] }]
        });
        await fixture.SyncService.Import(fixture.CrdtApi, fixture.FwDataApi);
        await fixture.RegenerateAndGetSnapshot();
    }

    public async Task DisposeAsync()
    {
        await fixture.FwDataApi.DeleteEntry(_entryId);
        await fixture.CrdtApi.DeleteEntry(_entryId);
        fixture.DeleteSyncSnapshot();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ExampleWithANewIdHasTheTranslation(bool oldExampleIsDeleted)
    {
        var newExampleId = await MoveInFieldWorks(oldExampleIsDeleted);

        await SyncTwice();

        (await Translations(newExampleId)).Should().Equal("translation");
        if (!oldExampleIsDeleted) (await Translations(_oldExampleId)).Should().BeEmpty();
    }

    /// <summary>FieldWorks can't have it twice, and took it from the example that has it to give it to the other</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task TranslationInTwoExamplesOfFwLite_StaysInBoth(bool isEditedInFieldWorks)
    {
        var newExampleId = await MoveInFieldWorks(oldExampleIsDeleted: false);
        await Sync();

        await fixture.CrdtApi.AddTranslation(_entryId, _senseId, _oldExampleId, NewTranslation("translation"));
        if (isEditedInFieldWorks)
        {
            var before = (await fixture.FwDataApi.GetExampleSentence(_entryId, _senseId, newExampleId))!;
            var after = before.Copy();
            after.Translations[0].Text["en"] = new RichString("edited", "en");
            await fixture.FwDataApi.UpdateExampleSentence(_entryId, _senseId, before, after);
        }
        await SyncTwice();

        (await Translations(_oldExampleId)).Should().Equal("translation");
        (await Translations(newExampleId)).Should().Equal(isEditedInFieldWorks ? "edited" : "translation");
        // the same object as before, with all that only FieldWorks knows of it
        (await fixture.FwDataApi.GetExampleSentence(_entryId, _senseId, newExampleId))!.Translations.Single().Id.Should().Be(_translationId);
    }

    private async Task<Guid> MoveInFieldWorks(bool oldExampleIsDeleted)
    {
        var newExampleId = Guid.NewGuid();
        await fixture.FwDataApi.CreateExampleSentence(_entryId, _senseId, NewExample(newExampleId, "translation"));
        if (oldExampleIsDeleted) await fixture.FwDataApi.DeleteExampleSentence(_entryId, _senseId, _oldExampleId);
        return newExampleId;
    }

    private ExampleSentence NewExample(Guid id, string translation) =>
        new() { Id = id, Sentence = { ["en"] = new RichString("sentence", "en") }, Translations = [NewTranslation(translation)] };

    private Translation NewTranslation(string text) => new() { Id = _translationId, Text = { ["en"] = new RichString(text, "en") } };

    private async Task<string[]> Translations(Guid exampleId) =>
        [.. (await fixture.FwDataApi.GetExampleSentence(_entryId, _senseId, exampleId))!.Translations.Select(t => t.Text["en"].GetPlainText())];

    private async Task<SyncResult> Sync()
    {
        var snapshot = await fixture.Services.GetRequiredService<ProjectSnapshotService>().GetProjectSnapshot(fixture.FwDataApi.Project);
        var result = await fixture.SyncService.Sync(fixture.CrdtApi, fixture.FwDataApi, snapshot!);
        await fixture.RegenerateAndGetSnapshot();
        return result;
    }

    private async Task SyncTwice()
    {
        await Sync();
        SyncTests.AssertSnapshotsAreEquivalent(await fixture.FwDataApi.TakeProjectSnapshot(), await fixture.CrdtApi.TakeProjectSnapshot());
        (await Sync()).Should().Be(new SyncResult(0, 0));
    }
}
