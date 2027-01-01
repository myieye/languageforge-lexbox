using SyncChecks.Checks;
using SyncChecks.Projects;
using SyncChecks.RawFwData;
using SyncChecks.Upgrade;

namespace SyncChecks.Replay;

/// <summary>Other ways through a chain that <see cref="ChainRun"/> has made. They have to arrive at the same place.</summary>
public sealed class ChainDetours(ProjectHistory history, IReadOnlyList<string> commits, string chainFolder)
{
    private readonly IReadOnlyDictionary<int, string> _saved = ChainRun.AllSaved(chainFolder);

    /// <summary>The steps after which the chain was kept</summary>
    public IReadOnlyList<int> Saved => [.. _saved.Keys.Order()];

    /// <summary>Syncs straight from one commit to a later one. FwLite must then have what it has after all the syncs between them.</summary>
    public async Task<IReadOnlyList<Finding>> Skip(int from, int to)
    {
        await using var workspace = new Workspace();
        var (fwLite, start) = await Open(workspace, from, "skipping");
        var flex = await CheckOut(workspace, to);
        File.Move(start.SyncedStatePath, flex.SyncedStatePath);
        var step = await SyncStep.Run(fwLite, flex);
        var expected = await workspace.AddFwLiteProject("expected", Path.Combine(_saved[to], ChainRun.DatabaseFile));
        return Finding.Sum([.. step.Findings, .. ChainRun.DamageIn(step), .. SnapshotComparison.Compare(FindingKind.DevicesDiffer, await expected.Read(), step.FwLiteRead)]);
    }

    /// <summary>
    /// Brings the commits that the syncs wrote to the FwLite project of an earlier commit in portions, and syncs each portion into the FLEx project of that commit.
    /// Each time FLEx must have what its users had made by then, by the rules for the way back in <see cref="ReplayScenario"/>.
    /// </summary>
    /// <param name="ends">The last step of each portion</param>
    public async Task TurnRound(int from, IReadOnlyList<int> ends, Action<string> report)
    {
        var steps = (await ChainRun.LastSaved(chainFolder))!.Value.Steps;
        var stepOf = steps.SelectMany(s => s.NewCommits.Select(id => (Id: id.ToString().ToUpperInvariant(), s.Index))).ToDictionary(x => x.Id, x => x.Index);
        var written = (await StoredHistory.Read(Path.Combine((await ChainRun.LastSaved(chainFolder))!.Value.Folder, ChainRun.DatabaseFile)))
            .Where(c => stepOf.ContainsKey(c.Id.ToUpperInvariant())).ToLookup(c => stepOf[c.Id.ToUpperInvariant()]);

        await using var workspace = new Workspace();
        var (fwLite, flex) = await Open(workspace, from, "turned");
        var origin = flex.ReadFiles();
        IReadOnlyList<Finding> carried = [];
        IReadOnlyList<string> shown = [];
        var done = from;
        foreach (var end in ends)
        {
            var portion = Enumerable.Range(done + 1, end - done).SelectMany(i => written[i]).ToArray();
            var findings = new List<Finding>();
            IReadOnlyList<string> details = [];
            try
            {
                var target = await ReadFiles(end);
                await fwLite.ReceiveCommits(StoredHistory.ToJson(portion));
                var received = await fwLite.Read();
                var back = await SyncStep.Run(fwLite, flex);
                findings.AddRange(back.Findings);
                findings.AddRange(back.StoredChanges.Where(c => c.Key != FwLiteProject.SortingRulesChange).Select(c => new Finding(FindingKind.Echo, $"Backward, {c.Key}", c.Value)));
                findings.AddRange(SortingRules.Judge(received, back, out _));
                // From the first commit on, so that an object that the sync made under another id stays one that is new
                var comparison = RawComparison.Compare(origin, target, back.FlexAfter);
                findings.AddRange(comparison.Findings);
                details = comparison.Details;
                var again = await SyncStep.Run(fwLite, flex);
                findings.AddRange(again.StoredChanges.Select(c => new Finding(FindingKind.SecondSyncNotEmpty, $"Backward again, {c.Key}", c.Value)));
                if (again.ChangedFlex) findings.Add(new(FindingKind.SecondSyncNotEmpty, "Backward again, FLEx files"));
            }
            catch (Exception e)
            {
                findings.Add(CrashFinding.From("Backward", e));
                await File.WriteAllTextAsync(Path.Combine(TestData.CacheFolder, $"chain-crash-back-{commits[end]}.txt"), e.ToString());
            }
            var now = Finding.Sum(findings);
            var knownHere = commits.Skip(from + 1).Take(end - from).Select(RevisionPair.ScenarioOf).ToHashSet();
            var byKnown = now.Except(carried).ToLookup(f => ReplayKnownFailures.All.Any(k => k.Kind == f.Kind && k.Subject == f.Subject && k.Scenarios.Keys.Any(knownHere.Contains)));
            report($"{done + 1}-{end}\t{commits[end]}\t{portion.Length} commits\t{(byKnown[false].Any() ? $"NEW {string.Join("; ", byKnown[false])}" : "ok")}"
                + $"{(byKnown[true].Any() ? $"\tas in replay: {string.Join("; ", byKnown[true])}" : "")}{(carried.Except(now).Any() ? $"\tgone: {string.Join("; ", carried.Except(now))}" : "")}");
            if (Environment.GetEnvironmentVariable(ReplayTests.ShowObjectsVariable) == "1") foreach (var detail in details.Except(shown)) report($"  {detail}");
            shown = [.. details];
            carried = now;
            done = end;
        }

        async Task<RawProject> ReadFiles(int step)
        {
            var real = await CheckOut(workspace, step, "real");
            var files = real.ReadFiles();
            // Tells this workspace which files the recordings and pictures are, as the server's table of files does. Without that, sync can't bring them to FLEx.
            using (var flexApi = real.Open()) await flexApi.TakeProjectSnapshot();
            await real.CloseAndWaitUntilWritten();
            Directory.Delete(real.Project.ProjectFolder, true);
            return files;
        }
    }

    private Task<FlexProject> CheckOut(Workspace workspace, int step, string name = "at") =>
        workspace.AddFlexProject($"{name}-{commits[step]}", project => history.CheckOut(commits[step], project));

    private async Task<(FwLiteProject FwLite, FlexProject Flex)> Open(Workspace workspace, int step, string code)
    {
        var flex = await CheckOut(workspace, step);
        File.Copy(Path.Combine(_saved[step], ChainRun.SyncedStateFile), flex.SyncedStatePath);
        return (await workspace.AddFwLiteProject(code, Path.Combine(_saved[step], ChainRun.DatabaseFile)), flex);
    }
}
