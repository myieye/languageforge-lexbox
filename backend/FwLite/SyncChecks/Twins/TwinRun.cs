using System.Collections.Concurrent;
using System.Diagnostics;
using MiniLcm.Models;
using SIL.LCModel;
using SyncChecks.Checks;

namespace SyncChecks.Twins;

/// <param name="Known">The fault of <see cref="TwinKnownFailures"/> that it is, or null</param>
public record TwinResult(IReadOnlyList<string> Steps, IReadOnlyList<Finding> Findings, string When, string? Known) : PlanResult(Steps, Findings, When);

/// <summary>A step after which something was wrong, and what was there before and after it</summary>
public record TwinSituation(IReadOnlyList<string> Steps, ProjectSnapshot Before, ProjectSnapshot Flex, ProjectSnapshot FwLite)
{
    public TwinStep Last => TwinStep.Parse(Steps[^1]);
    public bool Had(string words) => Steps.Any(step => step.Contains(words));
}

/// <summary>Plays a plan in both projects, and stops at the first step after which they differ.</summary>
public class TwinRun
{
    /// <summary>The step that repeats the one before it</summary>
    public const string Again = "again";

    /// <summary>Takes back the step before it</summary>
    public const string Undo = "undo";

    private static int _ends;
    private ProjectSnapshot _fwLiteBefore = ProjectSnapshot.Empty;
    private bool _wasRefused;
    private bool _isOver;
    private readonly TwinProjects _projects;
    private readonly List<string> _steps = [];
    private ProjectSnapshot _before = ProjectSnapshot.Empty;

    private TwinRun(TwinProjects projects)
    {
        _projects = projects;
        Flex = new(projects.Flex, isFlex: true);
        FwLite = new(projects.FwLite, isFlex: false);
    }

    public TwinSide Flex { get; private set; }
    public TwinSide FwLite { get; }
    /// <summary>What went wrong, for a person. Has project content, but only what plans put there.</summary>
    public string Details { get; private set; } = "";

    public static Task<TwinResult> Play(TwinProjects projects, IEnumerable<string> steps)
    {
        var left = new Queue<string>(steps);
        return Play(projects, _ => left.TryDequeue(out var step) ? step : null);
    }

    /// <summary>
    /// liblcm remembers which words are homographs in spite of an undo. So a wrong homograph number only counts if it is also wrong in a project that was just opened.
    /// Anything else that only goes wrong in a project with more behind it is a fault like any other.
    /// </summary>
    public static async Task<TwinResult> PlayAndConfirm(TwinProjects projects, IEnumerable<string> steps) => await Confirm(projects, await Play(projects, steps));

    public static async Task<TwinResult> Confirm(TwinProjects projects, TwinResult result)
    {
        if (result.Findings.Count == 0) return result;
        var again = await PlayInNewProjects(projects, result.Steps);
        return again.Findings.Count > 0 || result.Findings.All(f => f.Subject.EndsWith(".HomographNumber")) ? again
            : result with { Findings = [.. result.Findings.Select(f => f with { Subject = $"{f.Subject}{OnlyInUsedProject}" })] };
    }

    /// <summary>After the subject of what doesn't happen in a project that was just opened</summary>
    public const string OnlyInUsedProject = " (only after other plans)";

    public static Task<TwinResult> PlayInNewProjects(TwinProjects projects, IEnumerable<string> steps)
    {
        projects.CannotBeUndone = true;
        return Play(projects, steps);
    }

