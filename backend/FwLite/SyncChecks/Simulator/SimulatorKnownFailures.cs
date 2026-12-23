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
        new(FindingKind.WrongReport, "SyncJobResult.Error", KnownFailure.NoIssueFound,
            """
            The Mercurial hub can't be reached for the Send/Receive after the sync. Chorus commits and goes on without the hub, and LfMergeBridgeResult.Success
            is true. So the merge reports success although nothing got to FLEx users. The next merge sends it, because the commit is still waiting.
            """)
        {
            Scenarios = new Dictionary<string, int> { [nameof(FaultScenarios.TheHubIsUnreachableAfterTheSync_AndIsBackTheNextTime)] = 1 },
        },
        LateEdit(FindingKind.LostEdit, World.RightAfterMerge),
        LateEdit(FindingKind.LostEdit, ""),
        .. LostInCrash,
        KilledWhileNoting(FindingKind.ErrorLogged, "FwHeadless.Services.SyncHostedService: JsonException", 3),
        KilledWhileNoting(FindingKind.LostEdit, "LexSense.Gloss" + World.RightAfterMerge, 1),
        KilledWhileNoting(FindingKind.LostEdit, "LexSense.Gloss", 1),
        KilledWhileNoting(FindingKind.Diverged, "LexSense.Gloss", 1),
        LostPartOfSpeech(FindingKind.LostEdit, World.RightAfterMerge),
        LostPartOfSpeech(FindingKind.LostEdit, ""),
        LostPartOfSpeech(FindingKind.Diverged, ""),
    ];

    private static KnownFailure LateEdit(FindingKind kind, string when) => new(kind, "LexSense.Gloss" + when, KnownFailure.NoIssueFound,
        """
        An FwLite edit reaches the server's project after the sync and before RegenerateProjectSnapshot, which saves the state that both sides are said to have.
        The route sync-harmony can do that, because it doesn't wait for a running merge. The next merge finds the edit in the snapshot and not in FLEx,
        takes that for an edit in FLEx, and undoes it in FwLite as well. The edit is gone everywhere.
        """)
    {
        Scenarios = new Dictionary<string, int> { [nameof(FaultScenarios.AnFwLiteEditArrives_BeforeTheServerNotesWhatIsSynced)] = 1 },
    };

    private static KnownFailure KilledWhileNoting(FindingKind kind, string subject, int count) => new(kind, subject, KnownFailure.NoIssueFound,
        """
        The server is killed while ProjectSnapshotService writes the snapshot file, which it does directly in the old one's place.
        Every later merge fails to read the half file, so no edit gets from FwLite to FLEx or back any more.
        """)
    {
        Scenarios = new Dictionary<string, int> { [$"{nameof(FaultScenarios.TheServerIsKilled)} {CrashPoint.HalfNoted}"] = count },
    };

    private const string KilledBeforeSending =
        """
        The server is killed after it has saved the FwLite edits in its FLEx project and before it sends them. The next merge finds them in both projects,
        so FwdataChanges is 0 and it sends nothing. It counts commits that wait, and nothing has been committed. The edits stay on the server until another
        edit in FwLite makes it send. Until then FLEx users don't get them, and the merge reports success.
        """;

    private static KnownFailure[] LostInCrash => [.. new[]
    {
        (FindingKind.LostEdit, "LexSense.Gloss", 1), (FindingKind.CameBack, "LexEntry", 1), (FindingKind.CameBack, "LexSense", 3), (FindingKind.LostEdit, "LexSense", 1),
    }.Select(finding => new KnownFailure(finding.Item1, finding.Item2 + World.RightAfterMerge, KnownFailure.NoIssueFound, KilledBeforeSending)
    {
        Scenarios = new Dictionary<string, int> { [$"{nameof(FaultScenarios.TheServerIsKilled)} {CrashPoint.Synced}"] = finding.Item3 },
    })];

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
