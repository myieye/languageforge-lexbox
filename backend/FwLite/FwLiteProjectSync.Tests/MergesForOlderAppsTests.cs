using FwDataMiniLcmBridge.Tests.MiniLcmTests;
using FwLiteProjectSync.Tests.Fixtures;
using LcmCrdt;
using LcmCrdt.Changes.Merging;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using MiniLcm;
using MiniLcm.Models;
using MiniLcm.SyncHelpers;
using SIL.Harmony;
using SIL.Harmony.Changes;

namespace FwLiteProjectSync.Tests;

/// <summary>
/// Merges made in FieldWorks while <see cref="FwLiteProjectSyncConfig.RepeatFieldWorksMergesInCrdt"/> is off, and after it was switched.
/// The words are A(a1:ea a2), B(b1:eb) and C(c1).
/// </summary>
[Trait("Category", "Integration")]
public class MergesForOlderAppsTests(SyncFixture fixture) : MergeSyncTestsBase(fixture)
{
    public override async Task InitializeAsync()
    {
        await base.InitializeAsync();
        IsOn = false;
        await CreateEntry(FwData, "A", Sense("a1", "ea"), Sense("a2"));
        await CreateEntry(FwData, "B", Sense("b1", "eb"));
        await CreateEntry(FwData, "C", Sense("c1"));
        await Import();
    }

    private bool IsOn { set => Fixture.SyncConfig.RepeatFieldWorksMergesInCrdt = value; }

    [Fact]
    public void ItIsOffByDefault() => new FwLiteProjectSyncConfig().RepeatFieldWorksMergesInCrdt.Should().BeFalse();

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task OlderAppsCanReadAMergeFromFieldWorks_UnlessItIsOn(bool isOn)
    {
        IsOn = isOn;
        await Component(Crdt, "C", "A");
        await Sync();
        var before = await StoredChanges();
        MergeInFieldWorks("A", "B", ("a1", "b1"));

        (await SyncTwice()).Should().Be("B(b1:eb:ea a2) C(c1) C>B");
        (await StoredChanges()).Skip(before.Length).Any(c => c is MergeChange<Entry> or MergeChange<Sense>).Should().Be(isOn);
        (await MergedInto("A")).Should().Be(isOn ? "B" : null);
        (await Latest<Entry>("A"))!.DeletedAt.Should().NotBeNull();
    }

