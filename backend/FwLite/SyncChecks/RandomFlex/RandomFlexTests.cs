using System.Collections.Concurrent;
using System.Diagnostics;
using SyncChecks.Checks;
using SyncChecks.Twins;
using Xunit.Abstractions;

namespace SyncChecks.RandomFlex;

/// <summary>Anything a FieldWorks user can do in the lexicon, at random and without our bridge. A sync has to bring it over and may not touch the rest.</summary>
public class RandomFlexTests(ITestOutputHelper output)
{
    /// <summary>The seeds of the long run, such as 1000-1999</summary>
    public const string SeedsVariable = "SYNC_CHECKS_FLEX_SEEDS";
    public const string WorkersVariable = "SYNC_CHECKS_FLEX_WORKERS";
    public const string OutputVariable = "SYNC_CHECKS_FLEX_OUTPUT";
    /// <summary>Only these kinds of steps, by their names in <see cref="FlexGenerator"/>, such as "merge LexEntry,word"</summary>
    public const string KindsVariable = "SYNC_CHECKS_FLEX_KINDS";
    /// <summary>How many percent of the steps are made in FwLite</summary>
    public const string FwLiteVariable = "SYNC_CHECKS_FLEX_FWLITE";

    public static TheoryData<string> Plans => [.. FlexPlans.All.Keys];

    [Theory]
    [MemberData(nameof(Plans))]
    public async Task APlan(string name)
    {
        var result = await FlexRun.Play(FlexPlans.All[name]);
        output.WriteLine(Print(result));
        result.Result.Steps.Should().Equal(FlexPlans.All[name].Take(result.Result.Findings.Count > 0 ? result.Result.Steps.Count : int.MaxValue), "a step that can't be done proves nothing");
        Verdict.AssertOnlyKnownFailures(name, result.Result.Findings, FlexKnownFailures.All);
    }

    /// <summary>Plays plans from the environment, with a semicolon between steps and a bar between plans, to find out more about a finding.</summary>
    [Fact]
    public async Task PlansToLookInto()
    {
        foreach (var plan in Environment.GetEnvironmentVariable("SYNC_CHECKS_FLEX_PLANS")?.Split('|') ?? []) output.WriteLine($"\n{Print(await FlexRun.Play(plan.Split(';')))}");
    }

    /// <summary>
    /// Always the same plans, so that nobody's build fails by chance. Long runs look for what is new. If one fails, something has changed: fix that,
    /// or add the steps to <see cref="FlexPlans"/>. Only after a change to <see cref="FlexGenerator"/>, which makes other plans of them, may another seed be taken.
    /// </summary>
    [Fact]
    public async Task SomeRandomPlans()
    {
        foreach (var seed in SeedsInNormalRun)
        {
            var result = await PlaySeed(seed);
            if (result.Result.Findings.Count > 0) Assert.Fail($"Seed {seed}.\n{Print(await Shrink(result))}");
        }
    }

    private static readonly int[] SeedsInNormalRun = [1, 2, 3, 4, 5, 6, 7, 8, 9, 10];

    [FlexSeedsFact]
    public async Task ManyRandomPlans()
    {
        var range = Environment.GetEnvironmentVariable(SeedsVariable)!.Split('-').Select(int.Parse).ToArray();
        var workers = int.TryParse(Environment.GetEnvironmentVariable(WorkersVariable), out var number) ? number : 1;
        var kinds = Environment.GetEnvironmentVariable(KindsVariable) is { Length: > 0 } names ? names.Split(',') : null;
        int? fwLite = int.TryParse(Environment.GetEnvironmentVariable(FwLiteVariable), out var percent) ? percent : null;
        // Makes the projects first, one after the other
        foreach (var project in FlexRun.Projects.Keys) await FlexRun.Play([$"in {project}"]);
        lock (FlexRun.Times) FlexRun.Times.Clear();
        var options = new ParallelOptions { MaxDegreeOfParallelism = workers };
        var watch = Stopwatch.StartNew();
        var results = new ConcurrentBag<(int Seed, FlexResult Run)>();
        await Parallel.ForEachAsync(Enumerable.Range(range[0], range[^1] - range[0] + 1), options, async (seed, _) =>
        {
            try
            {
                var run = await PlaySeed(seed, kinds, fwLite);
                results.Add((seed, run));
                if (run.Result.Findings.Count > 0) Write($"seed {seed}: {Cause(run.Result)}");
                // A crash can depend on random ids, and then the short plan may not have it
                if (run.Result.Findings.Any(f => f.Kind == FindingKind.Crash || f.Subject.StartsWith("Save: "))) Write($"{string.Join('\n', run.Result.Steps)}\n{run.Details.LastOrDefault()}");
            }
            catch (StepGeneratorFailed e)
            {
                Write($"seed {seed}: {e}");
            }
        });

        var syncs = results.Sum(r => r.Run.Done.Count);
        Write($"{results.Count} plans with {results.Sum(r => r.Run.Result.Steps.Count)} steps and {syncs} syncs took {watch.Elapsed.TotalMinutes:F1} minutes with {workers} at a time. "
            + string.Join(", ", FlexRun.Times.Select(t => $"{t.Key} {t.Value.TotalSeconds:F0} s")));
        WriteCoverage([.. results.SelectMany(r => r.Run.Done)]);
        foreach (var refused in FlexRun.Refused.GroupBy(r => r.Value.Split('\n')[0]).OrderByDescending(g => g.Count()).Take(15)) Write($"refused by LibLCM: {refused.Count()} kinds of steps, such as {refused.First().Key}");

        var failures = results.Where(r => r.Run.Result.Findings.Count > 0).GroupBy(r => Cause(r.Run.Result)).OrderByDescending(f => f.Count()).ToArray();
        foreach (var same in failures) Write($"{same.Count()} times {same.Key}, with seed {string.Join(", ", same.Select(f => f.Seed).Order().Take(5))}");
        var unknown = failures.Where(same => !same.First().Run.Result.Findings.All(FlexKnownFailures.IsKnown)).ToArray();
        await Parallel.ForEachAsync(unknown, options, async (same, _) =>
        {
            var shortest = await Shrink(same.MinBy(f => f.Run.Result.Steps.Count).Run);
            Write($"\n## {same.Key}, {same.Count()} times\n{Print(shortest)}");
        });
        unknown.Select(f => f.Key).Should().BeEmpty("a short plan for each is in the test's output");
    }

