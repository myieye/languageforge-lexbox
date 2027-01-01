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
