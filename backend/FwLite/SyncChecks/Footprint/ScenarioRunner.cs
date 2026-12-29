using System.Diagnostics;
using System.Globalization;
using MiniLcm;
using SyncChecks.Checks;
using SyncChecks.Projects;
using SyncChecks.RawFwData;

namespace SyncChecks.Footprint;

/// <summary>
/// Makes the edit of a scenario and syncs it. Then it syncs twice more: once as usual, and once from the synced state
/// of before the edit, which is what happens after a failed Send/Receive. Neither may change anything.
/// </summary>
public class ScenarioRunner(SyncedProject project, Func<RawProject, Scenario> createScenario, Action<string> log)
{
    /// <summary>Set it to 1 to see values and messages. They can quote the project, so never do that where the output is public.</summary>
    public const string ShowTextVariable = "SYNC_CHECKS_SHOW_TEXT";

    private static readonly bool ShowText = Environment.GetEnvironmentVariable(ShowTextVariable) == "1";

    private readonly List<Finding> _findings = [];
    private readonly Stopwatch _elapsed = Stopwatch.StartNew();
    private string _step = "Setup";

    public async Task<IReadOnlyList<Finding>> Run()
    {
        await using var workspace = new Workspace();
        try
        {
            var (fwLite, flex) = await project.CopyTo(workspace);
            await Run(fwLite, flex);
        }
        catch (EditNotSavedException e)
        {
            _findings.AddRange(e.Findings);
        }
        catch (Exception e)
        {
            log($"{_step}: {(ShowText ? e : e.GetType().Name)}");
            _findings.Add(CrashFinding.From(_step, e));
        }
        log($"Took {_elapsed.Elapsed.TotalSeconds:F0} s");
        return Finding.Sum(_findings);
    }

