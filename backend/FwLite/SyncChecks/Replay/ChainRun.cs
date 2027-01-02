using System.Diagnostics;
using System.Text.Json;
using SyncChecks.Checks;
using SyncChecks.Projects;
using SyncChecks.RawFwData;

namespace SyncChecks.Replay;

/// <param name="Commits">In order. The first one is imported, and the others are synced into that same FwLite project.</param>
/// <param name="CheckEvery">How many steps lie between two full checks: a fresh import, a second sync, a replay of the history and a new download</param>
/// <param name="OnlyAtInterval">Doesn't make another full check when the sides differ in a new way, which takes longer and only says sooner what the next one finds</param>
/// <param name="Folder">Keeps the FwLite project, the synced state and the results, so that the next run goes on from there. None for a run in one go.</param>
public record ChainPlan(IReadOnlyList<string> Commits, int CheckEvery, string? Folder = null, bool OnlyAtInterval = false);

/// <param name="Findings">Only what the step before didn't have already, or had another number of</param>
/// <param name="Gone">What the step before had and this one doesn't</param>
/// <param name="NewCommits">The commits that this sync added to FwLite's history</param>
public record ChainStep(int Index, string Commit, IReadOnlyList<Finding> Findings, IReadOnlyList<Finding> Gone, int StoredChanges, bool FullCheck, double Seconds, IReadOnlyList<Guid> NewCommits)
{
    public override string ToString() =>
        $"{Index}\t{Commit}\t{Seconds:F0}s\t{StoredChanges} changes{(FullCheck ? "\tfull check" : "")}\t{(Findings.Count == 0 ? "ok" : $"NEW {string.Join("; ", Findings)}")}{(Gone.Count == 0 ? "" : $"\tgone: {string.Join("; ", Gone)}")}";
}

/// <summary>
/// Syncs many FLEx commits one after another into one FwLite project, as FwHeadless does over the years, and looks for damage that builds up.
/// A difference from FLEx that stays is reported once, at its first commit.
/// </summary>
public sealed class ChainRun(ProjectHistory history, ChainPlan plan, Action<string> report)
{
    private sealed record State(int Next, List<Finding> Carried, List<Finding> AfterImport, List<ChainStep> Steps, int FullChecksUntil);

    private State _state = null!;

    public IReadOnlyList<ChainStep> Steps => _state.Steps;
    public bool IsFinished => _state.Next >= plan.Commits.Count;

    private const string StateFile = "state.json";
    public const string DatabaseFile = "project.sqlite";
    public const string SyncedStateFile = "synced.json";

    /// <param name="time">Stops after the first step that ends later than this</param>
    public async Task Run(TimeSpan? time = null)
    {
        var watch = Stopwatch.StartNew();
        // A workspace keeps every project open that was opened in it
        do
        {
            await using var workspace = new Workspace();
            var fwLite = await Start(workspace);
            var start = _state.Next;
            var wentBack = false;
            while (!IsFinished && (plan.Folder is null || _state.Next == start || (_state.Next - 1) % plan.CheckEvery != 0) && !IsOver())
            {
                if (wentBack = !await Step(workspace, fwLite)) break;
            }
            if (!wentBack) await Save(fwLite);
        } while (!IsFinished && !IsOver());

        bool IsOver() => watch.Elapsed >= time;
    }

    private FlexProject _flex = null!;

    private async Task<FwLiteProject> Start(Workspace workspace)
    {
        if (await LastSavedState(plan.Folder) is { } saved)
        {
            _state = saved.State;
            _flex = await CheckOut(workspace, plan.Commits[_state.Next - 1]);
            File.Copy(Path.Combine(saved.Folder, SyncedStateFile), _flex.SyncedStatePath);
            return await workspace.AddFwLiteProject("chain", Path.Combine(saved.Folder, DatabaseFile));
        }
        _flex = await CheckOut(workspace, plan.Commits[0]);
        var fwLite = await workspace.Import(_flex, "chain");
        using var flexApi = _flex.Open();
        var sides = SnapshotComparison.Compare(FindingKind.SidesDiffer, await flexApi.TakeProjectSnapshot(), await fwLite.Read());
        await _flex.CloseAndWaitUntilWritten();
        _state = new(1, [], [.. sides], [], 0);
        await Save(fwLite);
        report($"0\t{plan.Commits[0]}\timported\t{string.Join("; ", sides)}");
        return fwLite;
    }

    private Task<FlexProject> CheckOut(Workspace workspace, string commit) =>
        workspace.AddFlexProject($"at-{commit}", project => history.CheckOut(commit, project));

