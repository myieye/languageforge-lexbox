using FwDataMiniLcmBridge.Api;
using FwLiteProjectSync.Tests.Fixtures;
using LcmCrdt;
using LcmCrdt.Lab;
using Microsoft.Extensions.DependencyInjection;
using MiniLcm;
using MiniLcm.Exceptions;
using MiniLcm.Models;
using MiniLcm.SyncHelpers;
using SIL.Harmony;

namespace FwLiteProjectSync.Tests.Lab;

/// <summary>
/// Experiment, never to be merged. What a FieldWorks sync does with work that is held back, on real FieldWorks
/// projects. "Finding" tests pin behaviour that is a problem, so the experiment's doc can point at them.
/// </summary>
public class LabReviewFlexTests : IAsyncLifetime
{
    private const string Manager = "manager";
    private readonly SyncFixture _fixture = SyncFixture.Create($"lab-review-{Guid.NewGuid():N}"[..20], "LabReview");
    private readonly HashSet<Guid> _held = [];
    private ProjectSnapshot _snapshot = null!;
    private LabReview _review = null!;
    private Entry _live = null!;

    private CrdtMiniLcmApi Lite => _fixture.CrdtApi;
    private FwDataMiniLcmApi Flex => _fixture.FwDataApi;

    public async Task InitializeAsync()
    {
        await _fixture.InitializeAsync();
        _live = await Flex.CreateEntry(Word("cat", "animal"));
        await _fixture.SyncService.Import(Lite, Flex);
        _snapshot = await _fixture.RegenerateAndGetSnapshot();
        _review = new LabReview(Lite, _fixture.Services.GetRequiredService<DataModel>(), Lite.ProjectData.ClientId);
        _live = (await Lite.GetEntry(_live.Id))!;
    }

    public Task DisposeAsync() => _fixture.DisposeAsync();

    private static Entry Word(string word, string gloss) => new()
    {
        Id = Guid.NewGuid(),
        LexemeForm = { { "en", word } },
        Senses = [new Sense { Id = Guid.NewGuid(), Gloss = { { "en", gloss } } }]
    };

    private static Entry WithGloss(Entry entry, string gloss)
    {
        var copy = entry.Copy();
        copy.Senses[0].Gloss["en"] = gloss;
        return copy;
    }

    private async Task Sync(bool holdAwareSnapshot = true)
    {
        await _fixture.SyncService.Sync(Lite, Flex, _snapshot, labHeldEntries: _held);
        _snapshot = await _fixture.RegenerateAndGetSnapshot();
        if (holdAwareSnapshot) _snapshot = await LabFlexHold.Hide(_snapshot, Flex, _held);
    }

    private static async Task<string?> Gloss(IMiniLcmReadApi api, Guid entryId) =>
        (await api.GetEntry(entryId))?.Senses[0].Gloss["en"];

    // ---- variant B: suggestions beside the entry

    [Fact]
    public async Task Suggestions_StayOutOfFieldWorksAndSurviveSyncs()
    {
        var newWord = Word("dog", "animal");
        var edit = await _review.Suggest(_live, WithGloss(_live, "pet"), "ana");
        var create = await _review.Suggest(null, newWord, "ana");

        await Sync();
        await Sync();

        (await Gloss(Flex, _live.Id)).Should().Be("animal");
        (await Flex.GetEntry(newWord.Id)).Should().BeNull();
        await _review.Approve(edit, Manager);
        await _review.Approve(create, Manager);
        await Sync();
        (await Gloss(Flex, _live.Id)).Should().Be("pet");
        (await Gloss(Flex, newWord.Id)).Should().Be("animal");
    }

    [Fact]
    public async Task Suggestion_FieldWorksChangedTheSameField_IsAConflict()
    {
        var edit = await _review.Suggest(_live, WithGloss(_live, "pet"), "ana");
        var inFlex = (await Flex.GetEntry(_live.Id))!;
        await Flex.UpdateEntry(inFlex, WithGloss(inFlex, "small animal"));
        await Sync();

        (await _review.Approve(edit, Manager)).Outcome.Should().Be(LabApproveOutcome.Conflict);
        (await Gloss(Lite, _live.Id)).Should().Be("small animal");
        (await Gloss(Flex, _live.Id)).Should().Be("small animal");
    }

