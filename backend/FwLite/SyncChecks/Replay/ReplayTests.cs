using System.Reflection;
using SyncChecks.Checks;
using SyncChecks.Projects;
using Xunit.Abstractions;
using Xunit.Sdk;

namespace SyncChecks.Replay;

/// <summary>
/// Replays FLEx's own history through sync, see <see cref="ReplayScenario"/>.
/// xunit runs classes in parallel but not the cases of one test, so the cases are dealt out to four classes.
/// </summary>
public abstract class ReplayTests(ITestOutputHelper output)
{
    /// <summary>Set it to 1 to replay every commit in the list, which takes hours instead of minutes.</summary>
    public const string FullHistoryVariable = "SYNC_CHECKS_FULL_HISTORY";

    /// <summary>Set it to 1 to print which object each finding is about.</summary>
    public const string ShowObjectsVariable = "SYNC_CHECKS_SHOW_OBJECTS";

    private const int Parts = 4;

    protected async Task Replay(string before, string after, bool? repeatsMerges = null)
    {
        var history = new ProjectHistory(await SeedProject.Elawa.GetRepository());
        var pair = ReplayPairs.All.Single(p => p.Before == before && p.After == after);
        var result = await ReplayScenario.Run(history, pair, repeatsMerges);

        output.WriteLine($"Applied: {string.Join(", ", result.Applied.OrderBy(a => a.Key))}");
        output.WriteLine($"Not supported yet, and unharmed: {string.Join(", ", result.LeftBehind.OrderBy(a => a.Key))}");
        output.WriteLine($"Findings: {string.Join("; ", result.Findings)}");
        if (Environment.GetEnvironmentVariable(ShowObjectsVariable) == "1") foreach (var detail in result.Details) output.WriteLine($"  {detail}");
        Verdict.AssertOnlyKnownFailures(pair.Scenario, result.Findings, ReplayKnownFailures.All);
    }

    [AttributeUsage(AttributeTargets.Method)]
    protected sealed class PairsAttribute(int part) : DataAttribute
    {
        public override IEnumerable<object[]> GetData(MethodInfo testMethod)
        {
            var pairs = Environment.GetEnvironmentVariable(FullHistoryVariable) == "1" ? ReplayPairs.All : ReplayPairs.Varied;
            // The commit with a merge has two tests of its own: the server doesn't bring a merge that it doesn't repeat back to FLEx
            return pairs.Where((p, i) => i % Parts == part && p.After != ReplayPart1Tests.MergedInFlex).Select(p => new object[] { p.Before, p.After });
        }
    }
}

public class ReplayPart1Tests(ITestOutputHelper output) : ReplayTests(output)
{
    [Theory, Pairs(0)]
    public Task SyncGivesWhatFlexMade(string before, string after) => Replay(before, after);

    public const string MergedInFlex = "f84968209677";

    /// <summary>A normal run doesn't choose it. A merge isn't a kind of change of its own there, and this commit has nothing else that is rare.</summary>
    [Fact]
    public Task EntriesMergedInFlex() => Replay("6fb5e15e24d0", MergedInFlex, repeatsMerges: true);

    [Fact]
    public async Task EntriesMergedInFlex_WithoutRepeatingTheMerge()
    {
        var pair = ReplayPairs.All.Single(p => p is { Before: "6fb5e15e24d0", After: MergedInFlex });
        var result = await ReplayScenario.Run(new ProjectHistory(await SeedProject.Elawa.GetRepository()), pair, repeatsMerges: false, onlyForward: true);
        result.Findings.Should().BeEmpty();
    }
}

public class ReplayPart2Tests(ITestOutputHelper output) : ReplayTests(output)
{
    [Theory, Pairs(1)]
    public Task SyncGivesWhatFlexMade(string before, string after) => Replay(before, after);
}

public class ReplayPart3Tests(ITestOutputHelper output) : ReplayTests(output)
{
    [Theory, Pairs(2)]
    public Task SyncGivesWhatFlexMade(string before, string after) => Replay(before, after);
}

public class ReplayPart4Tests(ITestOutputHelper output) : ReplayTests(output)
{
    [Theory, Pairs(3)]
    public Task SyncGivesWhatFlexMade(string before, string after) => Replay(before, after);
}
