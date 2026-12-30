using FwLiteProjectSync.Tests.Fixtures;
using LcmCrdt;
using LcmCrdt.Changes.Merging;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using MiniLcm.Models;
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

    private async Task<IChange[]> StoredChanges()
    {
        await using var context = await Fixture.Services.GetRequiredService<IDbContextFactory<LcmCrdtDbContext>>().CreateDbContextAsync();
        return [.. (await context.Set<Commit>().AsNoTracking().Include(c => c.ChangeEntities).ToArrayAsync())
            .OrderBy(c => c.HybridDateTime.DateTime).ThenBy(c => c.HybridDateTime.Counter).ThenBy(c => c.Id)
            .SelectMany(c => c.ChangeEntities.OrderBy(e => e.Index)).Select(e => e.Change)];
    }
}
