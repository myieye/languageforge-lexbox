using System.Diagnostics;
using SyncChecks.Checks;
using Xunit.Abstractions;

namespace SyncChecks.Simulator.RandomRuns;

/// <summary>Several people edit at random in FwLite and sync with Lexbox. A plan that fails is shortened and printed.</summary>
public class RandomFwLiteTests(ITestOutputHelper output)
{
    /// <summary>The seeds of the long run, such as 1000-1999</summary>
    public const string SeedsVariable = "SYNC_CHECKS_SEEDS";
    /// <summary>With 1, the long run also takes steps that are known to go wrong.</summary>
    public const string OpenBugsVariable = "SYNC_CHECKS_SEEDS_WITH_OPEN_BUGS";

    private const int SeedsInNormalRun = 30;

    // Shortening a plan takes minutes, and one bug can make many seeds fail
    private static bool _hasShortenedOne;

    public static TheoryData<int> NormalSeeds => [.. Enumerable.Range(1, SeedsInNormalRun)];

    [Theory]
    [MemberData(nameof(NormalSeeds))]
    public async Task ARandomPlan_LosesNothing(int seed)
    {
        var scenario = $"{nameof(ARandomPlan_LosesNothing)} {seed}";
        var result = await PlanRun.Play(new PlanGenerator(seed).Next);
        if (Verdict.Problems(scenario, result.Findings, SimulatorKnownFailures.All) is not { Count: > 0 } problems) return;
        var plan = result.Findings.Count == 0 ? ""
            : _hasShortenedOne ? "Run this seed alone to get a short plan for it."
            : Print(await PlanShrinker.Shrink(result, PlanRun.Play));
        _hasShortenedOne |= result.Findings.Count > 0;
        Assert.Fail($"{scenario}:\n{string.Join('\n', problems)}\n{plan}");
    }

    [SeedsFact]
    public async Task ManyRandomPlans()
    {
        var range = Environment.GetEnvironmentVariable(SeedsVariable)!.Split('-').Select(int.Parse).ToArray();
        var withOpenBugs = Environment.GetEnvironmentVariable(OpenBugsVariable) == "1";
        var watch = Stopwatch.StartNew();
        var failures = new Dictionary<string, List<(int Seed, PlanResult Result)>>();
        var steps = new List<string>();
        for (var seed = range[0]; seed <= range[^1]; seed++)
        {
            var result = await PlanRun.Play(new PlanGenerator(seed, withOpenBugs).Next);
            steps.AddRange(result.Steps);
            if (result.Findings.Count == 0) continue;
            var kind = $"{result.Findings[0].Kind}: {result.Findings[0].Subject}";
            if (!failures.TryGetValue(kind, out var same)) failures[kind] = same = [];
            same.Add((seed, result));
        }
        output.WriteLine($"{range[^1] - range[0] + 1} plans with {steps.Count} steps took {watch.Elapsed.TotalMinutes:F1} minutes");
        // A kind of step that is missing or rare here isn't tested
        output.WriteLine(string.Join(", ", steps.CountBy(step => step.Split(' ')[1].TrimEnd(',')).OrderByDescending(kind => kind.Value).Select(kind => $"{kind.Key} {kind.Value}")));
        foreach (var (kind, same) in failures)
        {
            var known = SimulatorKnownFailures.All.FirstOrDefault(known => $"{known.Kind}: {known.Subject}" == kind);
            output.WriteLine($"\n{kind}, with seed {string.Join(", ", same.Select(failure => failure.Seed))}\n{(known is null ? "New" : $"Maybe the same as in {known.Scenarios.Keys.First()}")}");
            output.WriteLine(Print(await PlanShrinker.Shrink(same.MinBy(failure => failure.Result.Steps.Count).Result, PlanRun.Play)));
        }
        failures.Keys.Should().BeEmpty("a short plan for each is in the test's output");
    }

    private static string Print(PlanResult result) =>
        $"The shortest plan that was found for it. To keep it as a scenario, copy the lines to {nameof(PlanScenarios)}.\n\n{string.Join('\n', result.Steps)}\n\n=> {string.Join(", ", result.Findings)}, {result.When}";

    private sealed class SeedsFactAttribute : FactAttribute
    {
        public SeedsFactAttribute()
        {
            if (Environment.GetEnvironmentVariable(SeedsVariable) is null or "") Skip = $"Only runs with {SeedsVariable}, such as 1000-1999";
        }
    }
}
