using System.Collections.Concurrent;
using System.Diagnostics;
using MiniLcm.Models;
using SIL.LCModel;
using SyncChecks.Checks;

namespace SyncChecks.Twins;

/// <summary>Plays a plan in both projects, and stops at the first step after which they differ.</summary>
public class TwinRun
{
    /// <summary>The step that repeats the one before it</summary>
    public const string Again = "again";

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

    /// <summary>
    /// liblcm remembers some things in spite of an undo, such as which words are homographs. So what goes wrong only counts if it also does in a project that was just opened.
    /// </summary>
    public static async Task<PlanResult> PlayAndConfirm(TwinProjects projects, IEnumerable<string> steps)
    {
        var result = await Play(projects, steps);
        return result.Findings.Count == 0 ? result : await PlayInNewProjects(projects, result.Steps);
    }

    public static Task<PlanResult> PlayInNewProjects(TwinProjects projects, IEnumerable<string> steps)
    {
        projects.CannotBeUndone = true;
        return Play(projects, steps);
    }

    public static async Task<PlanResult> Play(TwinProjects projects, Func<TwinRun, string?> next)
    {
        var start = Stopwatch.GetTimestamp();
        await projects.Reset();
        TwinTimes.Add("reset", start);
        var run = new TwinRun(projects);
        await run.ReadAll();
        if (run.CompareAll("start").Count > 0)
        {
            projects.CannotBeUndone = true;
            await projects.Reset();
            run = new TwinRun(projects);
            await run.ReadAll();
            if (run.CompareAll("start") is { Count: > 0 } wrong) return new([], wrong, run.Details);
        }
        while (next(run) is { } step)
        {
            if (!run.CanDo(step)) continue;
            run._steps.Add(step);
            if (await (step == Again ? run.DoAgain() : TwinReads.IsRead(step) ? run.Ask(step) : run.Do(step)) is { Count: > 0 } findings) return new(run._steps, findings, run.Details);
        }
        start = Stopwatch.GetTimestamp();
        var atEnd = await run.CheckEnd();
        TwinTimes.Add("end", start);
        return new(run._steps, atEnd, run.Details);
    }

    /// <summary>A step about something that isn't there any more is left out, so that a plan still makes sense when earlier steps are taken away.</summary>
    private bool CanDo(string step)
    {
        // Not with a place in a list, because only the sync repeats those
        if (step == Again) return _steps.Count > 0 && TwinStep.Parse(_steps[^1]) is ["set" or "put" or "take" or "link" or "unlink" or "variant" or "unvariant", ..] and { Before: null };
        foreach (var part in step.Split(" & ").Select(TwinStep.Parse))
        {
            var (used, made) = part.Objects();
            if (!used.All(Flex.Has) || made.Any(Flex.Has)) return false;
        }
        if (!step.Contains(" & ")) return true;
        // Saved together, so in the same entry
        return step.Split(" & ").Select(TwinStep.Parse).Select(part => Flex.EntryWith(TwinObjects.Id(TwinSide.EntryPart(part))).Id).Distinct().Count() == 1;
    }

