using LexCore.Sync;
using MiniLcm;
using SyncChecks.Projects;
using SyncChecks.RawFwData;

namespace SyncChecks.Checks;

/// <summary>What one sync did, read from what it left behind rather than from what it reports.</summary>
/// <param name="FlexBefore">The FLEx project's files before the sync</param>
/// <param name="FlexAfter">The same files after it. The same object if no file changed.</param>
/// <param name="FlexRead">The FLEx project after the sync, as the MiniLcm API reads it</param>
/// <param name="FwLiteRead">The FwLite project after the sync</param>
/// <param name="StoredChanges">The changes added to the FwLite project's history, by type</param>
/// <param name="Findings">Problems that are wrong in any sync</param>
public record SyncStepResult(
    RawProject FlexBefore,
    RawProject FlexAfter,
    ProjectSnapshot FlexRead,
    ProjectSnapshot FwLiteRead,
    IReadOnlyDictionary<string, int> StoredChanges,
    IReadOnlyList<Finding> Findings)
{
    public bool ChangedFlex => !ReferenceEquals(FlexBefore, FlexAfter);
}

/// <summary>
/// Syncs in the order FwHeadless does: open the FLEx project, read the last synced state from its file, sync, save the new state, close.
/// It leaves out Send/Receive, the sync with the Lexbox server and media files.
/// </summary>
public static class SyncStep
{
    public const string ReportedButMadeNone = "reported changes, made none";

    /// <param name="flex">Must be closed, so that its files are complete</param>
    /// <param name="beforeSavingState">Something that happens in FwLite after the sync. Then the state is saved only after it, as FwHeadless did before it merged in a copy.</param>
    public static async Task<SyncStepResult> Run(FwLiteProject fwLite, FlexProject flex, Func<Task>? beforeSavingState = null)
    {
        var findings = new List<Finding>();
        var flexBefore = flex.ReadFiles();
        var storedBefore = await fwLite.CountStoredChanges();

        SyncResult reported;
        IReadOnlyDictionary<string, int> storedAfter;
        ProjectSnapshot flexInMemory;
        ProjectSnapshot fwLiteRead;
        using (var flexApi = flex.Open())
        {
            reported = await fwLite.Sync(flexApi, savesState: beforeSavingState is null);
            storedAfter = await fwLite.CountStoredChanges();
            if (beforeSavingState is not null)
            {
                await beforeSavingState();
                await fwLite.SaveSyncedState(flex);
            }
            fwLiteRead = await fwLite.Read();
            var savedState = await fwLite.ReadSyncedState(flex);
            // FwLite's data doesn't have the lexeme forms. They are FLEx's.
            findings.AddRange(SnapshotComparison.Compare(FindingKind.SyncedStateNotRestored, fwLiteRead with { LexemeForms = savedState.LexemeForms }, savedState));
            if (beforeSavingState is null && savedState.LexemeForms?.Current.OrderBy(f => f.Key).SequenceEqual(flexApi.GetLexemeFormIds().OrderBy(f => f.Key)) != true)
                findings.Add(new(FindingKind.SyncedStateNotRestored, "LexemeForms of FLEx"));
            flexInMemory = await flexApi.TakeProjectSnapshot();
        }
        // FwHeadless doesn't wait: its Send/Receive can start while liblcm is still writing. The simulator has to cover that.
        await flex.CloseAndWaitUntilWritten();
        var flexAfter = flex.ReadFiles();

        var changedFlex = !ReferenceEquals(flexBefore, flexAfter);
        if (changedFlex)
        {
            // liblcm only prints a failed save, and until the project is closed it reads as if it had worked
            using (var reopened = flex.Open())
                findings.AddRange(SnapshotComparison.Compare(FindingKind.LostOnSave, flexInMemory, await reopened.TakeProjectSnapshot()));
            await flex.CloseAndWaitUntilWritten();
        }

        var stored = storedAfter
            .Select(s => (Type: s.Key, Count: s.Value - storedBefore.GetValueOrDefault(s.Key)))
            .Where(s => s.Count > 0)
            .ToDictionary(s => s.Type, s => s.Count);

        AddCountMismatch("FwLite", reported.CrdtChanges, stored.Count > 0);
        AddCountMismatch("FLEx", reported.FwdataChanges, changedFlex);
        findings.AddRange(fwLite.TakeLoggedErrors());
        return new(flexBefore, flexAfter, flexInMemory, fwLiteRead, stored, findings);

        void AddCountMismatch(string side, int reportedCount, bool changed)
        {
            if (reportedCount > 0 && !changed) findings.Add(new(FindingKind.CountMismatch, $"{side} ({ReportedButMadeNone})"));
            if (reportedCount == 0 && changed) findings.Add(new(FindingKind.CountMismatch, $"{side} (made changes, reported none)"));
        }
    }
}
