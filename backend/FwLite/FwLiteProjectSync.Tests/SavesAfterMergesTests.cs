using FwLiteProjectSync.Tests.Fixtures;
using LcmCrdt;
using LcmCrdt.Changes;
using LcmCrdt.Tests.Utils;
using LcmCrdt.Utils;
using Microsoft.Extensions.DependencyInjection;
using MiniLcm;
using MiniLcm.Exceptions;
using MiniLcm.Models;
using MiniLcm.SyncHelpers;
using SIL.Harmony;
using SIL.Harmony.Core;

namespace FwLiteProjectSync.Tests;

/// <summary>
/// Somebody has a word open while the sync brings a merge from FieldWorks, with what others typed in the merged word (A into B, a1 into b1).
/// A save that names what it began with doesn't replace that, and brings nothing back.
/// </summary>
[Trait("Category", "Integration")]
public class SavesAfterMergesTests(SyncFixture fixture) : MergeSyncTestsBase(fixture)
{
    private const string Merged = "B(b1:eb:ea a2) C(c1)";

    public override async Task InitializeAsync()
    {
        await base.InitializeAsync();
        await CreateEntry(FwData, "A", Sense("a1", "ea"), Sense("a2"));
        await CreateEntry(FwData, "B", Sense("b1", "eb"));
        await CreateEntry(FwData, "C", Sense("c1"));
        await Import();
    }

    [Theory]
    [InlineData(false, "")]
    [InlineData(false, "own")]
    [InlineData(true, "")]
    [InlineData(true, "own")]
    public async Task OfTheWordThatStays(bool repeatsMerges, string before)
    {
        Fixture.SyncConfig.RepeatFieldWorksMergesInCrdt = repeatsMerges;
        if (before != "") await Edit(FwData, "B", e => e.Note["en"] = new(before, "en"));
        await Sync();
        var open = await Entry(Crdt, "B");
        await Edit(Crdt, "A", e => (e.Note["en"], e.Senses[0].Gloss["en"]) = (new("typed", "en"), "typed gloss"));
        MergeInFieldWorks("A", "B", ("a1", "b1"));
        await Sync();
        var merged = await Entry(Crdt, "B");
        NoteOf(merged).Should().Be(before == "" ? "typed" : "own; typed");

        await Save(open, e => e.Note["en"] = new("mine", "en")).Should().ThrowAsync<ChangedMeanwhileException>();
        await Save(open, e => e.Senses[0].Gloss["en"] = "mine").Should().ThrowAsync<ChangedMeanwhileException>();
        await FluentActions.Awaiting(() => Crdt.DeleteEntry(open.Id, open)).Should().ThrowAsync<ChangedMeanwhileException>();
        (await Entry(Crdt, "B")).Should().BeEquivalentTo(merged);

        // What the merge didn't touch, and what starts from the joined text
        await Save(open, e => e.LiteralMeaning["en"] = new("literal", "en"))();
        await Save(await Entry(Crdt, "B"), e => e.Note["en"] = new("typed and mine", "en"))();
        (await SyncTwice()).Should().Be(Merged);
        var inFwData = await Entry(FwData, "B");
        NoteOf(inFwData).Should().Be("typed and mine");
        inFwData.LiteralMeaning["en"].GetPlainText().Should().Be("literal");
        inFwData.Senses[0].Gloss["en"].Should().Contain("typed gloss");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task OfTheWordThatIsGone(bool repeatsMerges)
    {
        Fixture.SyncConfig.RepeatFieldWorksMergesInCrdt = repeatsMerges;
        var open = await Entry(Crdt, "A");
        await Edit(Crdt, "A", e => e.Note["en"] = new("typed", "en"));
        MergeInFieldWorks("A", "B", ("a1", "b1"));
        await Sync();

        // The editor shows the own text to copy then
        await Save(open, e => e.Note["en"] = new("mine", "en")).Should().ThrowAsync<NotFoundException>();
        await Save(open, e => e.Senses[1].Gloss["en"] = "mine").Should().ThrowAsync<NotFoundException>();
        await Crdt.DeleteEntry(open.Id, open);

        (await SyncTwice()).Should().Be(Merged);
        var kept = await Entry(FwData, "B");
        NoteOf(kept).Should().Be("typed");
        kept.Senses[1].Gloss["en"].Should().Be("a2");
    }

    /// <summary>a2 is in B by now, where somebody else changed it</summary>
    [Fact]
    public async Task OfAMeaningThatMovedOn()
    {
        var open = await Entry(Crdt, "A");
        await Crdt.MoveSense(Id("B"), Id("a2"), new(null, null), MoveKind.Reparent);
        await Edit(Crdt, "B", e => e.Senses.Single(s => s.Id == Id("a2")).Gloss["en"] = "theirs");

        await Save(open, e => e.Senses[1].Gloss["en"] = "mine").Should().ThrowAsync<Exception>();
        (await Entry(Crdt, "B")).Senses.Single(s => s.Id == Id("a2")).Gloss["en"].Should().Be("theirs");
    }

    /// <summary>
    /// The phone was offline and moved c1 into D, which FieldWorks had deleted. It comes back into C, and at the same time FieldWorks merges C into B.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ALateMoveIntoADeletedWord_WhoseOldWordIsMerged(bool repeatsMerges)
    {
        Fixture.SyncConfig.RepeatFieldWorksMergesInCrdt = repeatsMerges;
        await CreateEntry(FwData, "D", Sense("d1"));
        await Sync();
        var early = DateTimeOffset.UtcNow;
        await FwData.DeleteEntry(Id("D"));
        // As FwHeadless signs it
        using var _ = Fixture.Services.GetRequiredService<CommitMetadataInterceptor>().Intercept(metadata => metadata.AuthorName = CommitHelpers.FieldWorksAuthorName);
        await Sync();
        var note = new UpdateObjectInput<Entry>().Set(e => e.Note["en"], new RichString("late", "en"));
        await ((ISyncable)Fixture.Services.GetRequiredService<DataModel>()).AddRangeFromSync([SyncedCommit.Create(new HybridDateTime(early, 0),
        [
            new MoveSenseToEntryChange(Id("c1"), Id("D"), 1),
            new JsonPatchChange<Entry>(Id("C"), note.Patch),
        ])]);
        MergeInFieldWorks("C", "B");

        (await SyncTwice()).Should().Be("A(a1:ea a2) B(b1:eb c1)");
        NoteOf(await Entry(FwData, "B")).Should().Be("late");
        NoteOf(await Entry(Crdt, "B")).Should().Be("late");
    }

    private Func<Task> Save(Entry open, Action<Entry> edit)
    {
        var after = open.Copy();
        edit(after);
        return () => Crdt.UpdateEntry(open, after, onlyIfUnchanged: true);
    }

    private static string NoteOf(Entry entry) => entry.Note.TryGetValue("en", out var text) ? text.GetPlainText() : "";
}
