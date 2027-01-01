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
    private const int MaxGroups = 40;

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
            result = await TwinRun.Confirm(projects, result);
            if (result.Findings.Count == 0 || result.Known is not null) continue;
            var shortest = await PlanShrinker.Shrink(result, async plan => await TwinRun.PlayAndConfirm(projects, plan), TwinStep.Simpler);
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
        var results = new ConcurrentBag<(int Seed, TwinResult Result)>();
        await EachWithProjects(Enumerable.Range(range[0], range[^1] - range[0] + 1), async (projects, seed) =>
        {
            var result = await TwinRun.Play(projects, new TwinGenerator(seed, only).Next);
            results.Add((seed, await TwinRun.Confirm(projects, result)));
        });
        Write($"{results.Count} plans took {watch.Elapsed.TotalMinutes:F1} minutes with {workers} at a time, and the FieldWorks project was read again {free.Sum(p => p.Reopened)} times. {TwinTimes.Print()}");
        // A kind of step that is missing or rare here isn't tested
        Write(string.Join(", ", results.SelectMany(r => r.Result.Steps).SelectMany(step => step.Split(" & ")).CountBy(step => TwinStep.Parse(step).Kind)
            .OrderByDescending(kind => kind.Value).Select(kind => $"{kind.Key} {kind.Value}")));
        Write($"Refused by both:\n{TwinTimes.PrintRefusals()}");
        var failures = results.Where(r => r.Result.Findings.Count > 0).ToArray();
        foreach (var known in failures.Where(f => f.Result.Known is not null).GroupBy(f => f.Result.Known).OrderByDescending(k => k.Count())) Write($"Known, {known.Count()} times: {known.Key}");
        // One fault can show up after several kinds of steps, and two faults in the same way. So some of each are shortened, and then the same short plans put together.
        var groups = failures.Where(f => f.Result.Known is null).GroupBy(f => $"{f.Result.Findings[0].Kind}: {f.Result.Findings[0].Subject}").OrderByDescending(g => g.Count()).ToArray();
        foreach (var group in groups) Write($"New, {group.Count()} times {group.Key}, with seed {string.Join(", ", group.Select(f => f.Seed).Order().Take(5))}");
        var causes = new ConcurrentBag<(string Kinds, string Group, PlanResult Plan)>();
        await EachWithProjects(groups.Take(MaxGroups).SelectMany(g => g.OrderBy(f => f.Result.Steps.Count).Take(3).Select(f => (g.Key, f.Result))), async (projects, failure) =>
        {
            var shortest = await PlanShrinker.Shrink(failure.Result, async plan => await TwinRun.PlayAndConfirm(projects, plan), TwinStep.Simpler);
            causes.Add((string.Join(", ", shortest.Steps.Select(step => string.Join(" & ", step.Split(" & ").Select(part => TwinStep.Parse(part).Kind)))), failure.Key, shortest));
        });
        foreach (var cause in causes.GroupBy(c => (c.Group, c.Kinds)).OrderBy(c => c.Key)) Write($"\n## {cause.Key.Group}\n{Print(cause.First().Plan)}");
        foreach (var projects in free) await projects.DisposeAsync();
        groups.Select(g => g.Key).Should().BeEmpty("short plans for them are in the test's output");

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