    /// <returns>False if the run has gone back to look for the first bad commit</returns>
    private async Task<bool> Step(Workspace workspace, FwLiteProject fwLite)
    {
        var watch = Stopwatch.StartNew();
        var commit = plan.Commits[_state.Next];
        var findings = new List<Finding>();
        var next = await CheckOut(workspace, commit);
        // The same FLEx project, later on
        File.Move(_flex.SyncedStatePath, next.SyncedStatePath);
        Directory.Delete(_flex.Project.ProjectFolder, true);
        _flex = next;
        var known = (await StoredCommitIds(fwLite)).ToHashSet();
        var stored = 0;
        var fullCheck = false;
        try
        {
            var step = await SyncStep.Run(fwLite, _flex);
            stored = step.StoredChanges.Values.Sum();
            findings.AddRange(step.Findings);
            var sides = SnapshotComparison.Compare(FindingKind.SidesDiffer, step.FlexRead, step.FwLiteRead);
            findings.AddRange(DamageIn(step));

            var newlyDifferent = sides.Except(_state.AfterImport).Except(_state.Carried).Any();
            var atInterval = _state.Next % plan.CheckEvery == 0 || _state.Next == plan.Commits.Count - 1;
            fullCheck = newlyDifferent && !plan.OnlyAtInterval || atInterval || _state.Next <= _state.FullChecksUntil;
            if (fullCheck)
            {
                var onlyFullCheck = await CheckInFull(fwLite, step);
                var newlyFound = onlyFullCheck.Except(_state.Carried).ToArray();
                // Something went wrong since the last full check, so repeat those steps with a full check after each
                if (newlyFound.Length > 0 && atInterval && _state.Next > _state.FullChecksUntil && plan.CheckEvery > 1 && await LastSavedState(plan.Folder) is { } saved && saved.State.Next < _state.Next)
                {
                    report($"{_state.Next}\t{commit}\tgoing back to find the first bad commit of: {string.Join("; ", newlyFound)}");
                    await WriteState(saved.Folder, saved.State with { FullChecksUntil = _state.Next });
                    return false;
                }
                findings.AddRange(onlyFullCheck);
            }
            // Nobody looked, so they may still be there
            else findings.AddRange(_state.Carried.Where(f => OnlyInFullCheck.Contains(f.Kind)));
            findings.AddRange(sides.Except(_state.AfterImport));
        }
        catch (Exception e)
        {
            findings.Add(CrashFinding.From(fullCheck ? "Full check" : "Sync", e));
            // The message can quote the project, so it stays in the cache
            await File.WriteAllTextAsync(Path.Combine(TestData.CacheFolder, $"chain-crash-{commit}.txt"), e.ToString());
        }

        var now = Finding.Sum(findings).ToList();
        var result = new ChainStep(_state.Next, commit, [.. now.Except(_state.Carried)], [.. _state.Carried.Except(now)], stored, fullCheck, watch.Elapsed.TotalSeconds,
            [.. (await StoredCommitIds(fwLite)).Where(id => !known.Contains(id))]);
        _state = _state with { Next = _state.Next + 1, Carried = now, Steps = [.. _state.Steps, result] };
        report(result.ToString());
        return true;
    }

    private static readonly FindingKind[] OnlyInFullCheck = [FindingKind.DiffersFromImport, FindingKind.SecondSyncNotEmpty, FindingKind.ReplayDiffers, FindingKind.DevicesDiffer, FindingKind.SearchIndexDiffers];

    /// <summary>By the rules of <see cref="ReplayScenario"/> for the way from FLEx to FwLite</summary>
    public static IEnumerable<Finding> DamageIn(SyncStepResult step)
    {
        var damage = RawComparison.FindDamage(step.FlexBefore, step.FlexAfter, null, out var onlyCorrectsHomographNumbers)
            // FLEx can leave wrong homograph numbers. Replay allows this only if nothing else changed, but here a writing system can come back in each step.
            .Where(f => f.Subject != RawComparison.CorrectedHomographNumber);
        return step.ChangedFlex && !onlyCorrectsHomographNumbers ? [.. damage, new(FindingKind.Echo, "Forward, FLEx files")] : damage;
    }

