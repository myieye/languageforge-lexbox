using System.Collections.Concurrent;
using SyncChecks.Checks;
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

    /// <summary>Another 47 real merges are in merges.tsv, and there are as many seeds as you like.</summary>
    [Theory]
    [InlineData("be806ab198a1", true)]
    public async Task ARealMerge_KeepsBothSides(string merge, bool firstInFlex)
    {
        var history = new ProjectHistory(await SeedProject.Elawa.GetRepository());
        Judge(await RunReal(history, history.Merges().Single(m => m.Merge == merge), firstInFlex), $"merge/{merge}");
    }

    /// <summary>A seed divided by 3 leaves 0 for whole entries, 1 for objects and 2 for single values.</summary>
    [Theory]
    [InlineData(5)]
    public async Task SharedOutWork_MakesTheWhole(int seed)
    {
        var history = new ProjectHistory(await SeedProject.Elawa.GetRepository());
        Judge(await RunSplit(history, history.LongestLine(), seed), $"split/{seed}");
    }

    private void Judge(MergeResult result, string scenario)
    {
        output.WriteLine(Describe(result));
        Verdict.AssertOnlyKnownFailures(scenario, result.Findings, []);
        result.Applied.Should().NotBeEmpty("otherwise FwLite had nothing for FieldWorks");
    }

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
        await RunAll(history.Merges().SelectMany(m => new[] { (Name: $"{m.Merge} first in FLEx", m, First: true), (Name: $"{m.Merge} second in FLEx", m, First: false) })
            .Where(c => wanted == "all" || wanted.Split(',').Any(c.Name.Contains))
            .Select(c => (c.Name, new Func<Task<MergeResult>>(() => RunReal(history, c.m, c.First)))));
    }

    private static Task<MergeResult> RunReal(ProjectHistory history, RealMerge merge, bool firstInFlex) => MergeScenario.Run(
        p => history.CheckOut(merge.Ancestor, p), p => history.CheckOut(firstInFlex ? merge.First : merge.Second, p),
        p => history.CheckOut(firstInFlex ? merge.Second : merge.First, p), p => history.CheckOut(merge.Merge, p), isRight: false);

    /// <summary>Seeds, such as 1-100. Each one shares out the work of 5 to 40 neighbouring commits in one of three ways, see <see cref="SplitBy"/>.</summary>
    public const string SplitSeedsVariable = "SYNC_CHECKS_MERGE_SPLITS";

    [Fact]
    public async Task SplitHistory()
    {
        if (Environment.GetEnvironmentVariable(SplitSeedsVariable)?.Split('-') is not [var low, var high])
        {
            output.WriteLine($"Skipped: {SplitSeedsVariable} isn't set");
            return;
        }
        var history = new ProjectHistory(await SeedProject.Elawa.GetRepository());
        var line = history.LongestLine();
        var (from, to) = (int.Parse(low), int.Parse(high));
        await RunAll(Enumerable.Range(from, to - from + 1).Select(seed => ($"seed {seed}", new Func<Task<MergeResult>>(() => RunSplit(history, line, seed)))));
    }

    private static async Task<MergeResult> RunSplit(ProjectHistory history, IReadOnlyList<string> line, int seed)
    {
        var random = new Random(seed);
        var by = (SplitBy)(seed % 3);
        var length = random.Next(5, 41);
        var first = random.Next(0, line.Count - length);
        var (start, end) = (line[first], line[first + length]);
        await using var workspace = new Workspace();
        // Opened once, so that old files are in today's format before they are split
        var before = await workspace.AddFlexProject("before", p => history.CheckOut(start, p));
        var after = await workspace.AddFlexProject("after", p => history.CheckOut(end, p));
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var work = new SplitWork(before.Project, after.Project, by, seed);
        var splitting = clock.Elapsed.TotalSeconds;
        var result = await MergeScenario.Run(p => Copy(before, p), p => work.Write(p, true), p => work.Write(p, false), p => Copy(after, p), isRight: true);
        return result with { Seconds = $"by {by}, {start} to {end}, {work.Pieces.First} of {work.Pieces.All} pieces in FLEx, split {splitting:0}, {result.Seconds}" };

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
            lock (writing) File.AppendAllText(ReportFile, $"{c.Name}\t{Describe(result)}{Environment.NewLine}");
        });
        Assert.True(failed.IsEmpty, string.Join(Environment.NewLine, failed.Order()));
    }

    private static string Describe(MergeResult result)
    {
        return string.Join('\t', result.Findings.Count == 0 ? "ok" : string.Join("; ", result.Findings), $"unlike real: {string.Join("; ", result.UnlikeReal)}", $"gave way: {Counts(result.Conflicts)}",
            $"explained: {Counts(result.Explained)}", $"applied: {result.Applied.Values.Sum()}", result.Seconds) + string.Concat(result.Details.Select(d => $"{Environment.NewLine}  {d}"));

        static string Counts(IReadOnlyDictionary<string, int> counts) => string.Join("; ", counts.Select(x => $"{x.Key} x{x.Value}"));
    }
}