    [Fact]
    public async Task Suggestion_FieldWorksDeletedTheEntry_IsReportedAndKept()
    {
        var edit = await _review.Suggest(_live, WithGloss(_live, "pet"), "ana");
        await Flex.DeleteEntry(_live.Id);
        await Sync();

        (await _review.Approve(edit, Manager)).Outcome.Should().Be(LabApproveOutcome.EntryNotLive);
        (await _review.Get(edit)).After!.Senses[0].Gloss["en"].Should().Be("pet");
    }

    [Fact]
    public async Task Suggestion_FieldWorksMovedTheMeaningToAnotherEntry_IsAConflict()
    {
        var other = await Flex.CreateEntry(Word("feline", "cat family"));
        await Sync();
        _live = (await Lite.GetEntry(_live.Id))!;
        var edit = await _review.Suggest(_live, WithGloss(_live, "pet"), "ana");
        await Flex.MoveSense(other.Id, _live.Senses[0].Id, new BetweenPosition(other.Senses[0].Id, null), MoveKind.Reparent);
        await Sync();

        (await _review.Approve(edit, Manager)).Outcome.Should().Be(LabApproveOutcome.Conflict);
    }

    // ---- variant C: live in Lite, held back from FieldWorks

    [Fact]
    public async Task Finding_LiveButHeldFromFlex_WithTodaysSnapshot_TheNextSyncUndoesTheEdit()
    {
        await Lite.UpdateEntry(_live, WithGloss(_live, "pet"));
        _held.Add(_live.Id);

        await Sync(holdAwareSnapshot: false);
        (await Gloss(Lite, _live.Id)).Should().Be("pet");
        await Sync(holdAwareSnapshot: false);

        (await Gloss(Lite, _live.Id)).Should().Be("animal", "the sync takes FieldWorks' old value for a new edit");
    }

    [Fact]
    public async Task Finding_LiveButHeldFromFlex_WithTodaysSnapshot_TheNextSyncDeletesTheNewWord()
    {
        var newWord = await Lite.CreateEntry(Word("dog", "animal"));
        _held.Add(newWord.Id);

        await Sync(holdAwareSnapshot: false);
        await Sync(holdAwareSnapshot: false);

        (await Lite.GetEntry(newWord.Id)).Should().BeNull("the sync takes the missing entry for one deleted in FieldWorks");
    }

    [Fact]
    public async Task LiveButHeldFromFlex_WithAHoldAwareSnapshot_SurvivesAndArrivesOnRelease()
    {
        var newWord = await Lite.CreateEntry(Word("dog", "animal"));
        await Lite.UpdateEntry(_live, WithGloss(_live, "pet"));
        _held.UnionWith([_live.Id, newWord.Id]);

        await Sync();
        await Sync();
        (await Gloss(Lite, _live.Id)).Should().Be("pet");
        (await Gloss(Lite, newWord.Id)).Should().Be("animal");
        (await Gloss(Flex, _live.Id)).Should().Be("animal");
        (await Flex.GetEntry(newWord.Id)).Should().BeNull();

        _held.Clear();
        await Sync();
        (await Gloss(Flex, _live.Id)).Should().Be("pet");
        (await Gloss(Flex, newWord.Id)).Should().Be("animal");
    }

    [Fact]
    public async Task Finding_LiveButHeldFromFlex_AFieldWorksEditStillReplacesItWithoutAWarning()
    {
        await Lite.UpdateEntry(_live, WithGloss(_live, "pet"));
        _held.Add(_live.Id);
        await Sync();
        var inFlex = (await Flex.GetEntry(_live.Id))!;
        await Flex.UpdateEntry(inFlex, WithGloss(inFlex, "small animal"));
        await Sync();

        (await Gloss(Lite, _live.Id)).Should().Be("small animal");
    }

    [Fact]
    public async Task Finding_LiveButHeldFromFlex_ALinkFromAReleasedWord_StopsTheWholeSync()
    {
        var held = await Lite.CreateEntry(Word("dog", "animal"));
        _held.Add(held.Id);
        await Lite.CreateComplexFormComponent(ComplexFormComponent.FromEntries(_live, held));

        await FluentActions.Awaiting(() => Sync()).Should().ThrowAsync<SyncObjectException>();

        _held.Clear();
        await Sync();
        (await Flex.GetEntry(_live.Id))!.Components.Should().ContainSingle(c => c.ComponentEntryId == held.Id);
    }
}
