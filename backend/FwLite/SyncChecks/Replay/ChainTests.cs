using SyncChecks.Checks;
using SyncChecks.Projects;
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

    private const int StepsInNormalRun = 14;

    /// <summary>
    /// Commits with as many kinds of change as possible. Everything between two of them comes in one sync, as from a user who rarely sends.
    /// </summary>
    [Fact]
    public async Task AShortChain_StaysEqualToFlex()
    {
        var history = new ProjectHistory(await SeedProject.Elawa.GetRepository());
        var line = history.LongestLine();
        var chosen = ReplayPairs.ChooseVaried(ReplayPairs.All.Where(p => line.Contains(p.After)), StepsInNormalRun).Select(p => p.After).ToHashSet();
        var run = new ChainRun(history, new([line[0], .. line.Skip(1).Where(chosen.Contains)], CheckEvery: 7), Report(Path.Combine(TestData.CacheFolder, "chain-short.txt"), startAnew: true));
        await run.Run();
        Verdict.AssertOnlyKnownFailures(ChainKnownFailures.ShortChain, AllFindings(run), ChainKnownFailures.All);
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

    /// <summary>Set it to the steps that end a portion, such as 20,40,60, to take the whole chain back to FLEx. Or to "every 10".</summary>
    public const string TurnRoundVariable = "SYNC_CHECKS_CHAIN_BACK";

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
        int[] ends = wanted.Split(' ') is ["every", var number] ? [.. Enumerable.Range(1, last).Where(i => i % int.Parse(number) == 0 || i == last)] : [.. wanted.Split(',').Select(int.Parse)];
        // Not from the first commit: the next one has a merge, which the server never brings back to FLEx, see ReplayPart1Tests.EntriesMergedInFlex
        var from = detours.Saved.First(i => i >= 20);
        await detours.TurnRound(from, [.. ends.Where(i => i > from)], Report(Path.Combine(WholeChainFolder, $"back-{wanted.Replace(' ', '-')}.txt"), startAnew: true));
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
        for (var seed = range[0]; seed <= range[^1]; seed++)
        {
            var random = new Random(seed);
            var ends = detours.Saved.ToArray();
            random.Shuffle(ends);
            var (from, to) = (Math.Min(ends[0], ends[1]), Math.Max(ends[0], ends[1]));
            report($"seed {seed}\t{from} {line[from]} to {to} {line[to]}\t{(await detours.Skip(from, to) is { Count: > 0 } findings ? string.Join("; ", findings) : "ok")}");
        }
    }

    // In a file too, because xunit shows nothing before the end
    private Action<string> Report(string file, bool startAnew)
    {
        if (startAnew) File.Delete(file);
        return line =>
        {
            output.WriteLine(line);
            File.AppendAllLines(file, [line]);
        };
    }

    private static IReadOnlyList<Finding> AllFindings(ChainRun run) =>
        [.. run.Steps.SelectMany(step => step.Findings.Select(f => f with { Subject = $"{step.Commit} {f.Subject}" }))];
}

/// <summary>What the chains run into. Each subject starts with the first commit that shows it.</summary>
public static class ChainKnownFailures
{
    public const string ShortChain = "chain/elawa-dev-flex/short";
    public const string WholeChain = "chain/elawa-dev-flex/whole";

    public static IReadOnlyList<KnownFailure> All { get; } = [];
}
