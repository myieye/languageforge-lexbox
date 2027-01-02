using System.Collections.Concurrent;
using SyncChecks.Checks;
using SyncChecks.Projects;
using SyncChecks.RawFwData;
using Xunit.Abstractions;

namespace SyncChecks.Replay;

/// <summary>Syncs FLEx's own history commit after commit into one FwLite project, see <see cref="ChainRun"/>.</summary>
public class ChainTests(ITestOutputHelper output)
{
    /// <summary>Set it to a number of minutes to go on with the whole chain for that long. The state is kept in the cache, so the next run continues there.</summary>
    public const string MinutesVariable = "SYNC_CHECKS_CHAIN_MINUTES";

    /// <summary>The folder of the whole chain. Another one starts a run of its own.</summary>
    public const string FolderVariable = "SYNC_CHECKS_CHAIN_FOLDER";

    public static string WholeChainFolder { get; } =
        Environment.GetEnvironmentVariable(FolderVariable) is { Length: > 0 } folder ? folder : Path.Combine(TestData.CacheFolder, "chain-elawa-dev-flex");

    /// <summary>
    /// Stretches of the whole chain that together have every kind of change in it, without the long ones in between where FLEx changed thousands of entries in one way.
    /// The first commit of each is imported. Everything between two commits comes in one sync, as from a user who rarely sends.
    /// </summary>
    private static readonly string[][] ShortChains =
    [
        ["8589cdc12eb3", "5e66522f02bc", "89ec3eceb976", "3cea21d47c5f", "935e6a9e7834"],
        ["eb20643fe0f5", "374edfb2d120", "a57a55e0f7d1", "e3a3f92e7352"],
        ["4375880126b8", "4cebe65071e9", "6d53fedf07fb", "cdaa868cb260"],
        ["38ee99cf1304", "d2f0459cd6ce", "7d341a841af1"],
        ["7ec0c4514e44", "67c805c09eeb", "416f0dcfee43"],
    ];

    /// <summary>Otherwise a kind of change could get lost here unnoticed when the list of commits changes.</summary>
    [Fact]
    public async Task ShortChains_HaveEveryKindOfChange()
    {
        var line = new ProjectHistory(await SeedProject.Elawa.GetRepository()).LongestLine().ToList();
        var covered = ShortChains.SelectMany(chain => line.GetRange(line.IndexOf(chain[0]) + 1, line.IndexOf(chain[^1]) - line.IndexOf(chain[0]))).ToHashSet();
        var all = ReplayPairs.All.Where(p => line.Contains(p.After)).ToArray();
        all.SelectMany(p => p.SupportedChanges).Except(all.Where(p => covered.Contains(p.After)).SelectMany(p => p.SupportedChanges)).Should().BeEmpty();
    }

    [Fact]
    public async Task ShortChains_StayEqualToFlex()
    {
        var history = new ProjectHistory(await SeedProject.Elawa.GetRepository());
        var file = Path.Combine(TestData.CacheFolder, "chain-short.txt");
        var report = Report(file, startAnew: true);
        var problems = new ConcurrentBag<string>();
        await Parallel.ForEachAsync(ShortChains, new ParallelOptions { MaxDegreeOfParallelism = 3 }, async (commits, _) =>
        {
            var run = new ChainRun(history, new(commits, CheckEvery: commits.Length, OnlyAtInterval: true), line => report($"{commits[0]}: {line}"));
            await run.Run();
            foreach (var problem in Verdict.Problems(ChainKnownFailures.ShortChain(commits[0]), AllFindings(run), ChainKnownFailures.All)) problems.Add(problem);
        });
        Assert.True(problems.IsEmpty, string.Join(Environment.NewLine, problems.Order()));
    }

