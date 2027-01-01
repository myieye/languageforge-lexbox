using SyncChecks.Checks;

namespace SyncChecks.Simulator.RandomRuns;

/// <summary>Makes a plan that fails as short and simple as it can be, while it still fails in the same way.</summary>
public static class PlanShrinker
{
    /// <summary>Enough for nearly every plan of 40 steps</summary>
    private const int MaxRuns = 250;

    public static async Task<PlanResult> Shrink(PlanResult failure, Func<IReadOnlyList<string>, Task<PlanResult>> play, int maxRuns = MaxRuns)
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
                // Without a wrong clock, a fault or an unusual place, if it fails without them too
                if (best.Steps[i].Split(", ") is [var simple, _, ..]) changed |= await Attempt([.. best.Steps.Take(i), simple, .. best.Steps.Skip(i + 1)]);
                if (i < best.Steps.Count && best.Steps[i].Split(" before ") is [var atEnd, _]) changed |= await Attempt([.. best.Steps.Take(i), atEnd, .. best.Steps.Skip(i + 1)]);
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

    // How often it happens may change
    private static bool IsSame(Finding finding, Finding target) => (finding.Kind, finding.Subject) == (target.Kind, target.Subject);
}
