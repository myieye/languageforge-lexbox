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
        KilledWhileNoting(FindingKind.ErrorLogged, "FwHeadless.Services.SyncHostedService: JsonException", 3),
        KilledWhileNoting(FindingKind.LostEdit, "LexSense.Gloss" + World.RightAfterMerge, 1),
        KilledWhileNoting(FindingKind.LostEdit, "LexSense.Gloss", 1),
        KilledWhileNoting(FindingKind.Diverged, "LexSense.Gloss", 1),
        new(FindingKind.WrongReport, World.PendingCommitsSubject + " (too few)", KnownFailure.NoIssueFound,
            """
            Someone edits after their app has sent its commits and before SyncRepository.UpdateSyncDate runs, which marks every commit without a date as synced.
            The app then says that nothing is waiting, although Lexbox doesn't have that edit. The next sync does send it.
            """)
        {
            Scenarios = new Dictionary<string, int> { [nameof(FwLiteScenarios.AnEditIsMadeDuringASync_WhenEverythingElseIsSent)] = 1 },
        },
        new(FindingKind.WrongReport, World.PendingCommitsSubject + " (too many)", KnownFailure.NoIssueFound,
            """
            Sending fails after someone else's commits have been received. They get no sync date either, so the app counts them as edits that wait to be sent.
            The next sync that works corrects it.
            """)
        {
            Scenarios = new Dictionary<string, int> { [nameof(FwLiteScenarios.LexboxStoresAnUpload_AndTheAnswerGetsLost)] = 1 },
        },
    ];

    private static KnownFailure KilledWhileNoting(FindingKind kind, string subject, int count) => new(kind, subject, KnownFailure.NoIssueFound,
        """
        The server is killed while ProjectSnapshotService writes the snapshot file, which it does directly in the old one's place.
        Every later merge fails to read the half file, so no edit gets from FwLite to FLEx or back any more.
        """)
    {
        Scenarios = new Dictionary<string, int> { [$"{nameof(FaultScenarios.TheServerIsKilled)} {CrashPoint.HalfNoted}"] = count },
    };
}
