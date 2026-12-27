using FwLiteProjectSync.Tests.Fixtures;
using LcmCrdt;
using Microsoft.Extensions.DependencyInjection;
using MiniLcm.Models;

namespace FwLiteProjectSync.Tests;

/// <summary>A deleted word is restored after something it had to do with was merged, or after the merge was undone</summary>
[Trait("Category", "Integration")]
public class MergeRestoreTests(SyncFixture fixture) : MergeSyncTestsBase(fixture)
{
    public override async Task InitializeAsync()
    {
        await base.InitializeAsync();
        await CreateEntry(FwData, "A", Sense("a1", "ea"), Sense("a2"));
        await CreateEntry(FwData, "B", Sense("b1", "eb"));
        await CreateEntry(FwData, "C", Sense("c1"));
        await CreateEntry(FwData, "D", Sense("d1"));
        await AddPicture(FwData, "a1", "pa");
        await AddPicture(FwData, "b1", "pb");
    }

    private async Task<LeftOutPart[]> Restore(string name) =>
        (await Fixture.Services.GetRequiredService<EntryRestoreService>().RestoreEntry(Id(name))).LeftOut;

    [Theory]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(false, false)]
    public async Task TheRemainingWordWasDeleted_ThenBothAreRestored(bool mergedFirst, bool syncEachTime)
    {
        await Import();
        await MergeInLite("A", "B", ("a1", "b1"));
        if (syncEachTime) await SyncTwice();
        await Crdt.DeleteEntry(Id("B"));
        if (syncEachTime) await SyncTwice();

        await Restore(mergedFirst ? "A" : "B");
        if (syncEachTime) await SyncTwice();
        await Restore(mergedFirst ? "B" : "A");

        (await SyncTwice()).Should().Be(mergedFirst
            // Known limit: the undo doesn't reach what was deleted with B
            ? "A(a1+pa) B(b1:eb:ea+pb a2) C(c1) D(d1)"
            : "A(a1:ea+pa a2) B(b1:eb+pb) C(c1) D(d1)");
    }

    /// <summary>C and A were linked. C is deleted, then A is merged into B</summary>
    [Theory]
    [InlineData("C>A", false, "C>B")]
    [InlineData("C>A", true, "C>B")]
    [InlineData("C>a1", false, "C>a1")]
    [InlineData("C>a1", true, "C>b1")]
    [InlineData("A>C", true, "B>C")]
    [InlineData("A>c1", true, "B>c1")]
    [InlineData("C~A", true, "C~B")]
    [InlineData("C~a1", false, "C~a1")]
    [InlineData("C~a1", true, "C~b1")]
    [InlineData("A~C", true, "B~C")]
    [InlineData("A~c1", true, "B~c1")]
    public async Task ThePartnerOfALinkWasMerged(string link, bool combined, string expected)
    {
        await Link(link);
        await Import();
        await Crdt.DeleteEntry(Id("C"));
        await SyncTwice();
        await MergeInLite("A", "B", combined ? [("a1", "b1")] : []);
        await SyncTwice();

        (await Restore("C")).Should().BeEmpty();

        (await SyncTwice()).Should().EndWith("C(c1) D(d1) " + expected);
    }

    [Theory]
    [InlineData("the other word has the same link", "C>B", 0)]
    [InlineData("merged once more", "C>D", 0)]
    [InlineData("merged in FieldWorks", "C>B", 0)]
    [InlineData("the other word is deleted", "", 1)]
    [InlineData("the merge is undone first", "C>A", 0)]
    [InlineData("the merge is undone later", "C>B", 0)]
    [InlineData("the link would close a loop", "B>D D>C or B>D C>B", 0)]
    public async Task ThePartnerOfALinkWasMerged_And(string what, string expected, int leftOut)
    {
        await Link("C>A");
        if (what == "the other word has the same link") await Link("C>B");
        if (what == "the link would close a loop")
        {
            await Link("D>C");
            await Link("B>D");
        }
        await Import();
        await Crdt.DeleteEntry(Id("C"));
        await SyncTwice();
        if (what == "merged in FieldWorks") MergeInFieldWorks("A", "B");
        else await MergeInLite("A", "B");
        await SyncTwice();
        if (what == "merged once more") await MergeInLite("B", "D");
        if (what == "the other word is deleted") await Crdt.DeleteEntry(Id("B"));
        if (what == "the merge is undone first") await Restore("A");

        (await Restore("C")).Should().HaveCount(leftOut);
        if (what == "the merge is undone later") await Restore("A");

        var shown = await SyncTwice();
        shown[(shown.LastIndexOf(')') + 1)..].Trim().Should().BeOneOf(expected.Split(" or "), "of two links that close a loop, the first one that is added stays");
    }

    private async Task Link(string link)
    {
        var (from, to) = (link[..1], link[2..]);
        var (toWord, sense) = char.IsUpper(to[0]) ? (to, null) : (to[..1].ToUpperInvariant(), to);
        if (link[1] == '>') await Component(FwData, from, toWord, sense);
        else await VariantLink(FwData, from, toWord, sense);
    }
}