    private static async Task<FlexResult> PlaySeed(int seed, string[]? kinds = null, int? fwLite = null)
    {
        var generator = new FlexGenerator(seed, kinds, fwLite);
        var result = await FlexRun.Play(generator.Project, generator.Next, compareWithImport: seed % 5 == 0, passKnown: true);
        return result with { Result = result.Result with { Steps = [$"in {generator.Project}", .. result.Result.Steps] } };
    }

    private static async Task<FlexResult> Shrink(FlexResult failure)
    {
        var project = failure.Result.Steps[0];
        // The import is another judge, so it is only left out if it wasn't the one
        var withImport = failure.Result.Findings[0].Kind == FindingKind.DiffersFromImport;
        var best = await PlanShrinker.Shrink(failure.Result with { Steps = [.. failure.Result.Steps.Skip(1)] }, async steps =>
        {
            var played = await FlexRun.Play([project, .. steps], withImport, passKnown: true);
            return played.Result with { Steps = [.. played.Result.Steps.Skip(1)] };
        }, Simpler);
        return await FlexRun.Play([project, .. best.Steps], withImport, passKnown: true);
    }

    private static IEnumerable<string> Simpler(string step)
    {
        if (step.Split(" before ") is [var atEnd, _]) yield return atEnd;
        if (step.Split(' ') is ["text", .. var words, var text] && text is not ("a" or TwinTexts.None)) yield return $"text {string.Join(' ', words)} a";
    }

    private static string Cause(PlanResult result) => string.Join(" + ", result.Findings.Select(f => $"{f.Kind}: {f.Subject}").Order().Take(3));

    private void WriteCoverage(IReadOnlyList<DoneEdit>[] parts)
    {
        var kinds = parts.SelectMany(p => p).CountBy(d => (d.Subject, d.How)).ToArray();
        foreach (var how in kinds.GroupBy(k => k.Key.How).OrderByDescending(g => g.Count()))
            Write($"{how.Key}: {how.Count()}, {string.Join(", ", how.OrderByDescending(k => k.Value).Select(k => $"{k.Key.Subject} {k.Value}"))}");
        // In the same word or list item, between the same two syncs
        var pairs = parts.SelectMany(p => p.Where(d => d.Root != default).GroupBy(d => d.Root))
            .SelectMany(same => same.Select(d => d.Kind).Distinct().Order(StringComparer.Ordinal).ToArray() is var met ? met.SelectMany((a, i) => met.Skip(i + 1).Select(b => (a, b))) : [])
            .CountBy(pair => pair).ToArray();
        Write($"{kinds.Length} kinds of edits, and {pairs.Length} pairs of them met");
    }

    // A long run can be followed in a file, because the test's output only comes at the end
    private void Write(string text)
    {
        lock (FlexPlans.All)
        {
            output.WriteLine(text);
            if (Environment.GetEnvironmentVariable(OutputVariable) is { Length: > 0 } file) File.AppendAllText(file, text + "\n");
        }
    }

    private static string Print(FlexResult result) =>
        $"{string.Join('\n', result.Result.Steps)}\n=> {string.Join(", ", result.Result.Findings)}\n{result.Result.When}\n{string.Join('\n', result.Details.Take(6).Select(d => d[..Math.Min(d.Length, 700)]))}";

    private sealed class FlexSeedsFactAttribute : FactAttribute
    {
        public FlexSeedsFactAttribute()
        {
            if (Environment.GetEnvironmentVariable(SeedsVariable) is null or "") Skip = $"Only runs with {SeedsVariable}, such as 1000-1999";
        }
    }
}
