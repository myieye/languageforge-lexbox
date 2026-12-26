using SyncChecks.Checks;
using SyncChecks.Simulator.RandomRuns;

namespace SyncChecks.Simulator;

/// <summary>Open bugs that the simulator runs into, by the name of the test.</summary>
public static class SimulatorKnownFailures
{
    public static IReadOnlyList<KnownFailure> All { get; } =
    [
        new(FindingKind.WrongReport, HeadlessServerTests.RollbackSubject, KnownFailure.NoIssueFound,
            """
            Chorus rolls a Send/Receive back because chorusmerge or FixFwData fails. It says so only in the progress log, and
            LfMergeBridgeResult.RollbackDetected searches Output, which holds only the exception. So SyncWorker returns SendReceiveFailed
            and doesn't block the project, although it means to. Nothing is lost if the tool works the next time.
            """)
        {
            Scenarios = new Dictionary<string, int> { [BrokenTool.MergeTool] = 1, [BrokenTool.RepairTool] = 1 },
        },
        KilledWhileNoting(FindingKind.ErrorLogged, "FwHeadless.Services.SyncHostedService: JsonException", 3),
        KilledWhileNoting(FindingKind.LostEdit, "LexSense.Gloss" + World.RightAfterMerge, 1),
        KilledWhileNoting(FindingKind.LostEdit, "LexSense.Gloss", 1),
        KilledWhileNoting(FindingKind.Diverged, "LexSense.Gloss", 1),
        .. FoundByRandomPlans,
        EmptyAfterMerge(World.RightAfterMerge, AllOfThem),
        EmptyAfterMerge("", AllOfThem),
        // Before the server has sent its own merge, there is only that of the FLEx user
        EmptyAfterMerge(World.BeforeMerge, KilledMergeScenarios.Killed(sent: false).Concat(KilledMergeScenarios.KilledInSendReceive()), 1),
        EmptyAfterMerge(World.AfterCrash, KilledMergeScenarios.Killed(sent: false), 1),
        EmptyAfterMerge(World.AfterCrash, KilledMergeScenarios.Killed(sent: true)),
        EmptyAfterMerge(World.AfterFailedMerge, KilledMergeScenarios.KilledInSendReceive(afterAFailedOne: true), 1),
        new(FindingKind.EqualOrder, "LexEntry.(order)", KnownFailure.NoIssueFound,
            """
            An FwLite user moves the last sense to the top, and a FLEx user adds one at the end at the same time. Sync puts the new sense after the one that used to be last,
            and OrderPicker gives it that one's position plus 1, which another sense already has. So chance decides whether it ends up before or behind that one, but on every device alike.
            """)
        {
            Scenarios = new Dictionary<string, int> { [nameof(MergeScenarios.ThreePeopleChangeTheSameLists)] = 1 },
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

    private static IEnumerable<string> AllOfThem =>
    [
        nameof(WordMergeScenarios.MergedInFwLite_WhileOthersEditBoth),
        nameof(WordMergeScenarios.MergedInFlex_WhileOthersEditBoth),
        nameof(WordMergeScenarios.MergedInFwLite_AndMovedOn),
        .. KilledMergeScenarios.Killed(sent: false),
        .. KilledMergeScenarios.Killed(sent: true),
        .. KilledMergeScenarios.KilledInSendReceive(),
    ];

    private static KnownFailure EmptyAfterMerge(string when, IEnumerable<string> scenarios, int count = 2) => new(FindingKind.Damaged, "LexEntry.(custom field) (EmptyVsMissing)" + when, KnownFailure.NoIssueFound,
        """
        FieldWorks' own merge of two entries reads every custom field of both, and liblcm then writes an empty element for each one that can have several languages and has no text.
        Sync uses that merge, so it does the same as FLEx. No text is changed or lost.
        """)
    {
        Scenarios = scenarios.ToDictionary(scenario => scenario, _ => count),
    };

    // A random plan is here with its seed, as long as it runs into one of these before anything else. The list changes whenever PlanGenerator does.
    private static KnownFailure[] FoundByRandomPlans =>
    [
        new(FindingKind.WrongOrder, "LexSense.(order)" + PlanRun.JustPlaced, KnownFailure.NoIssueFound,
            """
            Two people add a sense to the same entry at the same time, and both senses get the same position. Whoever then puts another sense between them finds it
            behind both, because OrderPicker has no number between two equal ones and takes the next higher one. Example sentences do the same.
            """)
        {
            Scenarios = new Dictionary<string, int> { [nameof(PlanScenarios.AnItemIsPutBetweenTwoThatWereAddedAtTheSameTime)] = 1 },
        },
        new(FindingKind.ErrorLogged, "LinqToDB.Data.DataConnection", KnownFailure.NoIssueFound,
            """
            An entry is a component of another, and one of the links has no headword, because its entry has no lexeme form. LinqToDB logs "Mapper has switched to slow mode",
            because it can't read a text as bytes. Probably it chose how to read the column by a row where it was null. What it then reads is right.
            """)
        {
            Scenarios = new Dictionary<string, int> { [nameof(PlanScenarios.AnEntryWithoutALexemeForm_IsPartOfAnother)] = 2 },
        },
    ];

    private static string RandomPlan(int seed) => $"{nameof(RandomFwLiteTests.ARandomPlan_LosesNothing)} {seed}";
}
