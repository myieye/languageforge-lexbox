using System.Diagnostics;
using MiniLcm.Models;
using SyncChecks.Checks;

namespace SyncChecks.Twins;

/// <summary>Plays a plan in both projects, and stops at the first step after which they differ.</summary>
public class TwinRun
{
    private static int _ends;
    private readonly TwinProjects _projects;
    private readonly List<string> _steps = [];

    private TwinRun(TwinProjects projects)
    {
        _projects = projects;
        Flex = new(projects.Flex);
        FwLite = new(projects.FwLite);
    }

    public TwinSide Flex { get; }
    public TwinSide FwLite { get; }
    /// <summary>What went wrong, for a person. Has project content, but only what plans put there.</summary>
    public string Details { get; private set; } = "";

    public static Task<PlanResult> Play(TwinProjects projects, IEnumerable<string> steps)
    {
        var left = new Queue<string>(steps);
        return Play(projects, _ => left.TryDequeue(out var step) ? step : null);
    }

    public static async Task<PlanResult> Play(TwinProjects projects, Func<TwinRun, string?> next)
    {
        var start = Stopwatch.GetTimestamp();
        await projects.Reset();
        TwinTimes.Add("reset", start);
        var run = new TwinRun(projects);
        await run.Flex.Read(withLists: true);
        await run.FwLite.Read(withLists: true);
        while (next(run) is { } step)
        {
            if (!run.CanDo(step)) continue;
            run._steps.Add(step);
            if (await run.Do(step) is { Count: > 0 } findings) return new(run._steps, findings, run.Details);
        }
        start = Stopwatch.GetTimestamp();
        var atEnd = await run.CheckEnd();
        TwinTimes.Add("end", start);
        return new(run._steps, atEnd, run.Details);
    }

    /// <summary>A step about something that isn't there any more is left out, so that a plan still makes sense when earlier steps are taken away.</summary>
    private bool CanDo(string step)
    {
        foreach (var part in step.Split(" & ").Select(TwinStep.Parse))
        {
            var (used, made) = part.Objects();
            if (!used.All(Flex.Has) || made.Any(Flex.Has)) return false;
        }
        if (!step.Contains(" & ")) return true;
        // Saved together, so in the same entry
        return step.Split(" & ").Select(TwinStep.Parse).Select(part => Flex.EntryWith(TwinObjects.Id(TwinSide.EntryPart(part))).Id).Distinct().Count() == 1;
    }

    private async Task<IReadOnlyList<Finding>> Do(string step)
    {
        if (step.StartsWith("merge ")) _projects.CannotBeUndone = true;
        var kind = step.Contains(" & ") ? "together" : TwinStep.Parse(step).Kind;
        var start = Stopwatch.GetTimestamp();
        var flexRefusal = await Refusal(() => Flex.Do(step));
        start = TwinTimes.Add("edit in FieldWorks", start);
        var fwLiteRefusal = await Refusal(() => FwLite.Do(step));
        start = TwinTimes.Add("edit in FwLite", start);
        TwinTimes.Steps++;
        if (flexRefusal is not null || fwLiteRefusal is not null)
        {
            TwinTimes.Refused++;
            if (TwinRules.Refused(flexRefusal, fwLiteRefusal) is { } refused)
            {
                Details = $"FieldWorks: {flexRefusal?.ToString() ?? "done"}\nFwLite: {fwLiteRefusal?.ToString() ?? "done"}";
                return [new(FindingKind.RefusedByOne, $"{kind}: {refused}")];
            }
        }

        var withLists = kind.Split(' ') is ["rename", ..] or ["add" or "delete", "p" or "d" or "t" or "v" or "b"];
        await Flex.Read(withLists);
        start = TwinTimes.Add("read FieldWorks", start);
        await FwLite.Read(withLists);
        start = TwinTimes.Add("read FwLite", start);
        // The lists take most of the time, and only these steps can change them
        var findings = withLists ? Compare(Flex.Shown, FwLite.Shown, FindingKind.TwinsDiffer, kind)
            : Compare(ProjectSnapshot.Empty with { Entries = Flex.Shown.Entries }, ProjectSnapshot.Empty with { Entries = FwLite.Shown.Entries }, FindingKind.TwinsDiffer, kind);
        TwinTimes.Add("compare", start);
        return findings;
    }

    private IReadOnlyList<Finding> Compare(ProjectSnapshot flex, ProjectSnapshot fwLite, FindingKind findingKind, string when)
    {
        var findings = SnapshotComparison.Compare(findingKind, TwinRules.Comparable(flex), TwinRules.Comparable(fwLite));
        if (findings.Count == 0) return findings;
        Details = $"FieldWorks: {TwinRules.Print(flex)}\nFwLite:     {TwinRules.Print(fwLite)}";
        return [.. findings.Select(f => f with { Subject = $"{when}: {f.Subject}" })];
    }

    private async Task<IReadOnlyList<Finding>> CheckEnd()
    {
        await Flex.Read(withLists: true);
        await FwLite.Read(withLists: true);
        if (Compare(Flex.Shown, FwLite.Shown, FindingKind.TwinsDiffer, "end") is { Count: > 0 } findings) return findings;
        // It takes as long as twenty steps
        if (++_ends % 5 != 0) return [];
        var before = FwLite.Shown;
        await _projects.FwLiteProject.ReplayHistory();
        await FwLite.Read(withLists: true);
        return Compare(before, FwLite.Shown, FindingKind.ReplayDiffers, "end");
    }

    private static async Task<Exception?> Refusal(Func<Task> edit)
    {
        try
        {
            await edit();
            return null;
        }
        catch (Exception e)
        {
            return e;
        }
    }
}

/// <summary>Where the time goes</summary>
public static class TwinTimes
{
    private static readonly Dictionary<string, TimeSpan> Times = [];
    public static int Steps { get; set; }
    public static int Refused { get; set; }

    public static long Add(string part, long start)
    {
        var now = Stopwatch.GetTimestamp();
        Times[part] = Times.GetValueOrDefault(part) + Stopwatch.GetElapsedTime(start, now);
        return now;
    }

    public static string Print() => $"{Steps} steps, {Refused} refused, {Steps / Times.Values.Sum(t => t.TotalSeconds):F0} a second. Milliseconds a step: "
        + string.Join(", ", Times.OrderByDescending(t => t.Value).Select(t => $"{t.Key} {t.Value.TotalMilliseconds / Steps:F2}"));
}
