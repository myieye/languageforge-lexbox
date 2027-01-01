using System.Collections.Concurrent;
using System.Diagnostics;
using SyncChecks.Checks;
using SyncChecks.Projects;
using SyncChecks.Simulator.RandomRuns;
using Xunit.Abstractions;

namespace SyncChecks.Simulator.ManyDevices;

/// <summary>The commits of real syncs reach many devices in any order, see <see cref="DevicesRun"/>.</summary>
public class ManyDevicesTests(ITestOutputHelper output)
{
    /// <summary>The seeds of a long run, such as 1000-1999. Better with <see cref="ChainCommits.StepVariable"/>, which has far more commits to choose from.</summary>
    public const string SeedsVariable = "SYNC_CHECKS_DEVICE_SEEDS";

    /// <summary>A seed and the steps of a shortened plan, to play only that: <c>101: a stores; b restarts</c></summary>
    public const string PlanVariable = "SYNC_CHECKS_DEVICE_PLAN";

    [Fact]
    public async Task OnePlan()
    {
        if (Environment.GetEnvironmentVariable(PlanVariable)?.Split(": ") is not [var seed, var plan])
        {
            output.WriteLine($"Skipped: {PlanVariable} isn't set");
            return;
        }
        var (run, _, _) = Project(await ChainCommits.Get(), ProjectOf(int.Parse(seed)));
        await using var _1 = run;
        var result = await run.Play(plan.Split("; "));
        output.WriteLine($"{string.Join(", ", result.Findings)}, {result.When}\n{string.Join('\n', run.Details)}");
        result.Findings.Should().BeEmpty();
    }

    // Xunit shows nothing before the end
    private static readonly string Progress = Path.Combine(TestData.CacheFolder, "devices.txt");
    private static readonly Lock ProgressLock = new();

    private void Report(string line)
    {
        output.WriteLine(line);
        lock (ProgressLock) File.AppendAllLines(Progress, [line]);
    }

    [Fact]
    public async Task DevicesWithTheSameCommits_AreEqual()
    {
        var range = (Environment.GetEnvironmentVariable(SeedsVariable) is { Length: > 0 } seeds ? seeds : "1-20").Split('-').Select(int.Parse).ToArray();
        File.Delete(Progress);
        var commits = await ChainCommits.Get();
        var watch = Stopwatch.StartNew();
        var failures = new ConcurrentBag<(int Seed, PlanResult Result)>();
        var slow = new ConcurrentBag<int>();
        var sizes = new ConcurrentBag<(int Before, int Chosen, int Steps)>();
        var seedsOfProjects = Enumerable.Range(range[0], range[^1] - range[0] + 1).GroupBy(ProjectOf);
        await Parallel.ForEachAsync(seedsOfProjects, new ParallelOptions { MaxDegreeOfParallelism = 3 }, async (same, _) =>
        {
            var (run, chosen, before) = Project(commits, same.Key);
            await using var _1 = run;
            foreach (var seed in same)
            {
                var steps = Plan([.. before, .. chosen], chosen, seed);
                var result = await run.Play(steps);
                sizes.Add((before.Count, chosen.Count, steps.Count));
                if (result.Findings.Any(IsSlowMapper)) slow.Add(seed);
                result = result with { Findings = [.. result.Findings.Where(f => !IsSlowMapper(f))] };
                if (result.Findings.Count == 0) continue;
                failures.Add((seed, result));
                Report($"seed {seed}: {string.Join(", ", result.Findings)}, {result.When}");
            }
        });
        Report($"{sizes.Count} plans from {ChainCommits.Source} took {watch.Elapsed.TotalMinutes:F1} minutes, on average with {sizes.Average(s => s.Before):F0} commits before, {sizes.Average(s => s.Chosen):F0} in the plan and {sizes.Average(s => s.Steps):F0} steps");
        if (!slow.IsEmpty) Report($"linq2db's mapper went into its slow mode with seed {string.Join(", ", slow.Order())}");
        Report($"Milliseconds for each: {string.Join(", ", DevicesRun.Time.Select(t => $"{t.Key} {t.Value / sizes.Count:F0}"))}");
        foreach (var finding in failures.SelectMany(f => f.Result.Findings).Select(f => $"New: {f.Kind}: {f.Subject}").Distinct()) Report(finding);
        // One bug can show in many ways, so the most frequent ones are enough
        foreach (var (rank, same) in failures.GroupBy(f => $"{f.Result.Findings[0].Kind}: {f.Result.Findings[0].Subject}").OrderByDescending(g => g.Count()).Index())
        {
            Report($"\n{same.Key}, with seed {string.Join(", ", same.Select(f => f.Seed).Order())}");
            if (rank >= 2) continue;
            var (seed, failure) = same.MinBy(f => f.Result.Steps.Count);
            var (run, _, before) = Project(commits, ProjectOf(seed));
            await using var _1 = run;
            var shortest = await PlanShrinker.Shrink(failure, run.Play, maxRuns: 150);
            await run.Play(shortest.Steps); // for the details
            Report($"The shortest plan that was found for it, after {before.Count} commits of the import:\n{string.Join('\n', shortest.Steps)}\n=> {string.Join(", ", shortest.Findings)}, {shortest.When}\n{string.Join('\n', run.Details.Take(20))}");
        }
        failures.Select(f => f.Seed).Should().BeEmpty("a short plan for each is in the test's output");
    }

