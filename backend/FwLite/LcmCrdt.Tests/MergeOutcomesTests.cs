using LcmCrdt.Changes;
using LcmCrdt.Changes.Entries;
using LcmCrdt.Changes.Merging;
using LcmCrdt.Utils;
using SIL.Harmony.Changes;
using SIL.Harmony.Core;

namespace LcmCrdt.Tests;

/// <summary>What Activity and the history say about merges and links, also when somebody else did something meanwhile</summary>
public class MergeOutcomesTests : HistoryServiceActivityTestsBase
{
    private async Task<ActivityChange> InActivity(Commit commit) => (await Service.ProjectActivity()).Single(a => a.CommitId == commit.Id).Changes[0];

    [Fact]
    public async Task AMerge_NamesBoth_AndShowsWhatTheOnesThatStayGot()
    {
        var (sourceId, targetId) = (await CreateEntry("numba"), await CreateEntry("nyumba"));
        var (senseId, intoId) = (await CreateSense(sourceId, "home", 1), await CreateSense(targetId, "house", 1));
        var before = await Fixture.Api.GetEntry(targetId);
        var result = before! with { Note = new() { ["en"] = new RichString("chosen", "en") } };

        await Fixture.Api.MergeEntries((await Fixture.Api.GetEntry(sourceId))!, before!, result, new Dictionary<Guid, Guid> { [senseId] = intoId });

        var activity = (await Service.ProjectActivity())[0];
        var info = activity.Changes.Should().ContainSingle().Subject.Info;
        info.Entry!.Headword.Should().Be("numba");
        info.Target!.Text.Should().Be("nyumba");
        info.HadNoEffect.Should().BeNull();
        var context = await Service.LoadChangeContext(activity.CommitId, 0);
        context.HadNoEffect.Should().BeNull();
        // Not the meaning, which got nothing
        context.Others!.Select(o => o.Snapshot!.Id).Should().Equal(targetId);
        ((Entry)context.Others![0].PreviousSnapshot!).Note.Should().BeEmpty();
        ((Entry)context.Others![0].Snapshot!).Note["en"].GetPlainText().Should().Be("chosen");
        context.Others.Should().AllSatisfy(o => o.AffectedEntries.Should().ContainSingle().Which.Id.Should().Be(targetId));
        // A person looks for it in the word that is still there
        (await Service.GetHistory(targetId))[^1].ChangeName.Should().Be("Merge entry");
        (await Service.GetHistory(intoId))[^1].ChangeName.Should().Be("Merge entry");

        await Fixture.Api.UndoMergeEntries(sourceId);

        activity = (await Service.ProjectActivity())[0];
        activity.Changes.Select(c => c.Info.Target?.Text).Should().Equal("nyumba", "house");
        context = await Service.LoadChangeContext(activity.CommitId, 0);
        ((Entry)context.Others.Should().ContainSingle().Subject.Snapshot!).Note.Should().BeEmpty();
        (await Service.GetHistory(targetId))[^1].ChangeName.Should().Be("Undo merge of entry");
        (await Service.GetHistory(intoId))[^1].ChangeName.Should().Be("Undo merge of sense");
    }

    [Fact]
    public async Task AMerge_ShowsTheMeaningThatGotSomething()
    {
        var (sourceId, targetId) = (await CreateEntry("numba"), await CreateEntry("nyumba"));
        var (senseId, intoId) = (await CreateSense(sourceId, "home", 1), await CreateSense(targetId, "house", 1));
        var before = (await Fixture.Api.GetEntry(targetId))!;
        var result = before.Copy();
        result.Senses[0].Gloss["en"] = "house; home";

        await Fixture.Api.MergeEntries((await Fixture.Api.GetEntry(sourceId))!, before, result, new Dictionary<Guid, Guid> { [senseId] = intoId });

        var context = await Service.LoadChangeContext((await Service.ProjectActivity())[0].CommitId, 0);
        context.Others!.Select(o => o.Snapshot!.Id).Should().Equal(targetId, intoId);
        ((Sense)context.Others![1].PreviousSnapshot!).Gloss["en"].Should().Be("house");
        ((Sense)context.Others![1].Snapshot!).Gloss["en"].Should().Be("house; home");
    }

