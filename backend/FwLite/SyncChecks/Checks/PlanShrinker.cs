namespace SyncChecks.Checks;

/// <summary>What went wrong in a plan, and the steps up to there</summary>
public record PlanResult(IReadOnlyList<string> Steps, IReadOnlyList<Finding> Findings, string When);

/// <summary>Makes a plan that fails as short and simple as it can be, while it still fails in the same way.</summary>
public static class PlanShrinker
{
    /// <summary>Enough for nearly every plan of 40 steps</summary>
    private const int MaxRuns = 250;

    /// <param name="simpler">What a step can be replaced with, if the plan still fails. By default without what follows a comma or "before".</param>
    public static async Task<PlanResult> Shrink(PlanResult failure, Func<IReadOnlyList<string>, Task<PlanResult>> play, Func<string, IEnumerable<string>>? simpler = null, int maxRuns = MaxRuns)
    {
        var runs = 0;
        var target = failure.Findings[0];
        var best = failure;
        bool changed;
        do
        {
            changed = false;
            for (var size = best.Steps.Count / 2; size >= 1; size /= 2)
            {
                for (var at = best.Steps.Count - size; at >= 0; at -= size)
                {
                    if (at + size <= best.Steps.Count) changed |= await Attempt([.. best.Steps.Take(at), .. best.Steps.Skip(at + size)]);
                }
            }
            for (var i = 0; i < best.Steps.Count; i++)
            {
                foreach (var step in (simpler ?? Simpler)(best.Steps[i])) changed |= await Attempt([.. best.Steps.Take(i), step, .. best.Steps.Skip(i + 1)]);
            }
        } while (changed && runs < maxRuns);
        return best;

        async Task<bool> Attempt(IReadOnlyList<string> steps)
        {
            if (runs++ >= maxRuns) return false;
            var result = await play(steps);
            if (!result.Findings.Any(finding => IsSame(finding, target))) return false;
            best = result;
            return true;
        }
    }

    // Without a wrong clock, a fault or an unusual place, if it fails without them too
    private static IEnumerable<string> Simpler(string step)
    {
        if (step.Split(", ") is [var simple, _, ..]) yield return simple;
        if (step.Split(" before ") is [var atEnd, _]) yield return atEnd;
    }

    // How often it happens may change
    private static bool IsSame(Finding finding, Finding target) => (finding.Kind, finding.Subject) == (target.Kind, target.Subject);
}