    [Fact]
    public async Task TheWholeChain_StaysEqualToFlex()
    {
        if (!double.TryParse(Environment.GetEnvironmentVariable(MinutesVariable), out var minutes))
        {
            output.WriteLine($"Skipped: {MinutesVariable} isn't set");
            return;
        }
        var history = new ProjectHistory(await SeedProject.Elawa.GetRepository());
        Directory.CreateDirectory(WholeChainFolder);
        var run = new ChainRun(history, new(history.LongestLine(), CheckEvery: 20, WholeChainFolder), Report(Path.Combine(WholeChainFolder, "steps.txt"), startAnew: false));
        await run.Run(TimeSpan.FromMinutes(minutes));
        output.WriteLine($"{run.Steps.Count} steps are done{(run.IsFinished ? ", which is all" : ", run it again to go on")}");
        if (run.IsFinished) Verdict.AssertOnlyKnownFailures(ChainKnownFailures.WholeChain, AllFindings(run), ChainKnownFailures.All);
    }

    /// <summary>Set it to the steps that end a portion, such as 20,40,60, to take the whole chain back to FLEx. Or to "every 10", or "seed 7 upto 12" for portions of random size.</summary>
    public const string TurnRoundVariable = "SYNC_CHECKS_CHAIN_BACK";

    /// <summary>A kept step to start from, if not the first one after step 20</summary>
    public const string TurnRoundFromVariable = "SYNC_CHECKS_CHAIN_BACK_FROM";

    private static int[] RandomEnds(Random random, int most, int last)
    {
        var ends = new List<int>();
        for (var end = 20; end < last;) ends.Add(end = Math.Min(last, end + random.Next(1, most + 1)));
        return [.. ends];
    }

    [Fact]
    public async Task TheWholeChain_TurnedRound()
    {
        if (Environment.GetEnvironmentVariable(TurnRoundVariable) is not { Length: > 0 } wanted)
        {
            output.WriteLine($"Skipped: {TurnRoundVariable} isn't set");
            return;
        }
        var history = new ProjectHistory(await SeedProject.Elawa.GetRepository());
        var detours = new ChainDetours(history, history.LongestLine(), WholeChainFolder);
        var last = (await ChainRun.LastSaved(WholeChainFolder))!.Value.Steps.Count;
        int[] ends = wanted.Split(' ') switch
        {
            ["every", var number] => [.. Enumerable.Range(1, last).Where(i => i % int.Parse(number) == 0 || i == last)],
            ["seed", var seed, "upto", var most] => RandomEnds(new Random(int.Parse(seed)), int.Parse(most), last),
            _ => [.. wanted.Split(',').Select(int.Parse)],
        };
        // Not from the first commit: the next one has a merge, which the server never brings back to FLEx, see ReplayPart1Tests.EntriesMergedInFlex.
        // FieldWorks merged, so its project already is as after the merge, and the others get that by Send/Receive.
        var from = Environment.GetEnvironmentVariable(TurnRoundFromVariable) is { Length: > 0 } start ? int.Parse(start) : detours.Saved.First(i => i >= 20);
        var unexplained = await detours.TurnRound(from, [.. ends.Where(i => i > from)], Report(Path.Combine(WholeChainFolder, $"back-{string.Join('-', wanted.Split(' ', ','))[..Math.Min(wanted.Length, 40)]}.txt"), startAnew: true));
        unexplained.Should().BeEmpty();
    }

    /// <summary>Set it to seeds, such as 1-20, to skip a random part of the whole chain with each.</summary>
    public const string SkipVariable = "SYNC_CHECKS_CHAIN_SKIPS";

