using FwLiteProjectSync.Tests.Fixtures;
using LcmCrdt;
using LcmCrdt.Changes;
using LcmCrdt.Changes.ExampleSentences;
using LcmCrdt.Utils;
using LexCore.Sync;
using Microsoft.Extensions.DependencyInjection;
using MiniLcm;
using MiniLcm.Models;
using SIL.Harmony.Changes;

namespace FwLiteProjectSync.Tests;

/// <summary>
/// <see cref="LateMoveSyncTests"/> with words that were merged before: a part of A(a1:ea a2) or B(b1:eb b2) is moved into W(w1:ew), which FieldWorks has deleted by then.
/// A merge is never a delete, so what it moved stays where FieldWorks has it, whatever became of the merge.
/// </summary>
[Trait("Category", "Integration")]
public class LateMoveAfterMergeTests(SyncFixture fixture) : MergeSyncTestsBase(fixture)
{
    private static readonly string[] Histories =
    [
        "", "A>B", "A>B undo", "A>B a1>b1", "A>B a1>b1 undo", "A>B B>C", "A>B B>C undo", "B>A", "A>X", "W>C", "W>C undo", "A>W", "A>W undo", "A>B then B deleted by others", "A>B with B>A", "A>B B>W undo B",
        "A>B in FieldWorks", "A>B a1>b1 in FieldWorks"
    ];

    public override async Task InitializeAsync()
    {
        await base.InitializeAsync();
        await CreateEntry(FwData, "A", Sense("a1", "ea"), Sense("a2"));
        await CreateEntry(FwData, "B", Sense("b1", "eb"), Sense("b2"));
        await CreateEntry(FwData, "C", Sense("c1", "ec"));
        await CreateEntry(FwData, "W", Sense("w1", "ew"));
        await CreateEntry(FwData, "X");
        await Import();
    }

    public static IEnumerable<object[]> Cases() =>
        from history in Histories
        from part in new[] { "a1", "ea", "b1", "eb" }
        from isSynced in new[] { true, false }
        // FieldWorks deletes W before it hears of the merge: then the other word stands for it, and isn't deleted
        where isSynced || history is not ("W>C" or "A>W")
        select new object[] { history, part, isSynced };

    public static IEnumerable<object[]> SyncedCases() => Cases().Where(c => (bool)c[2]).Select(c => c[..2]);

    [Theory]
    [MemberData(nameof(Cases))]
    public async Task WhatWasMovedIntoADeletedWord_StaysWhereFieldWorksHasIt(string history, string part, bool isSynced)
    {
        await Write(history);
        if (isSynced || history.EndsWith("FieldWorks")) await Sync();
        var time = await DeleteInFieldWorks();
        var expected = await Show(FwData);

        await Receive(time, (Id(part), MoveIntoW(part)));

        (await SyncTwice()).Should().Be(expected);
    }

    /// <summary>Somebody in FW Lite deleted it where they had put it</summary>
    [Theory]
    [MemberData(nameof(SyncedCases))]
    public async Task WhatFwLiteDeletedThere_StaysDeleted(string history, string part)
    {
        await Write(history);
        await Sync();
        var time = await DeleteInFieldWorks();
        var expected = (await Show(FwData)).Replace(part is "a1" ? "a1:ea" : part is "b1" ? "b1:eb" : ":" + part, "").Replace("(:ea ", "(");

        await Receive(time, (Id(part), MoveIntoW(part)), (Id(part), char.IsLetter(part[1]) ? new DeleteChange<ExampleSentence>(Id(part)) : new DeleteChange<Sense>(Id(part))));

        (await SyncTwice()).Should().Be(expected.Replace("( ", "(").Replace(" )", ")").Replace("  ", " "));
    }

    public static IEnumerable<object[]> TakenOutCases() =>
        from history in new[] { "", "A>B", "A>B undo", "A>B a1>b1", "A>B B>C" }
        from part in new[] { "a1", "ea", "b1", "eb" }
        from isSynced in new[] { true, false }
        // Then a1 isn't there any more, or FieldWorks moves it while it becomes part of another one
        where !(history == "A>B a1>b1" && part == "a1")
        select new object[] { history, part, isSynced };

