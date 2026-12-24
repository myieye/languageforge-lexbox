using SyncChecks.Checks;

namespace SyncChecks.Simulator.RandomRuns;

/// <summary>Plans that random runs found and shortened, each for one bug. When one no longer fails, its bug is fixed: take it off the list of known failures.</summary>
public class PlanScenarios
{
    [Fact]
    public Task ASenseMovesOut_BeforeItsOldEntryIsDeleted_AndBothArriveTogether() => Play(nameof(ASenseMovesOut_BeforeItsOldEntryIsDeleted_AndBothArriveTogether),
        """
        a joins
        b joins
        a moves s1 to e3
        a deletes e1
        a syncs
        b syncs
        """);

    [Fact]
    public Task ASenseMovesOut_AndSomeoneHasAlreadyDeletedItsOldEntry() => Play(nameof(ASenseMovesOut_AndSomeoneHasAlreadyDeletedItsOldEntry),
        """
        a joins
        b joins
        a moves s1 to e3
        b deletes e1
        a syncs
        b syncs
        """);

    [Fact]
    public Task ADeleteInTheSameMillisecondAsASentEdit() => Play(nameof(ADeleteInTheSameMillisecondAsASentEdit),
        """
        a joins
        b joins
        time stands still
        a edits Gloss of s6
        a syncs
        a deletes e1
        time goes on
        a edits Gloss of s5
        a syncs
        b syncs
        """);

    /// <summary>The same with nothing unusual but a clock that is a few seconds behind, until it is corrected or catches up.</summary>
    [Fact]
    public Task SomeoneWhoseClockIsSlightlyBehind_AddsAnEntry() => Play(nameof(SomeoneWhoseClockIsSlightlyBehind_AddsAnEntry),
        """
        a joins
        b joins, 5 s behind
        a edits Gloss of s1
        a syncs
        b syncs
        b edits Gloss of s2
        b syncs
        b adds e4
        b sets the clock right
        b edits Gloss of s3
        b syncs
        """);

    [Fact]
    public Task AnEditAfterABackgroundSync_WithASlowClock() => Play(nameof(AnEditAfterABackgroundSync_WithASlowClock),
        """
        a joins
        b joins, 3600 s behind
        a edits Gloss of s1
        a syncs
        b syncs in the background
        b edits Gloss of s1
        """);

    [Fact]
    public Task AnEditOfANewSenseAfterABackgroundSync_WithASlowClock() => Play(nameof(AnEditOfANewSenseAfterABackgroundSync_WithASlowClock),
        """
        a joins
        b joins, 3600 s behind
        a adds s7 to e1
        a syncs
        b syncs in the background
        b edits Gloss of s7
        """);

    [Fact]
    public Task AnItemIsPutBetweenTwoThatWereAddedAtTheSameTime() => Play(nameof(AnItemIsPutBetweenTwoThatWereAddedAtTheSameTime),
        """
        a joins
        b joins
        a adds s7 to e1
        b adds s8 to e1
        a syncs
        b syncs
        b moves s1 to e1 before s8
        """);

    [Fact]
    public Task AnEntryWithoutALexemeForm_IsPartOfAnother() => Play(nameof(AnEntryWithoutALexemeForm_IsPartOfAnother),
        """
        a joins
        b joins
        a clears LexemeForm of e2
        b links e3 to e2
        a links e2 to e1
        a syncs
        b syncs
        """);

    /// <summary>The app sends the whole entry when the user saves. Not a bug so far, but random plans rarely open an entry that somebody else has just edited.</summary>
    [Fact]
    public Task SomeoneSavesAnEntry_ThatWasEditedAndDeletedFromWhileTheyHadItOpen() => Play(nameof(SomeoneSavesAnEntry_ThatWasEditedAndDeletedFromWhileTheyHadItOpen),
        """
        a joins
        b joins
        a edits CitationForm of e1
        a edits Gloss-pt of s1
        a adds s7 to e1
        a deletes s2
        a moves x1 to s3
        a syncs
        b edits Gloss of s1, opened before a sync
        b syncs
        a syncs
        """);

    // The next two work. They are here for the exam, because which seeds would find these bugs changes whenever the generator does.

    [Fact]
    public Task EditsInOneMoment_KeepTheirOrder() => Play(nameof(EditsInOneMoment_KeepTheirOrder),
        """
        a joins
        b joins
        time stands still
        a edits Gloss of s1
        a edits Gloss of s1
        a edits Gloss of s1
        a edits Gloss of s1
        a edits Gloss of s1
        a edits Gloss of s1
        a edits Gloss of s1
        a edits Gloss of s1
        a syncs
        b syncs
        """);

    [Fact]
    public Task ASenseMovesIn_AfterSomeoneHasDeletedTheEntry() => Play(nameof(ASenseMovesIn_AfterSomeoneHasDeletedTheEntry),
        """
        a joins
        b joins
        b deletes e3
        a moves s1 to e3
        a syncs
        b syncs
        a syncs
        """);

    private static async Task Play(string scenario, string plan)
    {
        var steps = plan.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        var result = await PlanRun.Play(steps);
        steps.Should().StartWith(result.Steps, "every step has to be possible");
        Verdict.AssertOnlyKnownFailures(scenario, result.Findings, SimulatorKnownFailures.All);
    }
}
