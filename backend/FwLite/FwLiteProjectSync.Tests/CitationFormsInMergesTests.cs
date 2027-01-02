using FluentAssertions.Execution;
using FwLiteProjectSync.Tests.Fixtures;
using MiniLcm;
using MiniLcm.Models;

namespace FwLiteProjectSync.Tests;

/// <summary>
/// One side merges A into B, and on the other one somebody types a citation form in A. It goes along, as between devices and in a merge of FieldWorks,
/// and both sides list the word under the same headword.
/// </summary>
[Trait("Category", "Integration")]
public class CitationFormsInMergesTests(ExtraWritingSystemsSyncFixture fixture) : MergeSyncTestsBase(fixture), IClassFixture<ExtraWritingSystemsSyncFixture>
{
    public override async Task InitializeAsync()
    {
        await base.InitializeAsync();
        await CreateEntry(FwData, "A", Sense("a1", "ea"));
        await CreateEntry(FwData, "B", Sense("b1"));
        await Import();
    }

    /// <param name="ws">in which it is typed. B's own one is English</param>
    [Theory]
    [MemberData(nameof(Cases))]
    public async Task TypedInTheMergedWord_GoesAlong(bool mergedInLite, bool repeatInCrdt, bool typedFirst, string ws, string old, string own)
    {
        Fixture.SyncConfig.RepeatFieldWorksMergesInCrdt = repeatInCrdt;
        if (old != "") await Edit(FwData, "A", e => e.CitationForm[ws] = old);
        if (own != "") await Edit(FwData, "B", e => e.CitationForm["en"] = own);
        await Sync();

        if (typedFirst) await Type();
        if (mergedInLite) await MergeInLite("A", "B", ("a1", "b1"));
        else MergeInFieldWorks("A", "B", ("a1", "b1"));
        if (!typedFirst) await Type();
        (await SyncTwice()).Should().Be("B(b1:ea)");

        // FieldWorks had joined the old one with a space
        var joined = old != "" && !mergedInLite ? "own typed" : "own; typed";
        await ShouldBe(ws == "en" ? own == "" ? "typed" : joined : own, ws == "fr" ? "typed" : "");

        Task Type() => Edit(mergedInLite ? FwData : Crdt, "A", e => e.CitationForm[ws] = "typed");
    }

    public static TheoryData<bool, bool, bool, string, string, string> Cases()
    {
        TheoryData<bool, bool, bool, string, string, string> cases = [];
        foreach (var (mergedInLite, repeatInCrdt) in new[] { (true, false), (true, true), (false, false), (false, true) })
        foreach (var typedFirst in new[] { true, false })
        foreach (var ws in new[] { "en", "fr" })
        foreach (var old in new[] { "", "old" })
        foreach (var own in new[] { "", "own" })
            cases.Add(mergedInLite, repeatInCrdt, typedFirst, ws, old, own);
        return cases;
    }

    /// <summary>Who merged in Lite chose what the word is called, so only what is typed since then is added to that</summary>
    [Theory]
    [InlineData("")]
    [InlineData("own")]
    public async Task NotTypedSince_StaysAsItWasChosen(string own)
    {
        await Edit(FwData, "A", e => e.CitationForm["en"] = "old");
        if (own != "") await Edit(FwData, "B", e => e.CitationForm["en"] = own);
        await Sync();
        await MergeInLite("A", "B", ("a1", "b1"));
        await Edit(FwData, "A", e => e.Note["en"] = new RichString("typed", "en"));

        await SyncTwice();

        await ShouldBe(own, "");
    }

    /// <summary>The merge of FieldWorks gives B the one of A, and in Lite somebody types B's first one</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task TheFirstOneOfTheOtherWord_IsKept(bool repeatInCrdt)
    {
        Fixture.SyncConfig.RepeatFieldWorksMergesInCrdt = repeatInCrdt;
        await Edit(FwData, "A", e => e.CitationForm["en"] = "old");
        await Sync();
        await Edit(Crdt, "B", e => e.CitationForm["en"] = "typed");
        MergeInFieldWorks("A", "B", ("a1", "b1"));

        await SyncTwice();

        await ShouldBe("typed; old", "");
    }

    private async Task ShouldBe(string english, string french)
    {
        var (inFieldWorks, inLite) = (await Entry(FwData, "B"), await Entry(Crdt, "B"));
        using var _ = new AssertionScope();
        foreach (var entry in new[] { inFieldWorks, inLite })
        {
            (entry.CitationForm["en"] ?? "").Should().Be(english);
            (entry.CitationForm["fr"] ?? "").Should().Be(french);
            entry.LexemeForm["en"].Should().Be("B");
        }
        inLite.Headword().Should().Be(inFieldWorks.Headword()).And.Be(english != "" ? english : french != "" ? inLite.Headword() : "B");
        LexEntry("B").HeadWord.Text.Should().Be(english != "" ? english : "B");
    }
}