    private async Task Run(FwLiteProject fwLite, FlexProject flex)
    {
        var scenario = createScenario(flex.ReadFiles());
        if (scenario.InFwLiteProject is { } edit) scenario = scenario with { InFwLite = _ => edit(fwLite) };
        var chosenIds = scenario.ChosenIds.Select(id => id.ToString()).ToHashSet();
        if (scenario.FirstInFwLite is not null || scenario.FirstInFlex is not null)
        {
            _step = "First edit";
            if (scenario.FirstInFwLite is not null) await scenario.FirstInFwLite(fwLite.UserApi);
            if (scenario.FirstInFlex is not null) await flex.Edit(scenario.FirstInFlex);
            _findings.AddRange((await SyncStep.Run(fwLite, flex)).Findings);
        }

        _step = "Edit";
        var filesBefore = flex.ReadFiles();
        var fwLiteBefore = await fwLite.Read();
        if (scenario.InFwLite is not null) await scenario.InFwLite(fwLite.UserApi);
        if (scenario.InFlex is not null) await flex.Edit(scenario.InFlex);
        var editedFwLite = await fwLite.Read();
        var edits = scenario.InFwLite is not null
            ? FwLiteChanges.Between(fwLiteBefore, editedFwLite, chosenIds)
            : RawChanges.Between(filesBefore, flex.ReadFiles(), chosenIds);
        Log("The edit changed", edits);
        var isMissing = scenario.Edited is null ? edits.Count == 0 && scenario is not { InFwLite: null, InFlex: null } and not { About: [] } : !edits.Any(e => IsSame(e, scenario.Edited));
        if (isMissing)
        {
            _findings.Add(new(FindingKind.NothingToActOn, scenario.Edited?.SubjectWithoutWritingSystem ?? ""));
            return;
        }

        _step = "Sync";
        var stateBefore = await File.ReadAllBytesAsync(flex.SyncedStatePath);
        var sync = await SyncStep.Run(fwLite, flex);
        _findings.AddRange(sync.Findings);
        var synced = await fwLite.Read();
        var flexChanges = RawChanges.Between(sync.FlexBefore, sync.FlexAfter, chosenIds);
        var fwLiteChanges = FwLiteChanges.Between(editedFwLite, synced, chosenIds);
        Log("Sync changed FLEx", flexChanges);
        Log("Sync changed FwLite", fwLiteChanges);
        log($"Sync stored: {string.Join(", ", sync.StoredChanges)}");
        if (scenario.About is not null)
        {
            JudgeWholeProject(scenario, scenario.About, sync, flexChanges, fwLiteChanges, await ChangesOfControl(scenario, chosenIds) ?? []);
        }
        else
        {
            await JudgeFlex(scenario, chosenIds, filesBefore, [.. flexChanges.Where(c => scenario.Expected is not null
            || (!FollowsRemovedComponent(c, sync.FlexBefore, sync.FlexAfter) && !FollowsCreatedOrDeletedReference(c, sync.FlexBefore, sync.FlexAfter)))]);
            JudgeFwLite(scenario, fwLiteChanges, sync.StoredChanges);
        }
        _findings.AddRange(Ownership.FindNewBreaks(sync.FlexBefore, sync.FlexAfter));
        _findings.AddRange(SnapshotComparison.Compare(FindingKind.SidesDiffer, synced, sync.FlexRead));
        _findings.AddRange(EqualOrders(synced));

        _step = "Second sync";
        var second = await SyncStep.Run(fwLite, flex);
        _findings.AddRange(second.Findings);
        _findings.AddRange(second.StoredChanges.Select(c => new Finding(FindingKind.SecondSyncNotEmpty, c.Key, c.Value)));
        _findings.AddRange(RawChanges.Between(second.FlexBefore, second.FlexAfter, chosenIds).Select(c => new Finding(FindingKind.SecondSyncNotEmpty, c.SubjectWithoutWritingSystem)));

        _step = "Retry";
        var secondRead = await fwLite.Read();
        await File.WriteAllBytesAsync(flex.SyncedStatePath, stateBefore);
        var retry = await SyncStep.Run(fwLite, flex);
        // Deleting something again that is already gone counts as a change, but does what it should
        _findings.AddRange(retry.Findings.Where(f => f.Kind != FindingKind.CountMismatch || !f.Subject.Contains(SyncStep.ReportedButMadeNone)));
        var fwLiteRetryChanges = FwLiteChanges.Between(secondRead, await fwLite.Read(), chosenIds);
        var flexRetryChanges = RawChanges.Between(retry.FlexBefore, retry.FlexAfter, chosenIds);
        Log("The retry changed FwLite", fwLiteRetryChanges);
        Log("The retry changed FLEx", flexRetryChanges);
        _findings.AddRange(fwLiteRetryChanges.Select(c => new Finding(FindingKind.ChangedByRetry, $"FwLite {c.SubjectWithoutWritingSystem}")));
        _findings.AddRange(flexRetryChanges.Select(c => new Finding(FindingKind.ChangedByRetry, $"FLEx {c.SubjectWithoutWritingSystem}")));
    }

    // Whether FwLite keeps text composed or decomposed is for the checks after the sync to judge
    private static bool IsSame(ObjectChange x, ObjectChange y) => x with { Value = x.Value.Normalize() } == y with { Value = y.Value.Normalize() };

    private async Task JudgeFlex(Scenario scenario, IReadOnlySet<string> chosenIds, RawProject before, IReadOnlyList<ObjectChange> changes)
    {
        var problems = scenario is { InFwLite: not null, Expected: null }
            ? [.. changes.Where(IsUnseenDamage).Except(scenario.ExpectedUnseen(before)).Select(c => (new Finding(FindingKind.Damaged, c.SubjectWithoutWritingSystem), (ObjectChange?)c))]
            : Compare(scenario.InFwLite is null ? [] : scenario.Expected ?? [], changes);
        if (await ChangesOfControl(scenario, chosenIds) is { } changedByLiblcm)
        {
            problems = [.. problems.Where(p => p.Change is null || !changedByLiblcm.Contains(p.Change))];
        }
        _findings.AddRange(problems.Select(p => p.Finding));
    }

    private async Task<IReadOnlyList<ObjectChange>?> ChangesOfControl(Scenario scenario, IReadOnlySet<string> chosenIds)
    {
        if (scenario.ControlInFlex is null) return null;
        await using var workspace = new Workspace();
        var (_, control) = await project.CopyTo(workspace);
        if (scenario.FirstInFlex is not null) await control.Edit(scenario.FirstInFlex);
        if (scenario.InFlex is not null) await control.Edit(scenario.InFlex);
        var before = control.ReadFiles();
        await control.Edit(scenario.ControlInFlex);
        var changes = RawChanges.Between(before, control.ReadFiles(), chosenIds);
        Log("liblcm alone changed", changes);
        return changes;
    }