    /// <summary>What is there already is written once more, and then nothing may be written.</summary>
    private async Task<IReadOnlyList<Finding>> DoAgain()
    {
        var step = _steps[^2];
        var changes = await _projects.CountFwLiteChanges();
        if (!CanDo(step)) return [];
        if (await Do(step) is { Count: > 0 } findings) return findings;
        var written = await _projects.CountFwLiteChanges() - changes;
        if (written == 0) return [];
        Details = $"FwLite wrote {written} changes";
        return [new(FindingKind.WroteNothingNew, $"{TwinStep.Parse(step).Kind}: in FwLite")];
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
        TwinTimes.AddStep(flexRefusal is not null || fwLiteRefusal is not null);
        if (flexRefusal is not null || fwLiteRefusal is not null)
        {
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
        if (findings.Count > 0 || fwLiteRefusal is not null || step.Contains(" & ") || FwLite.ShowsText(TwinStep.Parse(step))) return findings;
        Details = $"Both: {TwinRules.Print(FwLite.Shown, nameof(ProjectSnapshot.Entries))}";
        return [new(FindingKind.EditNotSaved, $"{kind}: the text in both")];
    }

    private async Task<IReadOnlyList<Finding>> Ask(string step)
    {
        // Proposed: FieldWorks also finds a word by its allomorphs, which FwLite doesn't have. A merge turns the other lexeme form into one.
        if (step.StartsWith("find ") && _projects.Cache.ServiceLocator.GetInstance<ILexEntryRepository>().AllInstances().Any(e => e.AlternateFormsOS.Count > 0)) return [];
        var kind = TwinStep.Parse(step).Kind;
        var (flex, fwLite) = ("", "");
        var start = Stopwatch.GetTimestamp();
        var flexRefusal = await Refusal(async () => flex = await Flex.Ask(step));
        start = TwinTimes.Add("search FieldWorks", start);
        var fwLiteRefusal = await Refusal(async () => fwLite = await FwLite.Ask(step));
        TwinTimes.Add("search FwLite", start);
        TwinTimes.AddStep(flexRefusal is not null);
        Details = $"FieldWorks: {flexRefusal?.ToString() ?? flex}\nFwLite:     {fwLiteRefusal?.ToString() ?? fwLite}\n{TwinRules.Print(FwLite.Shown, nameof(ProjectSnapshot.Entries))}";
        if (TwinRules.Refused(flexRefusal, fwLiteRefusal) is { } refused) return [new(FindingKind.RefusedByOne, $"{kind}: {refused}")];
        if (flex == fwLite) return [];
        var what = flex.Split(' ').Order().SequenceEqual(fwLite.Split(' ').Order()) ? "the order" : "what is found";
        return [new(FindingKind.TwinsDiffer, $"{kind}: {what}{TwinStep.Parse(step).ReadKind}")];
    }

    private async Task ReadAll()
    {
        await Flex.Read(withLists: true);
        await FwLite.Read(withLists: true);
    }

    private IReadOnlyList<Finding> CompareAll(string when) => Compare(Flex.Shown, FwLite.Shown, FindingKind.TwinsDiffer, when);

    private IReadOnlyList<Finding> Compare(ProjectSnapshot flex, ProjectSnapshot fwLite, FindingKind findingKind, string when)
    {
        var findings = SnapshotComparison.Compare(findingKind, TwinRules.Comparable(flex), TwinRules.Comparable(fwLite));
        if (findings.Count == 0) return findings;
        var part = findings[0].Subject.Split('.', ' ')[0];
        Details = $"FieldWorks: {TwinRules.Print(flex, part)}\nFwLite:     {TwinRules.Print(fwLite, part)}";
        return [.. findings.Select(f => f with { Subject = $"{when}: {f.Subject}" })];
    }

    private async Task<IReadOnlyList<Finding>> CheckEnd()
    {
        await ReadAll();
        if (CompareAll("end") is { Count: > 0 } findings) return findings;
        // It takes as long as twenty steps
        if (Interlocked.Increment(ref _ends) % 5 != 0) return [];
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
    private static readonly ConcurrentDictionary<string, TimeSpan> Times = [];
    private static int _steps;
    private static int _refused;

    public static void AddStep(bool refused)
    {
        Interlocked.Increment(ref _steps);
        if (refused) Interlocked.Increment(ref _refused);
    }

    public static long Add(string part, long start)
    {
        var now = Stopwatch.GetTimestamp();
        var took = Stopwatch.GetElapsedTime(start, now);
        Times.AddOrUpdate(part, took, (_, before) => before + took);
        return now;
    }

    public static string Print() => $"{_steps} steps, {_refused} refused. Milliseconds a step: {Times.Values.Sum(t => t.TotalMilliseconds) / _steps:F1}, "
        + string.Join(", ", Times.OrderByDescending(t => t.Value).Select(t => $"{t.Key} {t.Value.TotalMilliseconds / _steps:F2}"));
}
