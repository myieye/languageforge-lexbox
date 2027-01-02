using SyncChecks.Checks;
using SyncChecks.Projects;
using SyncChecks.RawFwData;

namespace SyncChecks.Replay;

/// <param name="Findings">What no rule explains</param>
/// <param name="Conflicts">What gave way, by kind, as the rules want it</param>
/// <param name="Explained">What <see cref="MergeKnownDifferences"/> excuses, by reason</param>
/// <param name="UnlikeReal">Where a supported value isn't what FieldWorks users ended up with, though no conflict explains it</param>
/// <param name="Details">The findings with the objects they are about</param>
public record MergeResult(IReadOnlyList<Finding> Findings, IReadOnlyDictionary<string, int> Conflicts, IReadOnlyDictionary<string, int> Explained, IReadOnlyDictionary<string, int> Applied,
    IReadOnlyList<Finding> UnlikeReal, IReadOnlyList<string> Details, string Seconds);

/// <summary>
/// One person worked in FieldWorks and one in FwLite, both from the same state. FwLite's work is the changes that the sync makes of a FLEx user's.
/// One sync has to join them as <see cref="RawMerge"/> does, and a second one has to have nothing to do.
/// </summary>
public static class MergeScenario
{
    /// <param name="real">What the two sides became in reality</param>
    /// <param name="isRight">Whether that is the only right result, because the sides never touch the same. Otherwise Chorus made it by its own rules.</param>
    public static async Task<MergeResult> Run(Action<FwDataMiniLcmBridge.FwDataProject> ancestor, Action<FwDataMiniLcmBridge.FwDataProject> inFlex,
        Action<FwDataMiniLcmBridge.FwDataProject> inFwLite, Action<FwDataMiniLcmBridge.FwDataProject> real, bool isRight)
    {
        var findings = new List<Finding>();
        var details = new List<string>();
        var unlikeReal = new List<Finding>();
        var applied = new Dictionary<string, int>();
        IReadOnlyList<RawConflict> conflicts = [];
        var explained = new Dictionary<string, int>();
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var times = new List<string>();
        await using var workspace = new Workspace();
        var step = "Import";
        try
        {
            var start = await workspace.AddFlexProject("ancestor", ancestor);
            var flex = await workspace.AddFlexProject("flex", inFlex);
            var other = await workspace.AddFlexProject("other", inFwLite);
            var merged = await workspace.AddFlexProject("real", real);
            Lap("files");
            var fwLite = await workspace.Import(start, "crdt");
            Lap("import");

            step = "FwLite's work";
            File.Copy(start.SyncedStatePath, other.SyncedStatePath);
            var work = await SyncStep.Run(fwLite, other);
            findings.AddRange(work.Findings);
            Lap("work");

            step = "Sync";
            File.Copy(start.SyncedStatePath, flex.SyncedStatePath);
            var sync = await SyncStep.Run(fwLite, flex);
            findings.AddRange(sync.Findings);
            Lap("sync");
            (var wanted, conflicts) = RawMerge.Join(start.ReadFiles(), sync.FlexBefore, work.FlexBefore);
            if (isRight)
            {
                // The test's own fault: the sides touched the same, or the rules join them wrongly
                findings.AddRange(conflicts.GroupBy(c => c.Subject).Select(g => new Finding(FindingKind.NothingToActOn, $"The sides overlap in {g.Key}", g.Count())));
                findings.AddRange(RawComparison.FindDamage(merged.ReadFiles(), wanted).Where(f => !f.Subject.Contains("DateModified") && !f.Subject.EndsWith($"({Difference.EmptyVsMissing})"))
                    .Select(f => new Finding(FindingKind.NothingToActOn, $"The sides don't make up the whole: {f.Subject}", f.Count)));
            }
            var comparison = RawComparison.Compare(sync.FlexBefore, wanted, sync.FlexAfter);
            var known = new MergeKnownDifferences(start.ReadFiles(), sync.FlexBefore, wanted, sync.FlexAfter);
            var judged = comparison.ByObject.Select(f => (Finding: f, Reason: known.Explain(f.Kind, f.Subject, f.Object))).ToArray();
            explained = judged.Where(f => f.Reason is not null).CountBy(f => f.Reason!).ToDictionary();
            findings.AddRange(judged.Where(f => f.Reason is null).Select(f => new Finding(f.Finding.Kind, f.Finding.Subject)));
            details.AddRange(comparison.Details.Where(d => judged.Any(f => f.Reason is null && d.StartsWith($"{f.Finding.Kind}: {f.Finding.Subject}, ") && d.Contains(f.Finding.Object.Split(' ')[^1]))));
            foreach (var (subject, count) in comparison.Applied) applied.Add(subject, count);
            findings.AddRange(SnapshotComparison.Compare(FindingKind.SidesDiffer, sync.FlexRead, known.WithoutHidden(sync.FwLiteRead, sync.FlexRead)));

            var gaveWay = conflicts.Select(c => c.Object).ToHashSet();
            var withReal = RawComparison.Compare(wanted, merged.ReadFiles(), sync.FlexAfter);
            unlikeReal.AddRange(Finding.Sum(withReal.ByObject.Where(f => f.Kind == FindingKind.NotApplied && !gaveWay.Contains(f.Object)).Select(f => new Finding(FindingKind.DiffersFromFlex, f.Subject))));
            details.AddRange(withReal.Details.Where(d => d.StartsWith(nameof(FindingKind.NotApplied)) && !gaveWay.Any(d.Contains)).Select(d => $"Unlike real {d}"));

            step = "Sync again";
            var again = await SyncStep.Run(fwLite, flex);
            findings.AddRange(again.Findings);
            findings.AddRange(again.StoredChanges.Select(c => new Finding(FindingKind.SecondSyncNotEmpty, $"FwLite, {c.Key}", c.Value)));
            var changedAgain = new List<string>();
            findings.AddRange(RawComparison.FindDamage(again.FlexBefore, again.FlexAfter, changedAgain).Select(f => f with { Kind = FindingKind.SecondSyncNotEmpty }));
            details.AddRange(changedAgain.Select(d => $"Again {d}"));
            Lap("rest");
        }
        catch (Exception e)
        {
            findings.Add(CrashFinding.From(step, e));
            details.Add(e.ToString());
        }
        return new(Finding.Sum(findings), conflicts.CountBy(c => c.ToString()).ToDictionary(), explained, applied, unlikeReal, details, string.Join(' ', times));

        void Lap(string name)
        {
            times.Add($"{name} {clock.Elapsed.TotalSeconds:0}");
            clock.Restart();
        }
    }
}