    private async Task<IReadOnlyList<Finding>> CheckInFull(FwLiteProject fwLite, SyncStepResult step)
    {
        var findings = new List<Finding>();
        var watch = Stopwatch.StartNew();
        await using var workspace = new Workspace();
        await using var copies = new Workspace();
        await using var downloads = new Workspace(configureHarmony: ProjectTables.KeepEverySnapshot);

        // The files as FLEx left them, and not as the sync did
        var untouched = await CheckOut(workspace, plan.Commits[_state.Next]);
        var import = await (await workspace.Import(untouched, "fresh")).Read();
        var differences = SnapshotComparison.Compare(FindingKind.DiffersFromImport, import, step.FwLiteRead);
        // FLEx can leave wrong homograph numbers, which an import takes over and a sync corrects on both sides
        var corrected = RawComparison.FindDamage(step.FlexBefore, step.FlexAfter).SingleOrDefault(f => f.Subject == RawComparison.CorrectedHomographNumber)?.Count ?? 0;
        findings.AddRange(differences.Except([new(FindingKind.DiffersFromImport, "Entries.HomographNumber", corrected)]));
        // What an import leaves different on the two sides doesn't come from the chain
        using (var flexApi = untouched.Open())
            _state = _state with { AfterImport = [.. SnapshotComparison.Compare(FindingKind.SidesDiffer, await flexApi.TakeProjectSnapshot(), import)] };
        await untouched.CloseAndWaitUntilWritten();
        var importing = Lap();

        var database = fwLite.Api.Project.DbPath;
        findings.AddRange(await SearchIndex.FindDifferences(database, step.FwLiteRead));
        var tables = await ProjectTables.Read(database);
        var replayed = await copies.AddCopy(fwLite);
        await replayed.ReplayHistory();
        var replaying = Lap();
        var download = await downloads.Download("download", await fwLite.AllCommits());
        var expected = await ProjectTables.Read(download.Api.Project.DbPath);
        findings.AddRange(tables.CompareWith(expected, FindingKind.DevicesDiffer));
        findings.AddRange((await ProjectTables.Read(replayed.Api.Project.DbPath)).CompareWith(expected, FindingKind.ReplayDiffers));
        var downloading = Lap();

        // In a copy, so that a fault in it doesn't reach the next steps
        var flex = copies.AddCopy(_flex);
        var again = await SyncStep.Run(replayed, flex);
        findings.AddRange(again.StoredChanges.Select(c => new Finding(FindingKind.SecondSyncNotEmpty, $"Forward again, {c.Key}", c.Value)));
        if (again.ChangedFlex) findings.Add(new(FindingKind.SecondSyncNotEmpty, "Forward again, FLEx files"));
        report($"  full check: import {importing:F0}s, replay {replaying:F0}s, download {downloading:F0}s, second sync {Lap():F0}s");
        return Finding.Sum(findings);

        double Lap()
        {
            var seconds = watch.Elapsed.TotalSeconds;
            watch.Restart();
            return seconds;
        }
    }

    private static async Task<IEnumerable<Guid>> StoredCommitIds(FwLiteProject fwLite) =>
        (await Upgrade.StoredHistory.ReadRows(fwLite.Api.Project.DbPath, "SELECT Id FROM Commits ORDER BY DateTime, Counter, Id")).Select(row => Guid.Parse(row["Id"]!.ToString()));

    /// <summary>Keeps the run as it is now. Each time in a folder of its own, which counts only once it has the state file.</summary>
    private async Task Save(FwLiteProject fwLite)
    {
        if (plan.Folder is null) return;
        var folder = Path.Combine(plan.Folder, $"at-{_state.Next - 1:D4}");
        if (Directory.Exists(folder)) Directory.Delete(folder, true);
        Directory.CreateDirectory(folder);
        await fwLite.CopyTo(Path.Combine(folder, DatabaseFile));
        File.Copy(_flex.SyncedStatePath, Path.Combine(folder, SyncedStateFile));
        await WriteState(folder, _state);
    }

    private static Task WriteState(string folder, State state) => File.WriteAllTextAsync(Path.Combine(folder, StateFile), JsonSerializer.Serialize(state));

    /// <summary>The steps after which the state of a chain was kept, and where.</summary>
    public static IReadOnlyDictionary<int, string> AllSaved(string chainFolder) => !Directory.Exists(chainFolder) ? new Dictionary<int, string>()
        : Directory.GetDirectories(chainFolder, "at-*").Where(f => File.Exists(Path.Combine(f, StateFile))).ToDictionary(f => int.Parse(Path.GetFileName(f)[3..]));

    /// <summary>The newest state of a chain that was kept, and the steps that led to it.</summary>
    public static async Task<(string Folder, IReadOnlyList<ChainStep> Steps)?> LastSaved(string chainFolder, int atMost = int.MaxValue) =>
        await LastSavedState(chainFolder, atMost) is { } saved ? (saved.Folder, saved.State.Steps) : null;

    private static async Task<(string Folder, State State)?> LastSavedState(string? chainFolder, int atMost = int.MaxValue)
    {
        if (chainFolder is null || AllSaved(chainFolder).Where(s => s.Key <= atMost).OrderByDescending(s => s.Key).Select(s => s.Value).FirstOrDefault() is not { } folder) return null;
        return (folder, JsonSerializer.Deserialize<State>(await File.ReadAllTextAsync(Path.Combine(folder, StateFile)))!);
    }
}