    /// <summary>
    /// linq2db logs an error when it expected bytes in a column and finds text, and then reads the rows more slowly. That probably comes from a null in the first row, which has no type in SQLite.
    /// The data is right. The stored columns always have one type, so it comes from a query. Plans that run into it are counted in the output.
    /// </summary>
    private static bool IsSlowMapper(Finding finding) => finding is { Kind: FindingKind.ErrorLogged, Subject: "LinqToDB.Data.DataConnection" };

    /// <summary>Making a project takes longer than a plan, so ten seeds share one.</summary>
    private static int ProjectOf(int seed) => seed / 10;

    private static (DevicesRun Run, IReadOnlyList<ChainCommit> Chosen, IReadOnlyList<ChainCommit> Before) Project(ChainCommits commits, int seed)
    {
        var random = new Random(seed);
        var (before, chosen) = commits.Choose(random, random.Next(3, 30));
        chosen = ChainCommits.WithStandingClocks(chosen, random);
        return (new DevicesRun(before, chosen.ToDictionary(c => c.Number)), chosen, before);
    }

    /// <summary>Edits that rarely meet by chance. Without the second, only one plan in 20 noticed rows that were written before the deleted ones went.</summary>
    private static readonly string[][] Meetings =
    [
        // A late commit takes back what a later one did to a word that neither names: Y is no longer a homograph of X
        ["a edits restore-form X Y, at the future", "b edits delete-entry X Y", "a gets edits of b", "a stores"],
        // One portion deletes a link and makes another one between the same words
        ["a edits component X Y", "b gets edits of a", "b stores", "a edits remove-component X Y", "a edits component X Y", "b gets edits of a", "b stores"],
    ];

    /// <summary>
    /// A late move saves a meaning from the later delete of its old word, and the example in it, though no commit after the move names that. It has to come last: a commit from before
    /// the example would make its row again, whatever was wrong with it.
    /// </summary>
    private static readonly string[] LastMeeting =
        ["a edits new-sense X Y", "a edits example X Y", "a edits gloss Y X", "a edits note Y X", "b gets edits of a", "b stores", "a edits delete-entry X Y, at the future", "b edits move X Y", "a gets edits of b", "a stores"];

    private static IReadOnlyList<string> Plan(IReadOnlyList<ChainCommit> all, IReadOnlyList<ChainCommit> chosen, int seed)
    {
        var random = new Random(seed);
        var targets = all.SelectMany(c => c.Changes).Where(c => !c.FillsList).Select(c => c.Object).Distinct().Select(id => id.ToString("N")[..8]).ToArray();
        // Few, so that edits meet
        random.Shuffle(targets);
        targets = targets[..Math.Min(targets.Length, random.Next(2, 9))];
        List<string> steps = [$"snapshots every {(random.Next(4) == 0 ? 100 : random.Next(1, 12))} changes", .. chosen.Select(c => $"with {c.Number}")];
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
        foreach (var meeting in Meetings)
        {
            if (targets.Length < 2 || random.Next(2) == 0) continue;
            random.Shuffle(targets);
            steps.InsertRange(random.Next(chosen.Count + 1, steps.Count + 1), meeting.Select(step => step.Replace("X", targets[0]).Replace("Y", targets[1])));
        }
        if (targets.Length >= 2 && random.Next(2) == 0)
        {
            var words = all.SelectMany(c => c.Changes).Where(c => c.Row.ToJsonString().Contains("CreateEntryChange")).Select(c => c.Object.ToString("N")[..8]).Distinct().ToArray();
            random.Shuffle(words);
            foreach (var name in DevicesRun.Names) steps.AddRange([.. chosen.Select(c => $"{name} gets {c.Number}"), .. DevicesRun.Names.Where(other => other != name).Select(other => $"{name} gets edits of {other}"), $"{name} stores"]);
            if (words.Length >= 2) steps.AddRange(LastMeeting.Select(step => step.Replace("X", words[0]).Replace("Y", words[1])));
        }
        return steps;
    }
}