    [Theory]
    [InlineData(false, "B")]
    [InlineData(true, "B")]
    [InlineData(false, "C")]
    [InlineData(true, "C")]
    public async Task ASecondMerge_AfterItWasSwitched(bool isFirstOn, string into)
    {
        IsOn = isFirstOn;
        MergeInFieldWorks("A", "B", ("a1", "b1"));
        await SyncTwice();
        IsOn = !isFirstOn;
        if (into == "B") MergeInFieldWorks("C", "B", ("c1", "a2"));
        else MergeInFieldWorks("B", "C", ("b1", "c1"));

        (await SyncTwice()).Should().Be(into == "B" ? "B(b1:eb:ea a2)" : "C(c1:eb:ea a2)");
        await Fixture.Services.GetRequiredService<DataModel>().RegenerateSnapshots();
        (await ShouldBeInSync()).Should().Be(into == "B" ? "B(b1:eb:ea a2)" : "C(c1:eb:ea a2)");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SwitchedAfterASyncThatDidNotSaveItsSnapshot(bool isFirstOn)
    {
        var snapshot = await SavedSnapshot();
        MergeInFieldWorks("A", "B", ("a1", "b1"));
        IsOn = isFirstOn;
        await Fixture.SyncService.Sync(Crdt, FwData, snapshot);
        IsOn = !isFirstOn;

        (await SyncTwice()).Should().Be("B(b1:eb:ea a2) C(c1)");
    }

    [Fact]
    public async Task UndoneAfterItWasSwitchedOff()
    {
        IsOn = true;
        MergeInFieldWorks("A", "B", ("a1", "b1"));
        await SyncTwice();
        IsOn = false;
        await Crdt.UndoMergeEntries(Id("A"));

        (await SyncTwice()).Should().Be("A(a1:ea a2) B(b1:eb) C(c1)");
    }

    /// <summary>Nobody deleted A. It used to be gone on both sides, with everything in it. The same as when it is on</summary>
    [Theory]
    [InlineData("the words", null, "A(a1:ea a2) C(c1)")]
    [InlineData("the words", "b1", "A(a1:ea a2) C(c1)")]
    [InlineData("the words", "n1", "A(a1:ea a2) C(c1)")]
    [InlineData("only the meaning", "b1", "A(a1:ea a2) C(c1)")]
    [InlineData("only the meaning", "n1", "A(a1:ea a2) C(c1)")]
    public async Task MergedIntoAWordThatLiteDeleted(string merged, string? combinedWith, string expected)
    {
        await CreateEntry(FwData, "D");
        await Component(FwData, "D", "A");
        await Sync();
        await Crdt.DeleteEntry(Id("B"));
        await AddSense(FwData, "B", Sense("n1", "en"));
        if (merged == "the words") MergeInFieldWorks("A", "B", combinedWith is null ? [] : [("a1", combinedWith)]);
        else FwData.Do(() => LexSense(combinedWith!).MergeObject(LexSense("a1"), true));

        (await SyncTwice()).Should().Be(expected + " D() D>A");
    }

    /// <summary>One after the other: nobody deleted A or B either</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task MergedAndMergedAgain_IntoAWordThatLiteDeleted(bool combined)
    {
        await Crdt.DeleteEntry(Id("C"));
        MergeInFieldWorks("A", "B", combined ? [("a1", "b1")] : []);
        MergeInFieldWorks("B", "C", combined ? [("b1", "c1")] : []);

        var result = await Fixture.SyncService.Sync(Crdt, FwData, await SavedSnapshot());
        result.CrdtChanges.Should().Be(0);
        (await SyncTwice()).Should().Be("A(a1:ea a2) B(b1:eb)");
    }

    /// <summary>The same while it is on</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task MergedAndMergedAgain_IntoAWordThatLiteDeleted_WhileItIsOn(bool combined)
    {
        IsOn = true;
        await Crdt.DeleteEntry(Id("C"));
        MergeInFieldWorks("A", "B", combined ? [("a1", "b1")] : []);
        MergeInFieldWorks("B", "C", combined ? [("b1", "c1")] : []);

        await using var db = await CrdtServices.GetRequiredService<IDbContextFactory<LcmCrdtDbContext>>().CreateDbContextAsync();
        var before = await StoredChanges();
        var result = await Sync();
        result.CrdtChanges.Should().Be(await StoredChanges() - before, "only what is stored counts");
        (await SyncTwice()).Should().Be("A(a1:ea a2) B(b1:eb)");

        Task<int> StoredChanges() => db.Database.SqlQuery<int>($"SELECT COUNT(*) AS Value FROM ChangeEntities").SingleAsync();
    }

    /// <summary>A word that Lite merged into another isn't deleted: its meanings are still there, so an order from FieldWorks still counts</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ReorderedInAWordThatLiteMerged(bool isOn)
    {
        await AddSense(FwData, "B", Sense("b2"));
        await SyncTwice();
        IsOn = isOn;
        await MergeInLite("B", "C");
        await FwData.MoveSense(Id("B"), Id("b2"), new BetweenPosition(null, Id("b1")), MoveKind.Reorder);
        MergeInFieldWorks("A", "B");

        (await SyncTwice()).Should().Be("C(c1 b2 b1:eb a1:ea a2)");
    }

    /// <summary>What Lite moved out of the word before it deleted it still gets what FieldWorks did to it: an edit, a new picture, a deletion</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task MergedIntoAWordThatLiteDeleted_WhatLiteMovedOutOfItIsStillSynced(bool combined)
    {
        await CreateEntry(FwData, "D", Sense("d1", "ed"), Sense("d2", "ee", "ef"), Sense("d3"));
        await SyncTwice();
        await Crdt.MoveSense(Id("C"), Id("d2"), new BetweenPosition(Id("c1"), null), MoveKind.Reparent);
        await Crdt.MoveSense(Id("C"), Id("d3"), new BetweenPosition(Id("d2"), null), MoveKind.Reparent);
        await Crdt.MoveExampleSentence(Id("C"), Id("c1"), Id("ed"), new BetweenPosition(null, null), MoveKind.Reparent);
        await Crdt.DeleteEntry(Id("D"));
        FwData.Do(() =>
        {
            LexSense("d2").Gloss.SetAnalysisDefaultWritingSystem("edited");
            LexSense("d2").ExamplesOS[1].Delete();
            LexSense("d1").ExamplesOS[0].Example.SetVernacularDefaultWritingSystem("edited");
        });
        await AddPicture(FwData, "d2", "p");
        await FwData.DeleteSense(Id("D"), Id("d3"));
        MergeInFieldWorks("B", "D", combined ? [("b1", "d1")] : []);

        (await SyncTwice()).Should().Be("A(a1:ea a2) B(b1:eb) C(c1:ed d2:ee+p)");
        var senses = (await Entry(Crdt, "C")).Senses;
        senses[1].Gloss["en"].Should().Be("edited");
        senses[0].ExampleSentences[0].Sentence["en"].GetPlainText().Should().Be("edited");
    }

    /// <summary>Links and the order of pictures: nothing is written, and what is linked to a word that is still there stays</summary>
    [Fact]
    public async Task MergedIntoAWordThatLiteDeleted_WithLinksAndPictures()
    {
        await AddPicture(FwData, "b1", "p");
        await AddPicture(FwData, "c1", "q");
        await Component(FwData, "A", "B");
        await SyncTwice();
        await Crdt.DeleteEntry(Id("C"));
        MergeInFieldWorks("B", "C", ("b1", "c1"));
        FwData.Do(() => LexSense("a1").Gloss.SetAnalysisDefaultWritingSystem("edited"));

        var result = await Fixture.SyncService.SyncDryRun(Crdt, FwData, await SavedSnapshot());
        result.CrdtDryRunRecords.Should().HaveCount(1, string.Join("\n", result.CrdtDryRunRecords));
        (await SyncTwice()).Should().Be("A(a1:ea a2) B(b1:eb+p) A>B");
        (await Entry(Crdt, "A")).Senses[0].Gloss["en"].Should().Be("edited");
    }

    [Theory]
    [InlineData(true, "B(a2 a1:ea) C(c1)")]
    [InlineData(false, "A(a1:ea) B(b1:eb) C(c1)")]
    public async Task CombinedWithAMeaningThatLiteDeleted(bool withTheWords, string expected)
    {
        if (withTheWords)
        {
            await Crdt.DeleteSense(Id("B"), Id("b1"));
            MergeInFieldWorks("A", "B", ("a1", "b1"));
        }
        else
        {
            await Crdt.DeleteSense(Id("A"), Id("a2"));
            FwData.Do(() => LexSense("a2").MergeObject(LexSense("a1"), true));
        }

        (await SyncTwice()).Should().Be(expected);
    }

    /// <summary>Lite's own merges are repeated in FieldWorks all the same</summary>
    [Theory]
    [InlineData("A", "B", "B(b1:eb a1:ea a2) C(c1)")]
    [InlineData("B", "A", "A(b1:eb a1:ea a2) C(c1)")]
    public async Task MergedOnBothSides(string source, string into, string expected)
    {
        await MergeInLite(source, into);
        MergeInFieldWorks("A", "B");

        (await SyncTwice()).Should().Be(expected);
    }

    /// <summary>FieldWorks's own merge keeps the form of the merged word, moves and a delete don't</summary>
    [Fact]
    public async Task AMergeMadeInLiteIsRepeatedInFieldWorks()
    {
        await MergeInLite("A", "B");

        (await SyncTwice()).Should().Be("B(b1:eb a1:ea a2) C(c1)");
        Allomorphs(LexEntry("B")).Should().Equal("A");
    }

    /// <summary>The word stays when Lite merged another one into it that FieldWorks didn't know when it merged it</summary>
    [Theory]
    [InlineData(true, "A(a1) B(b1:eb:ea a2)")]
    [InlineData(false, "B(b1:eb:ea a2 c1) C()")]
    public async Task LiteMergedOrMovedSomethingIntoTheSource(bool isMerged, string expected)
    {
        if (isMerged) await MergeInLite("C", "A", ("c1", "a1"));
        else await Crdt.MoveSense(Id("A"), Id("c1"), new(null, null), MoveKind.Reparent);
        MergeInFieldWorks("A", "B", ("a1", "b1"));

        (await SyncTwice()).Should().Be(expected);
    }

    [Fact]
    public async Task UndoOfWhatLiteMergedIntoTheSourceBefore()
    {
        await MergeInLite("C", "A", ("c1", "a1"));
        await SyncTwice();
        MergeInFieldWorks("A", "B", ("a1", "b1"));
        (await SyncTwice()).Should().Be("B(b1:eb:ea a2)");
        await Crdt.UndoMergeEntries(Id("C"));

        (await SyncTwice()).Should().Be("B(b1:eb:ea a2) C(c1)");
    }

    /// <summary>The merge is in the CRDT already, with a comment and a meaning that only Lite has. The delete that the next sync writes doesn't take that along</summary>
    [Fact]
    public async Task SwitchedOffAfterASyncThatDidNotSaveItsSnapshot_KeepsWhatWasMerged()
    {
        var snapshot = await SavedSnapshot();
        await Comment("A", "t1");
        await AddSense(Crdt, "A", Sense("a3", "e3"));
        MergeInFieldWorks("A", "B", ("a1", "b1"));
        IsOn = true;
        await Fixture.SyncService.Sync(Crdt, FwData, snapshot);
        IsOn = false;

        (await SyncTwice()).Should().Be("B(b1:eb:ea a2 a3:e3) C(c1)");
        (await SubjectOf("t1")).Should().Be("B");
        await Crdt.UndoMergeEntries(Id("A"));
        (await SyncTwice()).Should().Be("A(a1:ea a2 a3:e3) B(b1:eb) C(c1)");
        (await SubjectOf("t1")).Should().Be("A");
    }

    private async Task<IChange[]> StoredChanges()
    {
        await using var context = await Fixture.Services.GetRequiredService<IDbContextFactory<LcmCrdtDbContext>>().CreateDbContextAsync();
        return [.. (await context.Set<Commit>().AsNoTracking().Include(c => c.ChangeEntities).ToArrayAsync())
            .OrderBy(c => c.HybridDateTime.DateTime).ThenBy(c => c.HybridDateTime.Counter).ThenBy(c => c.Id)
            .SelectMany(c => c.ChangeEntities.OrderBy(e => e.Index)).Select(e => e.Change)];
    }
}
