using System.Diagnostics;
using SyncChecks.Checks;
using Xunit.Abstractions;

namespace SyncChecks.Twins;

/// <summary>The same edits in a FieldWorks project and in an FwLite project, without a sync. Both must then hold the same.</summary>
public class TwinTests(ITestOutputHelper output)
{
    /// <summary>The seeds of the long run, such as 1000-1999</summary>
    public const string SeedsVariable = "SYNC_CHECKS_TWIN_SEEDS";
    /// <summary>Only these kinds of steps in the long run, with commas between them</summary>
    public const string KindsVariable = "SYNC_CHECKS_TWIN_KINDS";

    public const string OutputVariable = "SYNC_CHECKS_TWIN_OUTPUT";

    [TwinSeedsFact]
    public async Task ManyRandomPlans()
    {
        var range = Environment.GetEnvironmentVariable(SeedsVariable)!.Split('-').Select(int.Parse).ToArray();
        var only = Environment.GetEnvironmentVariable(KindsVariable) is { Length: > 0 } kinds ? kinds.Split(',') : null;
        await using var projects = await TwinProjects.Create();
        var watch = Stopwatch.StartNew();
        var failures = new Dictionary<string, List<PlanResult>>();
        var steps = new Dictionary<string, int>();
        for (var seed = range[0]; seed <= range[^1]; seed++)
        {
            var result = await TwinRun.Play(projects, new TwinGenerator(seed, only).Next);
            foreach (var kind in result.Steps.SelectMany(step => step.Split(" & ")).Select(step => TwinStep.Parse(step).Kind)) steps[kind] = steps.GetValueOrDefault(kind) + 1;
            if (result.Findings.Count == 0) continue;
            // One fault shows up after many kinds of steps
            var subject = WithoutStep(result.Findings[0]);
            if (!failures.TryGetValue(subject, out var same)) failures[subject] = same = [];
            same.Add(result);
        }
        Write($"{range[^1] - range[0] + 1} plans took {watch.Elapsed.TotalMinutes:F1} minutes. FieldWorks project read again {projects.Reopened} times. {TwinTimes.Print()}");
        Write(string.Join(", ", steps.OrderByDescending(kind => kind.Value).Select(kind => $"{kind.Key} {kind.Value}")));
        foreach (var (subject, same) in failures.OrderByDescending(f => f.Value.Count)) Write($"{same.Count} times {subject}");
        foreach (var (subject, same) in failures.OrderByDescending(f => f.Value.Count))
        {
            var shortest = await PlanShrinker.Shrink(same.MinBy(f => f.Steps.Count)!, plan => TwinRun.Play(projects, plan), TwinStep.Simpler);
            Write($"\n## {subject}, {same.Count} times\n{Print(shortest)}");
        }
        failures.Keys.Should().BeEmpty("a short plan for each is in the test's output");
    }

    private static string WithoutStep(Finding finding) => $"{finding.Kind}: {finding.Subject[(finding.Subject.IndexOf(": ", StringComparison.Ordinal) + 2)..]}";

    // A long run can be followed in a file, because the test's output only comes at the end
    private void Write(string text)
    {
        output.WriteLine(text);
        if (Environment.GetEnvironmentVariable(OutputVariable) is { Length: > 0 } file) File.AppendAllText(file, text + "\n");
    }

    private static string Print(PlanResult result) => $"{string.Join('\n', result.Steps)}\n=> {string.Join(", ", result.Findings)}\n{result.When}";

    private sealed class TwinSeedsFactAttribute : FactAttribute
    {
        public TwinSeedsFactAttribute()
        {
            if (Environment.GetEnvironmentVariable(SeedsVariable) is null or "") Skip = $"Only runs with {SeedsVariable}, such as 1000-1999";
        }
    }
}