    [Fact]
    public async Task TheWholeChain_WithStepsLeftOut()
    {
        if (Environment.GetEnvironmentVariable(SkipVariable) is not { Length: > 0 } seeds)
        {
            output.WriteLine($"Skipped: {SkipVariable} isn't set");
            return;
        }
        var history = new ProjectHistory(await SeedProject.Elawa.GetRepository());
        var line = history.LongestLine();
        var detours = new ChainDetours(history, line, WholeChainFolder);
        var report = Report(Path.Combine(WholeChainFolder, "skips.txt"), startAnew: false);
        var range = seeds.Split('-').Select(int.Parse).ToArray();
        var failed = new List<int>();
        for (var seed = range[0]; seed <= range[^1]; seed++)
        {
            var random = new Random(seed);
            var ends = detours.Saved.ToArray();
            random.Shuffle(ends);
            var (from, to) = (Math.Min(ends[0], ends[1]), Math.Max(ends[0], ends[1]));
            var (unexplained, explained) = await detours.Skip(from, to);
            report($"seed {seed}\t{from} {line[from]} to {to} {line[to]}\t{(unexplained.Count > 0 ? $"NEW {string.Join("; ", unexplained)}" : "ok")}{(explained.Count > 0 ? $"\t#3204: {string.Join(' ', explained)}" : "")}");
            if (unexplained.Count > 0) failed.Add(seed);
        }
        failed.Should().BeEmpty("what each found is in the test's output");
    }

    /// <summary>Set it to kept steps, such as 0-511, to compare each of those states again with a replay and with a new download.</summary>
    public const string CheckAgainVariable = "SYNC_CHECKS_CHAIN_CHECK_AGAIN";

    [Fact]
    public async Task TheWholeChain_KeptStates_AreWhatTheHistoryGives()
    {
        if (Environment.GetEnvironmentVariable(CheckAgainVariable)?.Split('-').Select(int.Parse).ToArray() is not [var first, var last])
        {
            output.WriteLine($"Skipped: {CheckAgainVariable} isn't set");
            return;
        }
        var report = Report(Path.Combine(WholeChainFolder, "checked-again.txt"), startAnew: false);
        var failed = new List<int>();
        foreach (var (step, folder) in ChainRun.AllSaved(WholeChainFolder).Where(s => s.Key >= first && s.Key <= last).OrderBy(s => s.Key))
        {
            var findings = await ChainDetours.CheckAgain(Path.Combine(folder, ChainRun.DatabaseFile));
            report($"{step}\t{(findings.Count == 0 ? "ok" : string.Join("; ", findings))}");
            if (findings.Count > 0) failed.Add(step);
        }
        failed.Should().BeEmpty();
    }

    private readonly Lock _reporting = new();

    // In a file too, because xunit shows nothing before the end
    private Action<string> Report(string file, bool startAnew)
    {
        if (startAnew) File.Delete(file);
        return line =>
        {
            lock (_reporting)
            {
                output.WriteLine(line);
                File.AppendAllLines(file, [line]);
            }
        };
    }

    private static IReadOnlyList<Finding> AllFindings(ChainRun run) =>
        // States that were kept before January 2, 2027 still count the numbers that the sync put right
        [.. run.Steps.SelectMany(step => step.Findings.Where(f => f.Subject != RawComparison.CorrectedHomographNumber).Select(f => f with { Subject = $"{step.Commit} {f.Subject}" }))];
}

/// <summary>What the chains run into. Each subject starts with the first commit that shows it.</summary>
public static class ChainKnownFailures
{
    public static string ShortChain(string firstCommit) => $"chain/elawa-dev-flex/from {firstCommit}";
    public const string WholeChain = "chain/elawa-dev-flex/whole";

    private const string HiddenInFlex = "FLEx hid or removed writing systems. Sync adds them back to FLEx in this step and in each later one, and FwLite keeps them.";
    private const string NamesOfThose = "The same writing systems get entries in the shared settings again, and sync fills in names that are missing there.";

