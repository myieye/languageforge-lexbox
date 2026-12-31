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
    private const string HomographNumber = "Entries.HomographNumber";

    /// <param name="repeatsMerges">Whether the sync repeats merges made in FLEx in FwLite</param>
    /// <param name="onlyForward">
    /// Doesn't bring the changes to the older FLEx project. For merges that aren't repeated: FwLite then has moves and a delete, and what it can't see goes with that delete
    /// in a FLEx project where nobody has merged. No sync does that, because the merge came from the same FLEx project.
    /// </param>
    public static async Task<ReplayResult> Run(ProjectHistory history, RevisionPair pair, bool? repeatsMerges = null, bool onlyForward = false)
    {
        await using var workspace = new Workspace(repeatsMerges);
        var before = await workspace.AddFlexProject("before", project => history.CheckOut(pair.Before, project));
        var after = await workspace.AddFlexProject("after", project => history.CheckOut(pair.After, project));
        var findings = new List<Finding>();
        var details = new List<string>();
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
            var differences = SnapshotComparison.Compare(FindingKind.DiffersFromImport, await freshImport.Read(), await fwLite.Read());
            var damage = RawComparison.FindDamage(forward.FlexBefore, forward.FlexAfter, details, out var onlyCorrectsHomographNumbers);
            // FLEx can leave wrong homograph numbers. FwLite has the right ones then, and corrects them in FLEx.
            var corrected = onlyCorrectsHomographNumbers ? damage.Single(f => f.Subject == RawComparison.CorrectedHomographNumber) : null;
            findings.AddRange(corrected is null ? [.. differences, .. damage] : [.. differences.Except([new(FindingKind.DiffersFromImport, HomographNumber, corrected.Count)]), .. damage.Except([corrected])]);
            if (corrected is not null) findings.AddRange(SnapshotComparison.Compare(FindingKind.SidesDiffer, forward.FlexRead, forward.FwLiteRead).Where(f => f.Subject == HomographNumber));
            if (forward.ChangedFlex && corrected is null) findings.Add(new(FindingKind.Echo, "Forward, FLEx files"));

            step = "Forward again";
            await SyncAgain(fwLite, after);

            var applied = new Dictionary<string, int>();
            if (corrected is not null) applied.Add($"FLEx, {corrected.Subject}", corrected.Count);
            if (onlyForward) return new(Finding.Sum(findings), applied, new Dictionary<string, int>(), details);

            step = "Backward";
            var backward = await SyncStep.Run(fwLite, before);
            findings.AddRange(backward.Findings);
            findings.AddRange(backward.StoredChanges.Where(c => c.Key != FwLiteProject.SortingRulesChange).Select(c => new Finding(FindingKind.Echo, $"Backward, {c.Key}", c.Value)));
            findings.AddRange(SortingRules.Judge(forward.FwLiteRead, backward, out var rulesTakenBack));
            var comparison = RawComparison.Compare(backward.FlexBefore, after.ReadFiles(), backward.FlexAfter);
            findings.AddRange(comparison.Findings);

            step = "Backward again";
            await SyncAgain(fwLite, before);
            var leftBehind = new Dictionary<string, int>(comparison.LeftBehind);
            if (rulesTakenBack > 0) leftBehind.Add("(writing system file).sorting rules, taken back in FwLite", rulesTakenBack);
            return new(Finding.Sum(findings), new Dictionary<string, int>(comparison.Applied.Concat(applied)), leftBehind, [.. details, .. comparison.Details]);
        }
        catch (Exception e)
        {
            return new(Finding.Sum([.. findings, CrashFinding.From(step, e)]), new Dictionary<string, int>(), new Dictionary<string, int>(), details);
        }

        async Task SyncAgain(FwLiteProject fwLite, FlexProject flex)
        {
            var again = await SyncStep.Run(fwLite, flex);
            findings.AddRange(again.Findings);
            findings.AddRange(again.StoredChanges.Select(c => new Finding(FindingKind.SecondSyncNotEmpty, $"{step}, {c.Key}", c.Value)));
            if (again.ChangedFlex) findings.Add(new(FindingKind.SecondSyncNotEmpty, $"{step}, FLEx files"));
            findings.AddRange(RawComparison.FindDamage(again.FlexBefore, again.FlexAfter, details));
        }
    }
}