    [Fact]
    public async Task AMerge_ThatSomebodyElsesMergeTurnedIntoNothing_SaysSo()
    {
        var (sourceId, targetId, otherId) = (await CreateEntry("source"), await CreateEntry("target"), await CreateEntry("other"));
        var merged = await DataModel.AddChange(ClientId, new MergeChange<Entry>(otherId, sourceId), Meta());
        // By somebody who hadn't received that
        var nothing = await DataModel.AddChange(ClientId, new MergeChange<Entry>(sourceId, targetId), Meta());

        (await InActivity(merged)).Info.HadNoEffect.Should().BeNull();
        (await InActivity(nothing)).Info.HadNoEffect.Should().BeTrue();
        var context = await Service.LoadChangeContext(nothing.Id, 0);
        context.HadNoEffect.Should().BeTrue();
        context.Others.Should().BeNull();
        ((Entry)context.Snapshot!).DeletedAt.Should().BeNull();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AMerge_OfWhatSomebodyElseMergedBefore_IsNotCalledNothing(bool otherWayRound)
    {
        var (sourceId, targetId) = (await CreateEntry("source"), await CreateEntry("target"));
        await DataModel.AddChange(ClientId, otherWayRound ? new MergeChange<Entry>(targetId, sourceId) : new MergeChange<Entry>(sourceId, targetId), Meta());

        var again = await DataModel.AddChange(ClientId, new MergeChange<Entry>(sourceId, targetId), Meta());

        (await InActivity(again)).Info.HadNoEffect.Should().BeNull();
    }

    [Fact]
    public async Task AMergeThatWasUndoneLater_StillDidSomething_AndSoDidItsUndo()
    {
        var (sourceId, targetId) = (await CreateEntry("source"), await CreateEntry("target"));
        var merge = await DataModel.AddChange(ClientId, new MergeChange<Entry>(sourceId, targetId), Meta());
        var undo = await DataModel.AddChange(ClientId, new UndoMergeChange<Entry>(sourceId, targetId), Meta());
        await DataModel.AddChange(ClientId, new DeleteChange<Entry>(sourceId), Meta());

        (await InActivity(merge)).Info.HadNoEffect.Should().BeNull();
        (await InActivity(undo)).Info.HadNoEffect.Should().BeNull();
    }

    [Fact]
    public async Task AnUndo_OfAMergeThatIsInAnotherOneByNow_SaysSo()
    {
        var (sourceId, targetId, otherId) = (await CreateEntry("source"), await CreateEntry("target"), await CreateEntry("other"));
        await DataModel.AddChange(ClientId, new MergeChange<Entry>(sourceId, otherId), Meta());

        var undo = await DataModel.AddChange(ClientId, new UndoMergeChange<Entry>(sourceId, targetId), Meta());

        (await InActivity(undo)).Info.HadNoEffect.Should().BeTrue();
    }

    /// <summary>What it is like now says nothing about an earlier undo</summary>
    [Fact]
    public async Task AnUndoThatDidNothing_StillSaysSoAfterALaterOneThatDid()
    {
        var (sourceId, targetId, otherId) = (await CreateEntry("source"), await CreateEntry("target"), await CreateEntry("other"));
        await DataModel.AddChange(ClientId, new MergeChange<Entry>(sourceId, otherId), Meta());
        var nothing = await DataModel.AddChange(ClientId, new UndoMergeChange<Entry>(sourceId, targetId), Meta());
        var undo = await DataModel.AddChange(ClientId, new UndoMergeChange<Entry>(sourceId, otherId), Meta());

        (await InActivity(nothing)).Info.HadNoEffect.Should().BeTrue();
        (await InActivity(undo)).Info.HadNoEffect.Should().BeNull();
    }

    [Fact]
    public async Task ADelete_ByOneWhoDidNotKnowAMerge_ShowsWhatItBroughtBack()
    {
        var (knownId, unknownId, targetId) = (await CreateEntry("known"), await CreateEntry("unknown"), await CreateEntry("target"));
        await DataModel.AddChange(ClientId, new MergeChange<Entry>(knownId, targetId), Meta());
        await DataModel.AddChange(ClientId, new MergeChange<Entry>(unknownId, targetId, included: [knownId]), Meta());

        var delete = await DataModel.AddChange(ClientId, new DeleteWithMergedChange<Entry>(targetId, [knownId]), Meta());

        var context = await Service.LoadChangeContext(delete.Id, 0);
        context.ChangeName.Should().Be("Delete entry with what was merged into it");
        var back = context.Others.Should().ContainSingle().Subject;
        back.Snapshot!.Id.Should().Be(unknownId);
        back.Snapshot.DeletedAt.Should().BeNull();
        back.PreviousSnapshot!.DeletedAt.Should().NotBeNull();
        (await Fixture.Api.GetEntry(unknownId)).Should().NotBeNull();
    }

    /// <summary>The one that was merged into the first deleted one is back only with the second delete</summary>
    [Fact]
    public async Task TwoDeletesInAChain_ByOneWhoDidNotKnowTheMerges_ShowWhatTheyBroughtBack()
    {
        var (firstId, middleId, lastId) = (await CreateEntry("first"), await CreateEntry("middle"), await CreateEntry("last"));
        await DataModel.AddChange(ClientId, new MergeChange<Entry>(firstId, middleId), Meta());
        await DataModel.AddChange(ClientId, new MergeChange<Entry>(middleId, lastId, included: [firstId]), Meta());

        await DataModel.AddChange(ClientId, new DeleteChange<Entry>(middleId), Meta());
        var delete = await DataModel.AddChange(ClientId, new DeleteChange<Entry>(lastId), Meta());

        (await Fixture.Api.GetEntry(firstId)).Should().NotBeNull();
        (await Service.LoadChangeContext(delete.Id, 0)).Others.Should().ContainSingle().Which.Snapshot!.Id.Should().Be(firstId);
    }

    [Fact]
    public async Task TheFilter_HasPlainNames()
    {
        var (sourceId, targetId) = (await CreateEntry("source"), await CreateEntry("target"));
        await DataModel.AddChange(ClientId, new MergeChange<Entry>(sourceId, targetId), Meta());
        await DataModel.AddChange(ClientId, new UndoMergeChange<Entry>(sourceId, targetId), Meta());
        await DataModel.AddChange(ClientId, new DeleteWithMergedChange<Entry>(targetId, []), Meta());

        (await Service.ListActivityChangeTypes()).Select(t => t.Label).Should()
            .Contain(["Merge entry", "Undo merge of entry", "Delete entry with what was merged into it"]);
    }

    [Fact]
    public async Task ALink_ThatWouldCloseACircle_SaysThatItWasNotMade()
    {
        var (aId, bId) = (await CreateEntry("a"), await CreateEntry("b"));
        var made = await DataModel.AddChange(ClientId, new AddVariantChange(Guid.NewGuid(), aId, bId), Meta());
        // By somebody who hadn't received that
        var variant = await DataModel.AddChange(ClientId, new AddVariantChange(Guid.NewGuid(), bId, aId), Meta());
        var component = await DataModel.AddChange(ClientId, new AddEntryComponentChange(ComplexFormComponent.FromEntries(new() { Id = bId }, new() { Id = aId })), Meta());

        (await InActivity(made)).Info.HadNoEffect.Should().BeNull();
        foreach (var dropped in new[] { variant, component })
        {
            var info = (await InActivity(dropped)).Info;
            info.HadNoEffect.Should().BeTrue();
            (info.Entry!.Headword, info.Target!.Text).Should().Be(("b", "a"));
            (await Service.LoadChangeContext(dropped.Id, 0)).HadNoEffect.Should().BeTrue();
            (await Service.GetHistory(aId)).Single(h => h.CommitId == dropped.Id).Info.HadNoEffect.Should().BeTrue();
        }
    }

    [Fact]
    public async Task ALink_ToADeletedWord_SaysThatItWasNotMade()
    {
        var (aId, bId) = (await CreateEntry("a"), await CreateEntry("b"));
        await DataModel.AddChange(ClientId, new DeleteChange<Entry>(bId), Meta());
        var link = await DataModel.AddChange(ClientId, new AddVariantChange(Guid.NewGuid(), aId, bId), Meta());

        (await InActivity(link)).Info.HadNoEffect.Should().BeTrue();
    }

    [Fact]
    public async Task ALink_ThatIsThereOrWasThere_DoesNotSayThatItWasNotMade()
    {
        var (aId, bId, cId) = (await CreateEntry("a"), await CreateEntry("b"), await CreateEntry("c"));
        var (linkId, removedId) = (Guid.NewGuid(), Guid.NewGuid());
        var link = await DataModel.AddChange(ClientId, new AddVariantChange(linkId, aId, bId), Meta());
        // Two people made the same one: the words are linked
        var again = await DataModel.AddChange(ClientId, new AddVariantChange(Guid.NewGuid(), aId, bId), Meta());
        var removed = await DataModel.AddChange(ClientId, new AddVariantChange(removedId, aId, cId), Meta());
        await DataModel.AddChange(ClientId, new DeleteChange<Variant>(removedId), Meta());

        foreach (var commit in new[] { link, again, removed })
        {
            (await InActivity(commit)).Info.HadNoEffect.Should().BeNull();
            (await Service.LoadChangeContext(commit.Id, 0)).HadNoEffect.Should().BeNull();
        }
    }
}
