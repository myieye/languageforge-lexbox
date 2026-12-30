using SyncChecks.Checks;
using SyncChecks.Projects;
using SyncChecks.RawFwData;

namespace SyncChecks.Replay;

/// <param name="Applied">Changes that reached FLEx, by class and property</param>
/// <param name="LeftBehind">Changes FwLite doesn't support yet and left alone, by class and property</param>
/// <param name="Details">Which objects in FLEx the findings are about</param>
public record ReplayResult(
    IReadOnlyList<Finding> Findings,
    IReadOnlyDictionary<string, int> Applied,
    IReadOnlyDictionary<string, int> LeftBehind,
    IReadOnlyList<string> Details);

/// <summary>
/// Syncs what FLEx users changed between two neighbouring commits, in both directions, and compares the results with what FLEx made of it.
/// </summary>
public static class ReplayScenario
{
    public static async Task<ReplayResult> Run(ProjectHistory history, RevisionPair pair)
    {
        await using var workspace = new Workspace();
        var before = await workspace.AddFlexProject("before", project => history.CheckOut(pair.Before, project));
        var after = await workspace.AddFlexProject("after", project => history.CheckOut(pair.After, project));
        var findings = new List<Finding>();
        if (!RawComparison.HasSupportedChange(before.ReadFiles(), after.ReadFiles()))
            findings.Add(new(FindingKind.NothingToActOn, "No change that FwLite supports"));

        var step = "Import";
        try
        {
            var freshImport = await workspace.Import(after, "fresh");
            var fwLite = await workspace.Import(before, "replayed");
            // The commit after it is the same FLEx project later on, so it was last synced in the same state
            await fwLite.SaveSyncedState(after);

            step = "Forward";
            var forward = await SyncStep.Run(fwLite, after);
            findings.AddRange(forward.Findings);
            findings.AddRange(SnapshotComparison.Compare(FindingKind.DiffersFromImport, await freshImport.Read(), await fwLite.Read()));
            if (forward.ChangedFlex) findings.Add(new(FindingKind.Echo, "Forward, FLEx files"));
            findings.AddRange(RawComparison.FindDamage(forward.FlexBefore, forward.FlexAfter));

            step = "Forward again";
            await SyncAgain(fwLite, after);

            step = "Backward";
            var backward = await SyncStep.Run(fwLite, before);
            findings.AddRange(backward.Findings);
            findings.AddRange(backward.StoredChanges.Select(c => new Finding(FindingKind.Echo, $"Backward, {c.Key}", c.Value)));
            var comparison = RawComparison.Compare(backward.FlexBefore, after.ReadFiles(), backward.FlexAfter);
            findings.AddRange(comparison.Findings);

            step = "Backward again";
            await SyncAgain(fwLite, before);
            return new(Sum(findings), comparison.Applied, comparison.LeftBehind, comparison.Details);
        }
        catch (Exception e)
        {
            return new(Sum([.. findings, CrashFinding.From(step, e)]), new Dictionary<string, int>(), new Dictionary<string, int>(), []);
        }

        async Task SyncAgain(FwLiteProject fwLite, FlexProject flex)
        {
            var again = await SyncStep.Run(fwLite, flex);
            findings.AddRange(again.Findings);
            findings.AddRange(again.StoredChanges.Select(c => new Finding(FindingKind.SecondSyncNotEmpty, $"{step}, {c.Key}", c.Value)));
            if (again.ChangedFlex) findings.Add(new(FindingKind.SecondSyncNotEmpty, $"{step}, FLEx files"));
            findings.AddRange(RawComparison.FindDamage(again.FlexBefore, again.FlexAfter));
        }
    }

    // Several steps can find the same thing, and a known failure lists it once
    private static IReadOnlyList<Finding> Sum(IEnumerable<Finding> findings) =>
        [.. findings.GroupBy(f => (f.Kind, f.Subject)).Select(g => new Finding(g.Key.Kind, g.Key.Subject, g.Sum(f => f.Count)))];
}