    // What FwLite supports in the objects that the edit is about is compared between the two sides, and with what FwLite had before the sync
    private void JudgeWholeProject(Scenario scenario, IReadOnlyList<string> about, SyncStepResult sync, IReadOnlyList<ObjectChange> flexChanges, IReadOnlyList<ObjectChange> fwLiteChanges, IReadOnlyList<ObjectChange> control)
    {
        var expected = scenario.Differences(sync.FlexBefore).ToList();
        foreach (var change in flexChanges.Except(control))
        {
            // A new object belongs to its owner, which lists it, and that is a change of the owner
            if (change.Id.StartsWith(ObjectChange.NewId(""))) continue;
            if (!IsAbout(change.Id)) Report(Side.Sync, $"{change.SubjectWithoutWritingSystem} of another word", change);
            else if (IsUnseenDamage(change) && !scenario.UnseenIn.Contains(change.SubjectWithoutWritingSystem)) Report(Side.Sync, change.SubjectWithoutWritingSystem, change);
        }
        // What FLEx would have changed too, but sync didn't
        foreach (var change in control.Except(flexChanges)) Report(Side.OnlyFlex, $"{change.SubjectWithoutWritingSystem} (only in FLEx)", change);
        foreach (var (id, before) in sync.FlexBefore.Objects)
        {
            if (sync.FlexAfter.Objects.TryGetValue(id, out var after) && DateOf(after) < DateOf(before)) _findings.Add(new(FindingKind.Damaged, $"{after.Class}.DateModified (earlier)"));
        }
        foreach (var change in fwLiteChanges.Where(c => scenario.InFlex is null || !IsInFwLiteObject(c)))
            Report(Side.FwLite, $"FwLite {change.SubjectWithoutWritingSystem}", change);
        foreach (var missing in expected)
        {
            _findings.Add(new(FindingKind.NotApplied, $"{missing.Change.SubjectWithoutWritingSystem} ({missing.Side})"));
            log($"  expected, but not there: {missing.Side} {missing.Change.Subject} of {missing.Change.Id}{(ShowText ? $": {missing.Change.Value}" : "")}");
        }

        void Report(Side side, string subject, ObjectChange change)
        {
            if (expected.Find(d => d.Side == side && d.Change == change) is { } known && expected.Remove(known)) return;
            _findings.Add(new(FindingKind.Damaged, subject));
            log($"  not expected: {side} {change.Subject} of {change.Id}{(ShowText ? $": {change.Value}" : "")}");
        }

        bool IsAbout(string id)
        {
            for (string? current = id; current is not null; current = (sync.FlexBefore.Objects.GetValueOrDefault(current) ?? sync.FlexAfter.Objects.GetValueOrDefault(current))?.OwnerId)
                if (about.Contains(current)) return true;
            // It may have been in one of them only before or only after the sync
            return sync.FlexAfter.Objects.GetValueOrDefault(id)?.OwnerId is { } owner && sync.FlexBefore.Objects.GetValueOrDefault(id)?.OwnerId != owner && IsAbout(owner);
        }

        bool IsInFwLiteObject(ObjectChange change) => change.Id.StartsWith(ObjectChange.NewId("")) || about.Any(id => change.Id.Contains(id)) || IsAbout(change.Id);

        static DateTime? DateOf(RawObject obj) => DateTime.TryParse(obj.Value("DateModified"), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var date) ? date : null;
    }

    // liblcm hides a complex form under a component that is taken out of it, as in FLEx
    private static bool FollowsRemovedComponent(ObjectChange change, RawProject before, RawProject after)
    {
        const string shown = "ShowComplexFormsIn", components = "ComponentLexemes";
        if (change.Subject != $"LexEntryRef.{shown}" || !before.Objects.TryGetValue(change.Id, out var old) || !after.Objects.TryGetValue(change.Id, out var current)) return false;
        var removed = old.References(components).Except(current.References(components)).ToHashSet();
        return removed.Count > 0 && current.References(shown).SequenceEqual(old.References(shown).Where(id => !removed.Contains(id)));
    }

