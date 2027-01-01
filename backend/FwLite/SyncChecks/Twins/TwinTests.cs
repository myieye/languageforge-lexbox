using System.Collections.Concurrent;
using System.Diagnostics;
using SyncChecks.Checks;
using Xunit.Abstractions;

namespace SyncChecks.Twins;

/// <summary>The same edits in a FieldWorks project and in an FwLite project, without a sync. Both must then hold the same.</summary>
public class TwinTests(ITestOutputHelper output, TwinTests.Opened opened) : IClassFixture<TwinTests.Opened>
{
    /// <summary>The seeds of the long run, such as 1000-1999</summary>
    public const string SeedsVariable = "SYNC_CHECKS_TWIN_SEEDS";
    /// <summary>Only these kinds of steps in the long run, with commas between them</summary>
    public const string KindsVariable = "SYNC_CHECKS_TWIN_KINDS";

    public const string WorkersVariable = "SYNC_CHECKS_TWIN_WORKERS";
    public const string OutputVariable = "SYNC_CHECKS_TWIN_OUTPUT";

    private const int SeedsInNormalRun = 25;

    public static TheoryData<string> Plans => [.. TwinPlans.All.Keys];

    /// <summary>Short plans for what went wrong once, or still does</summary>
    [Theory]
    [MemberData(nameof(Plans))]
    public async Task APlan(string name)
    {
        var result = await TwinRun.PlayInNewProjects(opened.Projects, TwinPlans.All[name]);
        // It ends with the first step that goes wrong
        result.Steps.Should().Equal(TwinPlans.All[name].Take(result.Findings.Count > 0 ? result.Steps.Count : int.MaxValue), "a step that can't be done proves nothing");
        output.WriteLine(Print(result));
        Verdict.AssertOnlyKnownFailures(name, result.Findings, TwinKnownFailures.All);
    }

    /// <summary>Other seeds each time, so that many runs of the CI together try much.</summary>
    [Fact]
    public async Task SomeRandomPlans()
    {
        var first = Random.Shared.Next(1_000_000, 100_000_000);
        output.WriteLine($"To do the same again: {SeedsVariable}={first}-{first + SeedsInNormalRun - 1}");
        var projects = opened.Projects;
        for (var seed = first; seed < first + SeedsInNormalRun; seed++)
        {
            var result = await TwinRun.Play(projects, new TwinGenerator(seed).Next);
            if (result.Findings.Count > 0) result = await TwinRun.PlayInNewProjects(projects, result.Steps);
            if (result.Findings.Count == 0 || TwinKnownFailures.IsKnown(result.Findings)) continue;
            var shortest = await PlanShrinker.Shrink(result, plan => TwinRun.PlayAndConfirm(projects, plan), TwinStep.Simpler);
            Assert.Fail($"Seed {seed}. Add the steps to {nameof(TwinPlans)}.\n{Print(shortest)}");
        }
    }

    [TwinSeedsFact]
    public async Task ManyRandomPlans()
    {
        var range = Environment.GetEnvironmentVariable(SeedsVariable)!.Split('-').Select(int.Parse).ToArray();
        var only = Environment.GetEnvironmentVariable(KindsVariable) is { Length: > 0 } kinds ? kinds.Split(',') : null;
        // liblcm and FwLite use one processor for a project
        var workers = int.TryParse(Environment.GetEnvironmentVariable(WorkersVariable), out var number) ? number : 1;
        var free = new ConcurrentBag<TwinProjects>();
        // One after the other, because creating two projects at once can fail in liblcm
        for (var i = 0; i < workers; i++) free.Add(await TwinProjects.Create());
        var watch = Stopwatch.StartNew();
        var results = new ConcurrentBag<(int Seed, PlanResult Result)>();
        await EachWithProjects(Enumerable.Range(range[0], range[^1] - range[0] + 1), async (projects, seed) =>
        {
            var result = await TwinRun.Play(projects, new TwinGenerator(seed, only).Next);
            results.Add((seed, result.Findings.Count == 0 ? result : await TwinRun.PlayInNewProjects(projects, result.Steps)));
        });
        Write($"{results.Count} plans took {watch.Elapsed.TotalMinutes:F1} minutes with {workers} at a time, and the FieldWorks project was read again {free.Sum(p => p.Reopened)} times. {TwinTimes.Print()}");
        // A kind of step that is missing or rare here isn't tested
        Write(string.Join(", ", results.SelectMany(r => r.Result.Steps).SelectMany(step => step.Split(" & ")).CountBy(step => TwinStep.Parse(step).Kind)
            .OrderByDescending(kind => kind.Value).Select(kind => $"{kind.Key} {kind.Value}")));
        // One fault shows up after many kinds of steps
        var failures = results.Where(r => r.Result.Findings.Count > 0).GroupBy(r => TwinKnownFailures.WithoutStep(r.Result.Findings[0])).OrderByDescending(f => f.Count()).ToArray();
        foreach (var same in failures) Write($"{same.Count()} times {same.Key}, with seed {string.Join(", ", same.Select(f => f.Seed).Order().Take(5))}");
        await EachWithProjects(failures, async (projects, same) =>
        {
            var shortest = await PlanShrinker.Shrink(same.MinBy(f => f.Result.Steps.Count).Result, plan => TwinRun.PlayAndConfirm(projects, plan), TwinStep.Simpler);
            Write($"\n## {(TwinKnownFailures.IsKnown(same.First().Result.Findings) ? "Known: " : "")}{same.Key}, {same.Count()} times\n{Print(shortest)}");
        });
        foreach (var projects in free) await projects.DisposeAsync();
        failures.Select(f => f.Key).Should().BeEmpty("a short plan for each is in the test's output");

        Task EachWithProjects<T>(IEnumerable<T> items, Func<TwinProjects, T, Task> action) =>
            Parallel.ForEachAsync(items, new ParallelOptions { MaxDegreeOfParallelism = workers }, async (item, _) =>
            {
                if (!free.TryTake(out var projects)) throw new InvalidOperationException("More at work than there are projects");
                await action(projects, item);
                free.Add(projects);
            });
    }

    // A long run can be followed in a file, because the test's output only comes at the end
    private void Write(string text)
    {
        lock (output)
        {
            output.WriteLine(text);
            if (Environment.GetEnvironmentVariable(OutputVariable) is { Length: > 0 } file) File.AppendAllText(file, text + "\n");
        }
    }

    private static string Print(PlanResult result) => $"{string.Join('\n', result.Steps)}\n=> {string.Join(", ", result.Findings)}\n{result.When}";

    public sealed class Opened : IAsyncLifetime
    {
        public TwinProjects Projects { get; private set; } = null!;
        public async Task InitializeAsync() => Projects = await TwinProjects.Create();
        public async Task DisposeAsync() => await Projects.DisposeAsync();
    }

    private sealed class TwinSeedsFactAttribute : FactAttribute
    {
        public TwinSeedsFactAttribute()
        {
            if (Environment.GetEnvironmentVariable(SeedsVariable) is null or "") Skip = $"Only runs with {SeedsVariable}, such as 1000-1999";
        }
    }
}
