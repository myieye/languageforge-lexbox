using MiniLcm;
using MiniLcm.Models;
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
    /// <returns>
    /// Explained: the writing systems of #3204, which FLEx hid or removed in between. All that may differ because of them is that sync gives them back to FLEx,
    /// and that each way keeps those that FwLite had seen on it.
    /// </returns>
    public async Task<(IReadOnlyList<Finding> Unexplained, IReadOnlyList<string> Explained)> Skip(int from, int to)
    {
        await using var workspace = new Workspace();
        var (fwLite, start) = await Open(workspace, from, "skipping");
        var flex = await CheckOut(workspace, to);
        File.Move(start.SyncedStatePath, flex.SyncedStatePath);
        var before = (await fwLite.Read()).WritingSystems;
        var step = await SyncStep.Run(fwLite, flex);
        var stepByStep = await (await workspace.AddFwLiteProject("expected", Path.Combine(_saved[to], ChainRun.DatabaseFile))).Read();

        // By list, because FLEx can hide one in only one of them
        var keptVernacular = Kept(before.Vernacular, stepByStep.WritingSystems.Vernacular, "CurVernWss");
        var keptAnalysis = Kept(before.Analysis, stepByStep.WritingSystems.Analysis, "CurAnalysisWss");
        var comparison = RawComparison.Compare(step.FlexBefore, step.FlexBefore, step.FlexAfter);
        var findings = new List<Finding>(step.Findings);
        findings.AddRange(comparison.ByObject.Where(f => f.Subject != RawComparison.CorrectedHomographNumber && !IsAboutKept(f)).Select(f => new Finding(f.Kind, f.Subject)));
        if (step.ChangedFlex && comparison.ByObject.Count == 0) findings.Add(new(FindingKind.Echo, "Forward, FLEx files"));
        findings.AddRange(SnapshotComparison.Compare(FindingKind.DevicesDiffer, Without(stepByStep), Without(step.FwLiteRead)));
        return (Finding.Sum(findings), [.. keptVernacular.Union(keptAnalysis).Order(StringComparer.Ordinal)]);

        bool IsAboutKept((FindingKind Kind, string Subject, string Object) finding)
        {
            if (finding.Kind != FindingKind.Damaged) return false;
            if (finding.Subject.StartsWith($"{RawProject.SharedSettingsClass}.")) return finding.Object.Split(' ')[^1] is var ws && (keptVernacular.Contains(ws) || keptAnalysis.Contains(ws));
            if (finding.Subject.Split('.') is not ["LangProject", var list] || list is not ("VernWss" or "CurVernWss" or "AnalysisWss" or "CurAnalysisWss")) return false;
            var kept = list.EndsWith("VernWss") ? keptVernacular : keptAnalysis;
            var (was, now) = (List(step.FlexBefore, list), List(step.FlexAfter, list));
            return was.SequenceEqual(now.Where(code => was.Contains(code) || !kept.Contains(code)));
        }

        ProjectSnapshot Without(ProjectSnapshot snapshot) => snapshot with
        {
            WritingSystems = new WritingSystems
            {
                Vernacular = [.. snapshot.WritingSystems.Vernacular.Where(ws => !keptVernacular.Contains(ws.WsId.Code))],
                Analysis = [.. snapshot.WritingSystems.Analysis.Where(ws => !keptAnalysis.Contains(ws.WsId.Code))],
            },
        };

        HashSet<string> Kept(WritingSystem[] atStart, WritingSystem[] stepwise, string list) =>
            [.. atStart.Concat(stepwise).Select(ws => ws.WsId.Code).Except(List(step.FlexBefore, list))];
        static string[] List(RawProject flex, string list) => flex.All("LangProject").Single().Value(list).Split(' ', StringSplitOptions.RemoveEmptyEntries);
    }

    /// <summary>Compares a kept state with a replay of its history and with a new download, table by table.</summary>
    public static async Task<IReadOnlyList<Finding>> CheckAgain(string database)
    {
        await using var workspace = new Workspace();
        await using var downloads = new Workspace(configureHarmony: ProjectTables.KeepEverySnapshot);
        var kept = await workspace.AddFwLiteProject("kept", database);
        var findings = new List<Finding>(await SearchIndex.FindDifferences(kept.Api.Project.DbPath, await kept.Read()));
        var expected = await ProjectTables.Read((await downloads.Download("download", await kept.AllCommits())).Api.Project.DbPath);
        findings.AddRange((await ProjectTables.Read(kept.Api.Project.DbPath)).CompareWith(expected, FindingKind.DevicesDiffer));
        await kept.ReplayHistory();
        findings.AddRange((await ProjectTables.Read(kept.Api.Project.DbPath)).CompareWith(expected, FindingKind.ReplayDiffers));
        return Finding.Sum(findings);
    }

    /// <summary>
    /// Brings the commits that the syncs wrote to the FwLite project of an earlier commit in portions, and syncs each portion into the FLEx project of that commit.
    /// Each time FLEx must have what its users had made by then, by the rules for the way back in <see cref="ReplayScenario"/>.
    /// </summary>
    /// <param name="ends">The last step of each portion</param>
    /// <returns>What <see cref="ChainBackKnown"/> doesn't list</returns>
    public async Task<IReadOnlyList<string>> TurnRound(int from, IReadOnlyList<int> ends, Action<string> report)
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
        var unexplained = new List<string>();
        foreach (var end in ends)
        {
            var portion = Enumerable.Range(done + 1, end - done).SelectMany(i => written[i]).ToArray();
            var findings = new List<Finding>();
            IReadOnlyList<(FindingKind Kind, string Subject, string Object)> objects = [];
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
                objects = comparison.ByObject;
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
            var now = Finding.Sum([.. findings, .. objects.Select(o => new Finding(o.Kind, o.Subject))]);
            string[] news = [.. objects.Where(o => !ChainBackKnown.Explains(o.Kind, o.Subject, o.Object)).Select(o => $"{o.Kind}: {o.Subject}, {o.Object}"),
                .. Finding.Sum(findings).Where(f => !ChainBackKnown.Explains(f, commits.Skip(done + 1).Take(end - done))).Select(f => $"{f}")];
            report($"{done + 1}-{end}\t{commits[end]}\t{portion.Length} commits\t{(news.Except(unexplained).Any() ? $"NEW {string.Join("; ", news.Except(unexplained))}" : "ok")}"
                + $"{(now.Except(carried).Any() ? $"\tall: {string.Join("; ", now.Except(carried))}" : "")}{(carried.Except(now).Any() ? $"\tgone: {string.Join("; ", carried.Except(now))}" : "")}");
            unexplained.AddRange(news.Except(unexplained));
            if (Environment.GetEnvironmentVariable(ReplayTests.ShowObjectsVariable) == "1") foreach (var detail in details.Except(shown)) report($"  {detail}");
            shown = [.. details];
            carried = now;
            done = end;
        }
        return unexplained;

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