    // A link that is created or deleted in FwLite creates or deletes a reference, also in the other entry when that is the variant.
    // Whether it's the right one is for comparing the two sides to find.
    private static bool FollowsCreatedOrDeletedReference(ObjectChange change, RawProject before, RawProject after)
    {
        const string references = "EntryRefs";
        if (change.Subject != $"LexEntry.{references}" || !before.Objects.TryGetValue(change.Id, out var old) || !after.Objects.TryGetValue(change.Id, out var current)) return false;
        return old.References(references).Where(after.Objects.ContainsKey).SequenceEqual(current.References(references).Where(before.Objects.ContainsKey));
    }

    // If FwLite supports it, comparing the two sides finds the damage. A new object needs more than FwLite knows of.
    private static bool IsUnseenDamage(ObjectChange change) =>
        FwLiteSupport.Of(change.SubjectWithoutWritingSystem.Split(" (")[0]) != Support.Supported && !change.Id.StartsWith(ObjectChange.NewId(""));

    private void JudgeFwLite(Scenario scenario, IReadOnlyList<ObjectChange> changes, IReadOnlyDictionary<string, int> stored)
    {
        if (scenario is { InFwLite: null, Expected: null }) return;
        _findings.AddRange(Compare(scenario.InFwLite is null ? scenario.Expected! : scenario.ExpectedInFwLite, changes)
            .Select(p => p.Finding with { Subject = $"FwLite {p.Finding.Subject}" }));
        foreach (var type in stored.Keys.Union(scenario.StoredChanges.Keys))
        {
            var (expected, found) = (scenario.StoredChanges.GetValueOrDefault(type), stored.GetValueOrDefault(type));
            if (found != expected) _findings.Add(new(FindingKind.StoredChangesDiffer, $"{type}, expected {expected}", found));
        }
    }

    // Such a list looks right as long as whatever decides between the two happens to do so in the right way
    private static IEnumerable<Finding> EqualOrders(ProjectSnapshot fwLite)
    {
        var senses = fwLite.Entries.SelectMany(e => e.Senses).ToArray();
        return
        [
            .. Equal("Entry.Senses", fwLite.Entries.Select(e => e.Senses.Select(s => s.Order))),
            .. Equal("Entry.Components", fwLite.Entries.Select(e => e.Components.Select(c => c.Order))),
            .. Equal("Sense.ExampleSentences", senses.Select(s => s.ExampleSentences.Select(e => e.Order))),
            .. Equal("Sense.Pictures", senses.Select(s => s.Pictures.Select(p => p.Order))),
            .. Equal("WritingSystems.Vernacular", [fwLite.WritingSystems.Vernacular.Select(ws => ws.Order)]),
            .. Equal("WritingSystems.Analysis", [fwLite.WritingSystems.Analysis.Select(ws => ws.Order)]),
        ];

        static IEnumerable<Finding> Equal(string list, IEnumerable<IEnumerable<double>> lists)
        {
            var count = lists.Count(orders => orders.GroupBy(o => o).Any(g => g.Count() > 1));
            return count == 0 ? [] : [new(FindingKind.EqualOrder, list, count)];
        }
    }

    /// <summary>Change is the one that wasn't expected, if it is about one.</summary>
    private static IReadOnlyList<(Finding Finding, ObjectChange? Change)> Compare(IReadOnlyList<ObjectChange> expected, IReadOnlyList<ObjectChange> changes)
    {
        var missing = expected.ToList();
        var unexpected = changes.Where(change => !missing.Remove(change)).ToList();
        var problems = new List<(Finding, ObjectChange?)>();
        foreach (var change in unexpected)
        {
            var isWrongValue = missing.Find(m => m.Id == change.Id && m.Subject == change.Subject) is { } match && missing.Remove(match);
            problems.Add((new(isWrongValue ? FindingKind.WrongValue : FindingKind.Damaged, change.SubjectWithoutWritingSystem), change));
        }
        problems.AddRange(missing.Select(m => (new Finding(FindingKind.NotApplied, m.SubjectWithoutWritingSystem), (ObjectChange?)null)));
        return problems;
    }

    private void Log(string title, IReadOnlyList<ObjectChange> changes)
    {
        log($"{title}: {(changes.Count == 0 ? "nothing" : "")}");
        foreach (var change in changes.Take(150)) log($"  {change.Subject} of {change.Id}{(ShowText ? $": {change.Value}" : "")}");
    }
}
