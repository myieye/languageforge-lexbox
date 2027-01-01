using System.Collections.Concurrent;
using SyncChecks.Projects;
using SyncChecks.RawFwData;
using Xunit.Abstractions;

namespace SyncChecks.Replay;

/// <summary>Where the history forks, one side goes into FieldWorks and the other into FwLite, and one sync joins them.</summary>
public class MergeTests(ITestOutputHelper output)
{
    /// <summary>"all", or a part of the names, such as commits. Writes a line for each merge to <see cref="ReportFile"/>.</summary>
    public const string MergesVariable = "SYNC_CHECKS_MERGES";
    public static string ReportFile { get; } = Path.Combine(TestData.CacheFolder, "merges.txt");

    /// <summary>A file to write the list of merges to, with what each side did that FwLite syncs</summary>
    public const string SurveyVariable = "SYNC_CHECKS_MERGE_SURVEY";

    [Fact]
    public async Task WriteMergeList()
    {
        if (Environment.GetEnvironmentVariable(SurveyVariable) is not { Length: > 0 } path)
        {
            output.WriteLine($"Skipped: {SurveyVariable} isn't set");
            return;
        }
        var history = new ProjectHistory(await SeedProject.Elawa.GetRepository());
        var merges = history.Merges();
        await File.WriteAllLinesAsync(path, ["# merge\tancestor\tfirst\tsecond\tchanges of first\tchanges of second\tentries or objects changed by both\tvalues that clash"]);
        var writing = new Lock();
        await Parallel.ForEachAsync(merges, new ParallelOptions { MaxDegreeOfParallelism = 2 }, (m, _) =>
        {
            var (ancestor, first, second) = (HistorySurvey.Read(history, m.Ancestor), HistorySurvey.Read(history, m.First), HistorySurvey.Read(history, m.Second));
            var (a, b) = (RawMerge.SyncedWork(ancestor, first), RawMerge.SyncedWork(ancestor, second));
            var gaveWay = RawMerge.Join(ancestor, first, second).Conflicts.Where(c => FwLiteSupport.Of(c.Subject) == Support.Supported).ToArray();
            var line = string.Join('\t', m.Merge, m.Ancestor, m.First, m.Second, a.Values.Sum(), b.Values.Sum(), a.Keys.Intersect(b.Keys).Count(), gaveWay.Length);
            lock (writing) File.AppendAllLines(path, [line]);
            return ValueTask.CompletedTask;
        });
    }

    [Fact]
    public async Task RealMerges()
    {
        if (Environment.GetEnvironmentVariable(MergesVariable) is not { Length: > 0 } wanted)
        {
            output.WriteLine($"Skipped: {MergesVariable} isn't set");
            return;
        }
        var history = new ProjectHistory(await SeedProject.Elawa.GetRepository());
        var cases = history.Merges().SelectMany(m => new[] { (Name: $"{m.Merge} first in FLEx", m, InFlex: m.First, InFwLite: m.Second), (Name: $"{m.Merge} second in FLEx", m, InFlex: m.Second, InFwLite: m.First) })
            .Where(c => wanted == "all" || wanted.Split(',').Any(c.Name.Contains));
        await RunAll(cases.Select(c => (c.Name, new Func<Task<MergeResult>>(() => MergeScenario.Run(p => history.CheckOut(c.m.Ancestor, p), p => history.CheckOut(c.InFlex, p),
            p => history.CheckOut(c.InFwLite, p), p => history.CheckOut(c.m.Merge, p), isRight: false)))));
    }

    /// <summary>Seeds, such as 1-100. Each one shares out the work of 5 to 40 neighbouring commits in one of three ways, see <see cref="SplitBy"/>.</summary>
    public const string SplitSeedsVariable = "SYNC_CHECKS_MERGE_SPLITS";

    [Fact]
    public async Task SplitHistory()
    {
        if (Environment.GetEnvironmentVariable(SplitSeedsVariable)?.Split('-').Select(int.Parse).ToArray() is not [var from, var to])
        {
            output.WriteLine($"Skipped: {SplitSeedsVariable} isn't set");
            return;
        }
        var history = new ProjectHistory(await SeedProject.Elawa.GetRepository());
        var line = history.LongestLine();
        await RunAll(Enumerable.Range(from, to - from + 1).Select(seed =>
        {
            var random = new Random(seed);
            var by = (SplitBy)(seed % 3);
            var length = random.Next(5, 41);
            var start = random.Next(0, line.Count - length);
            return ($"seed {seed} by {by} {line[start]} {line[start + length]}", new Func<Task<MergeResult>>(() => RunSplit(history, line[start], line[start + length], by, seed)));
        }));
    }

    private static async Task<MergeResult> RunSplit(ProjectHistory history, string start, string end, SplitBy by, int seed)
    {
        await using var workspace = new Workspace();
        // Opened once, so that old files are in today's format before they are split
        var before = await workspace.AddFlexProject("before", p => history.CheckOut(start, p));
        var after = await workspace.AddFlexProject("after", p => history.CheckOut(end, p));
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var work = new SplitWork(before.Project, after.Project, by, seed);
        var splitting = clock.Elapsed.TotalSeconds;
        var result = await MergeScenario.Run(p => Copy(before, p), p => work.Write(p, true), p => work.Write(p, false), p => Copy(after, p), isRight: true);
        return result with { Seconds = $"{work.Pieces.First} of {work.Pieces.All} pieces in FLEx, split {splitting:0}, {result.Seconds}" };

        static void Copy(FlexProject from, FwDataMiniLcmBridge.FwDataProject to)
        {
            SIL.IO.DirectoryHelper.Copy(from.Project.ProjectFolder, to.ProjectFolder);
            File.Move(Path.Combine(to.ProjectFolder, Path.GetFileName(from.Project.FilePath)), to.FilePath);
        }
    }

    private async Task RunAll(IEnumerable<(string Name, Func<Task<MergeResult>> Run)> cases)
    {
        var failed = new ConcurrentBag<string>();
        var writing = new Lock();
        await Parallel.ForEachAsync(cases, new ParallelOptions { MaxDegreeOfParallelism = 2 }, async (c, _) =>
        {
            var result = await c.Run();
            if (result.Findings.Count > 0) failed.Add($"{c.Name}: {string.Join("; ", result.Findings)}");
            string[] lines = [$"{c.Name}\t{(result.Findings.Count == 0 ? "ok" : string.Join("; ", result.Findings))}\tunlike real: {string.Join("; ", result.UnlikeReal)}"
                + $"\tgave way: {string.Join("; ", result.Conflicts.Select(x => $"{x.Key} x{x.Value}"))}\texplained: {string.Join("; ", result.Explained.Select(x => $"{x.Key} x{x.Value}"))}\tapplied: {result.Applied.Values.Sum()}\t{result.Seconds}",
                .. result.Details.Select(d => $"  {d}")];
            lock (writing) File.AppendAllLines(ReportFile, lines);
        });
        Assert.True(failed.IsEmpty, string.Join(Environment.NewLine, failed.Order()));
    }
}
