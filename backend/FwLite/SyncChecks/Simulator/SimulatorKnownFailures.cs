using SyncChecks.Checks;

namespace SyncChecks.Simulator;

/// <summary>Open bugs that the simulator runs into, by the name of the test.</summary>
public static class SimulatorKnownFailures
{
    public static IReadOnlyList<KnownFailure> All { get; } =
    [
        new(FindingKind.Diverged, "LexSense.Gloss", KnownFailure.NoIssueFound,
            """
            A commit's time has tenths of microseconds on the author's device, and Lexbox cuts them off. Someone else whose clock is behind
            sees the edit and corrects it. Their commit gets the time they received, plus a counter. That is later for everyone except the first
            author, who keeps their own old value for good, although both sides say that they are synced.
            """)
        {
            Scenarios = new Dictionary<string, int> { [nameof(FwLiteUserTests.AnEditMadeAfterSeeingTheOther_DoesNotReachItsAuthor_KnownFailure)] = 1 },
        },
        new(FindingKind.WrongReport, HeadlessServerTests.RollbackSubject, KnownFailure.NoIssueFound,
            """
            Chorus rolls a Send/Receive back because chorusmerge or FixFwData fails. It says so only in the progress log, and
            LfMergeBridgeResult.RollbackDetected searches Output, which holds only the exception. So SyncWorker returns SendReceiveFailed
            and doesn't block the project, although it means to. Nothing is lost if the tool works the next time.
            """)
        {
            Scenarios = new Dictionary<string, int> { [BrokenTool.MergeTool] = 1, [BrokenTool.RepairTool] = 1 },
        },
        new(FindingKind.Stuck, "LexSense.(owner)", KnownFailure.NoIssueFound,
            """
            An FwLite user and a FLEx user move the same sense to different entries, and FwHeadless has to merge that. FLEx Bridge then
            builds a message with L10NSharp, which throws because FwHeadless never sets up a LocalizationManager. FLEx does, so it can
            merge this. Every later merge fails the same way, so no edit gets from FwLite to FLEx or back any more.
            """)
        {
            Scenarios = new Dictionary<string, int> { [nameof(HeadlessServerTests.BothMoveTheSameSense_AndTheServerMerges)] = 1 },
        },
        LostPartOfSpeech(FindingKind.LostEdit, World.RightAfterMerge),
        LostPartOfSpeech(FindingKind.LostEdit, ""),
        LostPartOfSpeech(FindingKind.Diverged, ""),
    ];

    private static KnownFailure LostPartOfSpeech(FindingKind kind, string when) => new(kind, "LexSense.PartOfSpeech" + when, KnownFailure.NoIssueFound,
        """
        SenseSync.Sync doesn't count a change of only the part of speech. SyncWorker takes 0 changes to mean that there is nothing to send,
        and later merges don't notice either, because they count commits. So the edit stays in the server's own FLEx project
        until another edit in FwLite makes the server send. FLEx users don't get it, and nobody is told.
        """)
    {
        Scenarios = new Dictionary<string, int> { [nameof(MergeScenarios.OnlyAPartOfSpeechChangesInFwLite)] = 1 },
    };
}