    /// <summary>Each is one finding with its count at one commit, where it is new or has another count than in the step before.</summary>
    public static IReadOnlyList<KnownFailure> All { get; } =
    [
        .. In(ShortChain("eb20643fe0f5"), "#3204", HiddenInFlex,
            (FindingKind.Damaged, "374edfb2d120 (shared settings).(created)", 1),
            (FindingKind.Damaged, "374edfb2d120 LangProject.AnalysisWss", 1),
            (FindingKind.Damaged, "374edfb2d120 LangProject.CurAnalysisWss", 1),
            (FindingKind.DiffersFromImport, "e3a3f92e7352 WritingSystems.Analysis (count)", 1),
            (FindingKind.Echo, "374edfb2d120 Forward, FLEx files", 1)),
        .. In(WholeChain, "#3204", HiddenInFlex,
            (FindingKind.DiffersFromImport, "46be07a2d2c1 WritingSystems.Vernacular (count)", 1),
            (FindingKind.SidesDiffer, "46be07a2d2c1 WritingSystems.Vernacular (count)", 1),
            (FindingKind.Damaged, "09b0f242c1e5 LangProject.CurVernWss", 1),
            (FindingKind.Damaged, "09b0f242c1e5 LangProject.VernWss", 1),
            (FindingKind.Echo, "09b0f242c1e5 Forward, FLEx files", 1),
            (FindingKind.SidesDiffer, "11714fdda608 WritingSystems.Vernacular (count)", 1),
            (FindingKind.Damaged, "776ceaa96f20 LangProject.CurVernWss", 1),
            (FindingKind.Damaged, "776ceaa96f20 LangProject.VernWss", 1),
            (FindingKind.Echo, "776ceaa96f20 Forward, FLEx files", 1),
            (FindingKind.DiffersFromImport, "659ac6c510be WritingSystems.Analysis (count)", 1),
            (FindingKind.SidesDiffer, "659ac6c510be WritingSystems.Analysis (count)", 1),
            (FindingKind.SidesDiffer, "659ac6c510be WritingSystems.Vernacular (count)", 1),
            (FindingKind.Damaged, "cf1566a28cb7 LangProject.AnalysisWss", 1),
            (FindingKind.Damaged, "cf1566a28cb7 LangProject.CurAnalysisWss", 1)),
        .. In(WholeChain, KnownFailure.NoIssueFound, NamesOfThose,
            (FindingKind.Damaged, "cf1566a28cb7 (shared settings).Abbreviation", 3),
            (FindingKind.Damaged, "cf1566a28cb7 (shared settings).(created)", 2),
            (FindingKind.Damaged, "e530366291c8 (shared settings).LanguageName", 1),
            (FindingKind.Damaged, "5e92fe1282d7 (shared settings).(created)", 3),
            (FindingKind.Damaged, "70a6dde7fc76 (shared settings).Abbreviation", 4),
            (FindingKind.Damaged, "70a6dde7fc76 (shared settings).LanguageName", 2),
            (FindingKind.Damaged, "70a6dde7fc76 (shared settings).(created)", 2),
            (FindingKind.Damaged, "25bfade147cb (shared settings).Abbreviation", 5),
            (FindingKind.Damaged, "25bfade147cb (shared settings).(created)", 1),
            (FindingKind.Damaged, "a2c7779e90db (shared settings).LanguageName", 3),
            (FindingKind.Damaged, "a2c7779e90db (shared settings).(created)", 2),
            (FindingKind.Damaged, "cf69f3796da5 (shared settings).LanguageName", 2),
            (FindingKind.Damaged, "cf69f3796da5 (shared settings).(created)", 1),
            (FindingKind.Damaged, "da7ab13ace70 (shared settings).LanguageName", 3),
            (FindingKind.Damaged, "da7ab13ace70 (shared settings).(created)", 2),
            (FindingKind.Damaged, "30495e3ce79c (shared settings).LanguageName", 2),
            (FindingKind.Damaged, "30495e3ce79c (shared settings).(created)", 1),
            (FindingKind.Damaged, "1022298e07e8 (shared settings).LanguageName", 3),
            (FindingKind.Damaged, "1022298e07e8 (shared settings).(created)", 2),
            (FindingKind.Damaged, "a0e549c71d8e (shared settings).LanguageName", 2),
            (FindingKind.Damaged, "a0e549c71d8e (shared settings).(created)", 1),
            (FindingKind.Damaged, "23315c4f6729 (shared settings).LanguageName", 3),
            (FindingKind.Damaged, "23315c4f6729 (shared settings).(created)", 2)),
    ];

    private static IEnumerable<KnownFailure> In(string scenario, string issue, string situation, params (FindingKind Kind, string Subject, int Count)[] findings) =>
        findings.Select(f => new KnownFailure(f.Kind, f.Subject, issue, situation) { Scenarios = new Dictionary<string, int> { [scenario] = f.Count } });
}