    /// <summary>FW Lite deletes the word, without having heard that FieldWorks took a part out of it. That it came there with a merge makes no difference</summary>
    [Theory]
    [MemberData(nameof(TakenOutCases))]
    public async Task WhatFieldWorksTookOut_StaysWhenFwLiteDeletesTheWord(string history, string part, bool isSynced)
    {
        await Write(history);
        if (isSynced) await Sync();
        if (part[0] == 'e')
        {
            var sense = (await FwData.GetEntries().ToArrayAsync()).SelectMany(e => e.Senses).Single(s => s.ExampleSentences.Any(e => e.Id == Id(part)));
            await FwData.MoveExampleSentence(Id("W"), Id("w1"), Id(part), new(null, null), MoveKind.Reparent);
            sense.Id.Should().NotBe(Id("w1"));
        }
        else await FwData.MoveSense(Id("X"), Id(part), new(null, null), MoveKind.Reparent);
        var entries = await Crdt.GetEntries().ToArrayAsync();
        var word = entries.Single(e => e.Senses.Any(s => s.Id == Id(part) || s.ExampleSentences.Any(x => x.Id == Id(part))));
        await Crdt.DeleteEntry(word.Id);

        var result = await SyncTwice();
        result.Should().Contain(part[0] == 'e' ? "W(w1:" : $"X({part}").And.Contain(part);
        result.Should().NotContain(Names[word.Id] + "(");
    }

    private IChange MoveIntoW(string part) =>
        part[0] == 'e' ? new MoveExampleSentenceToSenseChange(Id(part), Id("w1"), 2) : new MoveSenseToEntryChange(Id(part), Id("W"), 2);

    private async Task Write(string history)
    {
        switch (history)
        {
            case "": return;
            case "A>X":
                // Does nothing, because somebody had deleted the other one
                var (source, target) = (await Entry(Crdt, "A"), await Entry(Crdt, "X"));
                var time = DateTimeOffset.UtcNow;
                await Task.Delay(10);
                await Crdt.MergeEntries(source, target, target, new Dictionary<Guid, Guid>());
                await Receive(time, (Id("X"), new DeleteChange<Entry>(Id("X"))));
                (await Show(Crdt)).Should().StartWith("A(a1:ea a2) ");
                return;
            case "A>B then B deleted by others":
                await MergeInLite("A", "B");
                await Receive(DateTimeOffset.UtcNow, (Id("B"), new DeleteChange<Entry>(Id("B"))));
                (await Show(Crdt)).Should().StartWith("A(a1:ea a2) C(");
                return;
            case "A>B with B>A":
                var before = DateTimeOffset.UtcNow;
                await Task.Delay(10);
                await MergeInLite("A", "B");
                await Receive(before, (Id("B"), new LcmCrdt.Changes.Merging.MergeChange<Entry>(Id("B"), Id("A"))));
                (await Show(Crdt)).Should().StartWith("A(a1:ea a2 b1:eb b2) C(");
                return;
            case "A>B in FieldWorks":
                MergeInFieldWorks("A", "B");
                return;
            case "A>B a1>b1 in FieldWorks":
                MergeInFieldWorks("A", "B", ("a1", "b1"));
                return;
        }
        var merges = history.Split(' ').Where(step => step.Contains('>')).Select(step => step.Split('>')).ToArray();
        var ofMeanings = merges.Where(m => char.IsLower(m[0][0])).Select(m => (m[0], m[1])).ToArray();
        foreach (var merge in merges.Where(m => char.IsUpper(m[0][0]))) await MergeInLite(merge[0], merge[1], ofMeanings);
        if (history.Contains("undo")) await Crdt.UndoMergeEntries(Id(history.EndsWith('B') ? "B" : merges[0][0]));
    }

    /// <returns>when the move is made</returns>
    private async Task<DateTimeOffset> DeleteInFieldWorks()
    {
        // W can have been merged into another word, which then stands for it
        foreach (var name in new[] { "W", "C" })
        {
            if (await FwData.GetEntry(Id(name)) is null) continue;
            await FwData.DeleteEntry(Id(name));
            break;
        }
        await Sync();
        await Task.Delay(10);
        return DateTimeOffset.UtcNow;
    }

    private Task Receive(DateTimeOffset time, params (Guid EntityId, IChange Change)[] changes) => LateMoveSyncTests.Receive(Fixture, time, changes);

    protected override async Task<SyncResult> Sync()
    {
        using var stamp = Fixture.Services.GetRequiredService<CommitMetadataInterceptor>().Intercept(metadata => metadata.AuthorName = CommitHelpers.FieldWorksAuthorName);
        return await base.Sync();
    }
}
