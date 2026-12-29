using MiniLcm;
using MiniLcm.Models;
using SyncChecks.Checks;
using SyncChecks.GeneratedProjects;
using SyncChecks.Projects;
using SyncChecks.RawFwData;
using Xunit.Abstractions;

namespace SyncChecks.Footprint;

/// <summary>An edit in FwLite has to reach FLEx, whatever happens around the sync.</summary>
public class InterruptedSyncTests(ITestOutputHelper output) : FootprintTests(output)
{
    private const string Entry = "translations";
    private static readonly HashSet<string> NoChosenIds = [];

    /// <summary>Saving the synced state takes it for something FLEx already has.</summary>
    [Fact]
    public async Task EditBetweenTheSyncAndSavingItsState()
    {
        await using var workspace = new Workspace();
        var (fwLite, flex) = await SyncedProject.Untidy.CopyTo(workspace);
        var before = flex.ReadFiles();

        var first = await SyncStep.Run(fwLite, flex, beforeSavingState: () => EditGloss(fwLite, before));
        var second = await SyncStep.Run(fwLite, flex);

        AssertOnlyKnownFailures(Finding.Sum([.. first.Findings, .. second.Findings, .. await FindLostEdit(fwLite, before, second.FlexAfter)]),
            nameof(EditBetweenTheSyncAndSavingItsState));
    }

    /// <summary>FwHeadless puts the old FLEx files back when Send/Receive fails, and keeps the old synced state (#2052).</summary>
    [Fact]
    public async Task SendReceiveRolledBack()
    {
        await using var workspace = new Workspace();
        await using var backup = new Workspace();
        var (fwLite, flex) = await SyncedProject.Untidy.CopyTo(workspace);
        var before = flex.ReadFiles();
        await EditGloss(fwLite, before);

        var rolledBack = backup.AddCopy(flex);
        var first = await SyncStep.Run(fwLite, flex);
        first.ChangedFlex.Should().BeTrue();
        var second = await SyncStep.Run(fwLite, rolledBack);

        AssertOnlyKnownFailures(Finding.Sum([.. first.Findings, .. second.Findings, .. await FindLostEdit(fwLite, before, second.FlexAfter)]),
            nameof(SendReceiveRolledBack));
    }

    /// <summary>FwLite has FLEx's details by then, but FLEx is back at the old ones</summary>
    [Theory]
    [InlineData(WritingSystemType.Vernacular)]
    [InlineData(WritingSystemType.Analysis)]
    public async Task SendReceiveRolledBack_AfterAWritingSystemInBothListsChanged(WritingSystemType edited)
    {
        await using var workspace = new Workspace();
        await using var backup = new Workspace();
        var (fwLite, flex) = await SyncedProject.Untidy.CopyTo(workspace);
        await fwLite.UserApi.UpdateWritingSystem(UntidyProject.InBothLists, edited, new UpdateObjectInput<WritingSystem>().Set(ws => ws.Abbreviation, "edited"));

        var rolledBack = backup.AddCopy(flex);
        var first = await SyncStep.Run(fwLite, flex);
        first.ChangedFlex.Should().BeTrue();
        var second = await SyncStep.Run(fwLite, rolledBack);
        var third = await SyncStep.Run(fwLite, rolledBack);

        Finding.Sum([.. first.Findings, .. second.Findings, .. third.Findings]).Should().BeEmpty();
        second.ChangedFlex.Should().BeTrue();
        third.StoredChanges.Should().BeEmpty();
        third.ChangedFlex.Should().BeFalse();
        var writingSystems = (await fwLite.Read()).WritingSystems;
        writingSystems.Vernacular.Concat(writingSystems.Analysis).Where(ws => ws.WsId == UntidyProject.InBothLists).Select(ws => ws.Abbreviation)
            .Should().Equal("edited", "edited");
    }

    private static Task EditGloss(FwLiteProject fwLite, RawProject files) =>
        fwLite.UserApi.EditEntry(files.Entry(Entry), e => e.Senses[0].Gloss["en"] = "edited");

    private static async Task<IReadOnlyList<Finding>> FindLostEdit(FwLiteProject fwLite, RawProject before, RawProject after)
    {
        var findings = new List<Finding>();
        var sense = before.Senses(before.Entry(Entry))[0];
        var expected = new ObjectChange(sense.Id, "LexSense.Gloss[en]", "edited");
        var changes = RawChanges.Between(before, after, NoChosenIds);
        if (!changes.Contains(expected)) findings.Add(new(FindingKind.NotApplied, "LexSense.Gloss"));
        findings.AddRange(changes.Where(c => c != expected).Select(c => new Finding(FindingKind.Damaged, c.SubjectWithoutWritingSystem)));
        if ((await fwLite.Read()).Entries.SelectMany(e => e.Senses).Single(s => s.Id == sense.Guid).Gloss["en"] != "edited")
            findings.Add(new(FindingKind.Damaged, "FwLite Sense.Gloss"));
        return findings;
    }
}