    public static async Task<TwinResult> Play(TwinProjects projects, Func<TwinRun, string?> next)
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
            if (run.CompareAll("start") is { Count: > 0 } wrong) return run.Result(wrong);
        }
        while (!run._isOver && next(run) is { } step)
        {
            if (!run.CanDo(step)) continue;
            run._steps.Add(step);
            if (await (step == Undo ? run.DoUndo() : step == Again ? run.DoAgain() : TwinReads.IsRead(step) ? run.Ask(step) : run.Do(step)) is { Count: > 0 } findings) return run.Result(findings);
        }
        start = Stopwatch.GetTimestamp();
        var atEnd = await run.CheckEnd();
        TwinTimes.Add("end", start);
        return run.Result(atEnd);
    }

    private TwinResult Result(IReadOnlyList<Finding> findings) =>
        new(_steps, findings, Details, findings.Count > 0 && _steps.Count > 0 ? TwinKnownFailures.Cause(findings, new(_steps, _before, Flex.Shown, FwLite.Shown)) : null);

    /// <summary>A step about something that isn't there any more is left out, so that a plan still makes sense when earlier steps are taken away.</summary>
    private bool CanDo(string step)
    {
        // Not with a place in a list, because only the sync repeats those. A patch says what to write, so it is written.
        if (step == Again) return _steps.Count > 0 && TwinStep.Parse(_steps[^1]) is ["set" or "put" or "take" or "link" or "unlink" or "variant" or "unvariant" or "hide" or "show" or "mark" or "unmark" or "comment", ..] and { Before: null } last && !last.Has("as patch");
        // What can be taken back by saving the entry as it was. Only FwLite can undo a merge.
        if (step == Undo) return _steps.Count > 0 && !_wasRefused && TwinStep.Parse(_steps[^1].Split(" & ")[0]) is ["set" or "put" or "take" or "link" or "unlink" or "variant" or "unvariant" or "hide" or "show" or "mark" or "unmark" or "comment" or "merge", ..];
        foreach (var part in step.Split(" & ").Select(TwinStep.Parse))
        {
            var (used, made) = part.Objects();
            if (!used.All(Flex.Has) || made.Any(Flex.Has)) return false;
        }
        if (TwinStep.Parse(step) is ["merge", var gone, "into", var stays] merge)
            return merge.Extras.SelectMany(e => e.Split(' ')[1..]).All(sense => new[] { gone, stays }.Any(e => Flex.EntryWith(TwinObjects.Id(sense)).Id == TwinObjects.Id(e)));
        if (!step.Contains(" & ")) return true;
        // Saved together, so in the same entry
        return step.Split(" & ").Select(TwinStep.Parse).Select(part => Flex.EntryWith(TwinObjects.Id(TwinSide.EntryPart(part))).Id).Distinct().Count() == 1;
    }

    /// <summary>An edit and its undo leave no trace.</summary>
    private async Task<IReadOnlyList<Finding>> DoUndo()
    {
        var (step, flexBefore, fwLiteBefore) = (TwinStep.Parse(_steps[^2].Split(" & ")[0]), _before, _fwLiteBefore);
        var kind = $"undo {KindOf(_steps[^2])}";
        Exception? refusal;
        if (step is ["merge", var gone, ..])
        {
            _isOver = true;
            refusal = await Refusal(() => FwLite.UndoMerge(TwinObjects.Id(gone)));
        }
        else
        {
            var entry = Flex.EntryWith(TwinObjects.Id(TwinSide.EntryPart(step))).Id;
            refusal = await Refusal(async () =>
            {
                await Flex.Undo(flexBefore, entry);
                await FwLite.Undo(fwLiteBefore, entry);
            });
        }
        // FieldWorks can't take a morph type away either
        if (refusal is FluentValidation.ValidationException && flexBefore.Entries.Any(e => e.MorphType == MorphTypeKind.Unknown && Flex.EntryWith(e.Id).MorphType != MorphTypeKind.Unknown)) return [];
        if (refusal is not null)
        {
            Details = Short(refusal);
            return [new(FindingKind.NotUndone, $"{kind}: {TwinRules.Reason(refusal)}")];
        }
        await ReadAll();
        var findings = Compare(fwLiteBefore with { ReversalEntries = null }, FwLite.Shown with { ReversalEntries = null }, FindingKind.NotUndone, $"{kind} in FwLite", flexFirst: false);
        if (findings.Count > 0 || _isOver) return findings;
        findings = Compare(flexBefore with { ReversalEntries = null }, Flex.Shown with { ReversalEntries = null }, FindingKind.NotUndone, $"{kind} in FieldWorks", bothFlex: true);
        return findings.Count > 0 ? findings : CompareAll(kind);
    }

    /// <summary>What is there already is written once more, and then nothing may be written.</summary>
    private async Task<IReadOnlyList<Finding>> DoAgain()
    {
        var step = _steps[^2];
        var changes = await _projects.FwLiteProject.CountStoredChanges();
        if (!CanDo(step)) return [];
        if (await Do(step) is { Count: > 0 } findings) return findings;
        string[] written = [.. (await _projects.FwLiteProject.CountStoredChanges()).Where(c => c.Value != changes.GetValueOrDefault(c.Key)).Select(c => c.Key).Order()];
        if (written.Length == 0) return [];
        Details = $"FwLite wrote {string.Join(", ", written)}";
        return [new(FindingKind.WroteNothingNew, $"{KindOf(step)}: FwLite stores {string.Join(", ", written)}")];
    }

    private static string KindOf(string step) => step.Contains(" & ") ? "together" : TwinStep.Parse(step).Kind;

    private async Task<IReadOnlyList<Finding>> Do(string step)
    {
        if (TwinStep.Parse(step) is ["reversal", var name, var ws, var form, "of", var sense])
        {
            await _projects.AddReversal(name, ws, form, sense);
            _hasReversals = true;
            await ReadAll();
            return await CompareReversals("reversal");
        }
        if (step == "reopen")
        {
            var before = _before = Flex.Shown;
            await _projects.Reopen();
            Flex = new(_projects.Flex, isFlex: true);
            await ReadAll();
            if (TwinFacts.Compare(FindingKind.LostOnSave, "reopen", TwinFacts.Of(before.Entries), TwinFacts.Of(Flex.Shown.Entries), out var lost) is { Count: > 0 } missing)
            {
                Details = lost;
                return missing;
            }
            return CompareAll("reopen");
        }
        if (step.StartsWith("merge ") || step.StartsWith("ws ")) _projects.CannotBeUndone = true;
        var kind = KindOf(step);
        (_before, _fwLiteBefore) = (Flex.Shown, FwLite.Shown);
        var (ordersBefore, flexExpected, fwLiteExpected) = (OrdersOf(FwLite.Shown), Flex.Expect(step), FwLite.Expect(step));
        var start = Stopwatch.GetTimestamp();
        var flexRefusal = await Refusal(() => Flex.Do(step));
        start = TwinTimes.Add("edit in FieldWorks", start);
        if (flexRefusal is null && TwinStep.Parse(step) is ["ws", "add", var code, var type, ..])
            FwLite.NewWritingSystem = await _projects.Flex.GetWritingSystem(code, Enum.Parse<WritingSystemType>(type));
        // FwLite has no allomorphs, so it can't refuse one
        var fwLiteRefusal = kind == "allomorph" ? flexRefusal : await Refusal(() => FwLite.Do(step));
        start = TwinTimes.Add("edit in FwLite", start);
        TwinTimes.AddStep(flexRefusal is not null || fwLiteRefusal is not null);
        _wasRefused = flexRefusal is not null;
        if (flexRefusal is not null || fwLiteRefusal is not null)
        {
            // Then nothing may have changed
            Flex.NothingChanged();
            FwLite.NothingChanged();
            (flexExpected, fwLiteExpected) = (Flex.Shown.Entries, FwLite.Shown.Entries);
            if (flexRefusal is not null) TwinTimes.AddRefusal($"{kind}: {TwinRules.Message(flexRefusal)}");
            if ((TwinRules.Refused(flexRefusal, fwLiteRefusal) ?? (TwinRules.IsMeant(flexRefusal!) ? null : $"both {TwinRules.Reason(flexRefusal)}")) is { } refused)
            {
                Details = $"FieldWorks: {Short(flexRefusal)}\nFwLite: {Short(fwLiteRefusal)}";
                return [new(FindingKind.RefusedByOne, $"{kind}: {refused}")];
            }
        }

        var withLists = kind.Split(' ') is ["rename" or "ws", ..] or ["add" or "delete", "p" or "d" or "t" or "v" or "b"];
        await Flex.Read(withLists);
        start = TwinTimes.Add("read FieldWorks", start);
        await FwLite.Read(withLists);
        start = TwinTimes.Add("read FwLite", start);
        // The lists take most of the time, and only these steps can change them
        var findings = withLists ? Compare(Flex.Shown, FwLite.Shown, FindingKind.TwinsDiffer, kind)
            : Compare(ProjectSnapshot.Empty with { Entries = Flex.Shown.Entries }, ProjectSnapshot.Empty with { Entries = FwLite.Shown.Entries }, FindingKind.TwinsDiffer, kind);
        TwinTimes.Add("compare", start);
        if (findings.Count > 0) return findings;
        foreach (var (side, expected, shown) in new[] { ("FieldWorks", flexExpected, Flex.Shown), ("FwLite", fwLiteExpected, FwLite.Shown) })
        {
            findings = TwinFacts.Compare(FindingKind.EditNotSaved, $"{kind} in {side}", TwinFacts.Of(expected), TwinFacts.Of(shown.Entries), out var wrong);
            if (findings.Count == 0) continue;
            Details = wrong;
            return findings;
        }
        findings = TwinFacts.Compare(FindingKind.BridgeDiffers, kind, TwinFacts.Read(_projects.Cache), TwinFacts.Of(Flex.Shown.Entries, plain: true), out var hidden);
        if (findings.Count == 0 && _hasReversals) findings = await CompareReversals(kind);
        else if (findings.Count > 0) Details = hidden;
        if (findings.Count > 0) return findings;
        if (OrdersOf(FwLite.Shown).FirstOrDefault(s => ordersBefore.TryGetValue(s.Key, out var old) && !old.Intersect(s.Value).SequenceEqual(s.Value.Intersect(old))) is { Value: not null } moved)
        {
            Details = $"{TwinObjects.Name(moved.Key)}: {string.Join(' ', moved.Value.Select(TwinObjects.Name))}";
            return [new(FindingKind.EditNotSaved, $"{kind} in FwLite: domains or translations (order)")];
        }
        return findings;
    }

    private bool _hasReversals;

    private async Task<IReadOnlyList<Finding>> CompareReversals(string when)
    {
        var (flex, fwLite) = (new List<ReversalEntry>(), new List<ReversalEntry>());
        await foreach (var entry in _projects.Flex.GetReversalEntries()) flex.Add(entry);
        await foreach (var entry in _projects.FwLite.GetReversalEntries()) fwLite.Add(entry);
        return Compare(ProjectSnapshot.Empty with { ReversalEntries = [.. flex] }, ProjectSnapshot.Empty with { ReversalEntries = [.. fwLite] }, FindingKind.TwinsDiffer, when);
    }

    // Only FwLite gives them an order
    private static Dictionary<Guid, Guid[]> OrdersOf(ProjectSnapshot shown) => shown.Entries.SelectMany(e => e.Senses)
        .SelectMany(s => s.ExampleSentences.Select(x => (x.Id, x.Translations.Select(t => t.Id).ToArray())).Prepend((s.Id, s.SemanticDomains.Select(d => d.Id).ToArray()))).ToDictionary(o => o.Item1, o => o.Item2);

    private async Task<IReadOnlyList<Finding>> Ask(string step)
    {
        var kind = TwinStep.Parse(step).Kind;
        var (flex, fwLite) = ("", "");
        var start = Stopwatch.GetTimestamp();
        var flexRefusal = await Refusal(async () => flex = await Flex.Ask(step));
        start = TwinTimes.Add("search FieldWorks", start);
        var fwLiteRefusal = await Refusal(async () => fwLite = await FwLite.Ask(step));
        TwinTimes.Add("search FwLite", start);
        TwinTimes.AddStep(flexRefusal is not null);
        Details = $"FieldWorks: {(flexRefusal is null ? flex : Short(flexRefusal))}\nFwLite:     {(fwLiteRefusal is null ? fwLite : Short(fwLiteRefusal))}\n{TwinRules.Print(FwLite.Shown, nameof(ProjectSnapshot.Entries))}";
        if (TwinRules.Refused(flexRefusal, fwLiteRefusal) is { } refused) return [new(FindingKind.RefusedByOne, $"{kind}: {refused}")];
        if (flex == fwLite) return [];
        if (TwinStep.Parse(step) is ["glosses", _, var searched] && flex.Split(' ').Except(fwLite.Split(' ')).Where(row => row.StartsWith('e')).ToArray() is { Length: > 0 } rows
            && rows.All(row => HasAllomorph(row.Split('/')[0], TwinTexts.Text(searched))) && fwLite.Split(' ').Where(row => row.StartsWith('e')).SequenceEqual(flex.Split(' ').Where(row => row.StartsWith('e')).Except(rows))) return [];
        if (step.StartsWith("find ") && await OnlyFoundByAllomorph(step)) return [];
        var what = flex.Split(' ').Order().SequenceEqual(fwLite.Split(' ').Order()) ? "the order" : "what is found";
        return [new(FindingKind.TwinsDiffer, $"{kind}: {what}{TwinStep.Parse(step).ReadKind}")];
    }

    /// <summary>
    /// FieldWorks also finds a word by its allomorphs, which FwLite doesn't have. Then it has to find exactly those words more, and the others in the same order.
    /// </summary>
    private async Task<bool> OnlyFoundByAllomorph(string step)
    {
        // Without a page, a count or an index, all that are found can be compared
        var all = string.Join(", ", step.Split(", ").Where(e => e != "count" && !e.StartsWith("index of ") && !e.StartsWith("from ")));
        // Both leave out what is invisible around it
        var query = TwinTexts.Text(TwinStep.Parse(step)[1]).Trim();
        var (flex, fwLite) = ((await Flex.Ask(all)).Split(' ', StringSplitOptions.RemoveEmptyEntries), (await FwLite.Ask(all)).Split(' ', StringSplitOptions.RemoveEmptyEntries));
        string[] more = [.. flex.Except(fwLite)];
        return more.Length > 0 && flex.Except(more).SequenceEqual(fwLite) && more.All(word => HasAllomorph(word, query));
    }

    private bool HasAllomorph(string word, string query) => _projects.Cache.ServiceLocator.GetInstance<ILexEntryRepository>().GetObject(TwinObjects.Id(word)).AlternateFormsOS
        .Any(form => Flex.WsOf("Vernacular").Any(ws => form.Form.get_String(_projects.Cache.ServiceLocator.WritingSystemManager.Get(ws.WsId.Code).Handle).Text is { } text
            && System.Globalization.CultureInfo.InvariantCulture.CompareInfo.IndexOf(text, query, System.Globalization.CompareOptions.IgnoreCase | System.Globalization.CompareOptions.IgnoreNonSpace) >= 0));

    private async Task ReadAll()
    {
        await Flex.Read(withLists: true);
        await FwLite.Read(withLists: true);
    }

    private IReadOnlyList<Finding> CompareAll(string when) => Compare(Flex.Shown, FwLite.Shown, FindingKind.TwinsDiffer, when);

    private IReadOnlyList<Finding> Compare(ProjectSnapshot flex, ProjectSnapshot fwLite, FindingKind findingKind, string when, bool flexFirst = true, bool bothFlex = false)
    {
        var findings = SnapshotComparison.Compare(findingKind, TwinRules.Comparable(flex, flexFirst), TwinRules.Comparable(fwLite, isFlex: bothFlex));
        if (findings.Count == 0) return findings;
        var part = findings[0].Subject.Split('.', ' ')[0];
        Details = $"FieldWorks: {TwinRules.Print(flex, part)}\nFwLite:     {TwinRules.Print(fwLite, part)}";
        return [.. findings.Select(f => f with { Subject = $"{when}: {f.Subject}" })];
    }

    private async Task<IReadOnlyList<Finding>> CheckEnd()
    {
        if (_isOver) return [];
        await ReadAll();
        if (CompareAll("end") is { Count: > 0 } findings) return findings;
        // It takes as long as twenty steps
        if (Interlocked.Increment(ref _ends) % 5 != 0) return [];
        var before = FwLite.Shown;
        await _projects.FwLiteProject.ReplayHistory();
        await FwLite.Read(withLists: true);
        return Compare(before, FwLite.Shown, FindingKind.ReplayDiffers, "end", flexFirst: false);
    }

    private static string Short(Exception? refusal) => refusal is null ? "done" : string.Join(" ---> ", new[] { refusal, refusal.InnerException }.OfType<Exception>().Select(e => $"{e.GetType().Name} {e.Message}"));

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

    private static readonly ConcurrentDictionary<string, int> Refusals = [];

    public static void AddRefusal(string what) => Refusals.AddOrUpdate(what, 1, (_, count) => count + 1);
    public static string PrintRefusals() => string.Join("\n", Refusals.OrderByDescending(r => r.Value).Select(r => $"{r.Value} {r.Key}"));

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
