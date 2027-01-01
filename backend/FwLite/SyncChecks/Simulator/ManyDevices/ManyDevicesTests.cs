using System.Collections.Concurrent;
using System.Diagnostics;
using SyncChecks.Checks;
using SyncChecks.Simulator.RandomRuns;
using Xunit.Abstractions;

namespace SyncChecks.Simulator.ManyDevices;

/// <summary>The commits of real syncs reach many devices in any order, see <see cref="DevicesRun"/>.</summary>
public class ManyDevicesTests(ITestOutputHelper output)
{
    /// <summary>The seeds of the long run, such as 1000-1999</summary>
    public const string SeedsVariable = "SYNC_CHECKS_DEVICE_SEEDS";

    [Fact]
    public async Task DevicesWithTheSameCommits_AreEqual()
    {
        var range = (Environment.GetEnvironmentVariable(SeedsVariable) is { Length: > 0 } seeds ? seeds : "1-20").Split('-').Select(int.Parse).ToArray();
        var commits = await ChainCommits.Get();
        var watch = Stopwatch.StartNew();
        var failures = new ConcurrentBag<(int Seed, PlanResult Result)>();
        var sizes = new ConcurrentBag<(int Before, int Chosen, int Steps)>();
        await Parallel.ForEachAsync(Enumerable.Range(range[0], range[^1] - range[0] + 1), new ParallelOptions { MaxDegreeOfParallelism = 3 }, async (seed, _) =>
        {
            var (run, steps, before) = Plan(commits, seed);
            var result = await run.Play(steps);
            sizes.Add((before, steps.Count(s => s.StartsWith("with ")), steps.Count));
            if (result.Findings.Count > 0) failures.Add((seed, result));
        });
        output.WriteLine($"{sizes.Count} plans took {watch.Elapsed.TotalMinutes:F1} minutes, on average with {sizes.Average(s => s.Before):F0} commits before, {sizes.Average(s => s.Chosen):F0} in the plan and {sizes.Average(s => s.Steps):F0} steps");
        foreach (var same in failures.GroupBy(f => $"{f.Result.Findings[0].Kind}: {f.Result.Findings[0].Subject}"))
        {
            output.WriteLine($"\n{same.Key}, with seed {string.Join(", ", same.Select(f => f.Seed).Order())}");
            var (seed, failure) = same.MinBy(f => f.Result.Steps.Count);
            var (run, _, before) = Plan(commits, seed);
            var shortest = await PlanShrinker.Shrink(failure, run.Play, maxRuns: 400);
            await run.Play(shortest.Steps);
            output.WriteLine($"The shortest plan that was found for it, after {before} commits of the import:\n{string.Join('\n', shortest.Steps)}\n=> {string.Join(", ", shortest.Findings)}, {shortest.When}\n{string.Join('\n', run.Details.Take(20))}");
        }
        failures.Select(f => f.Seed).Should().BeEmpty("a short plan for each is in the test's output");
    }

    private static (DevicesRun Run, IReadOnlyList<string> Steps, int Before) Plan(ChainCommits commits, int seed)
    {
        var random = new Random(seed);
        var (before, chosen) = commits.Choose(random, random.Next(3, 40));
        var targets = before.Concat(chosen).SelectMany(c => c.Objects).Distinct().Select(id => id.ToString("N")[..8]).ToArray();
        List<string> steps = [.. chosen.Select(c => $"with {c.Number}")];
        var waiting = DevicesRun.Names.ToDictionary(name => name, _ =>
        {
            var numbers = chosen.Select(c => c.Number).ToArray();
            // Lexbox sends them in order, but whoever was offline sends old ones late
            if (random.Next(3) > 0) random.Shuffle(numbers);
            return new Queue<int>(numbers);
        });
        var offline = random.Next(3) == 0 ? DevicesRun.Names[random.Next(3)] : null;
        for (var i = random.Next(10, 50); i > 0; i--)
        {
            var name = DevicesRun.Names[random.Next(3)];
            switch (random.Next(20))
            {
                case < 9 when name != offline:
                    for (var count = random.Next(1, 8); count > 0 && waiting[name].TryDequeue(out var number); count--) steps.Add($"{name} gets {number}");
                    if (random.Next(3) == 0) steps.Add($"{name} gets edits of {DevicesRun.Names[random.Next(3)]}");
                    steps.Add($"{name} stores");
                    break;
                case < 17:
                    var at = random.Next(4) switch { 0 => "", 1 => ", at the future", _ => $", at {chosen[random.Next(chosen.Count)].Number}" };
                    steps.Add($"{name} edits {DeviceEdits.Kinds[random.Next(DeviceEdits.Kinds.Length)]} {targets[random.Next(targets.Length)]} {targets[random.Next(targets.Length)]}{at}");
                    break;
                case 17 or 18: steps.Add($"{name} restarts"); break;
                case 19: steps.Add($"{name} downloads anew"); break;
            }
        }
        return (new DevicesRun(before, chosen.ToDictionary(c => c.Number)), steps, before.Count);
    }
}
