namespace SyncChecks.Checks;

/// <summary>
/// Decides whether a scenario passes. It has to find exactly the failures listed for it:
/// one that isn't listed is a new bug, and a listed one that is gone or has another count has to be corrected in the list.
/// </summary>
public static class Verdict
{
    public static void AssertOnlyKnownFailures(string scenario, IReadOnlyCollection<Finding> findings, IEnumerable<KnownFailure> knownFailures)
    {
        var problems = Problems(scenario, findings, knownFailures);
        if (problems.Count > 0) Assert.Fail($"{scenario}:{Environment.NewLine}{string.Join(Environment.NewLine, problems)}");
    }

    public static IReadOnlyList<string> Problems(string scenario, IReadOnlyCollection<Finding> findings, IEnumerable<KnownFailure> knownFailures)
    {
        var problems = new List<string>();
        var unexplained = findings.ToList();
        foreach (var known in knownFailures.Where(k => k.Scenarios.ContainsKey(scenario)))
        {
            var expected = new Finding(known.Kind, known.Subject, known.Scenarios[scenario]);
            if (known.Kind == FindingKind.NothingToActOn) problems.Add("A scenario that tests nothing can't be a known failure. Change or remove it.");
            else if (!unexplained.Remove(expected)) problems.Add($"Known failure that no longer happens like this: {expected} ({known.Issue})");
        }
        problems.AddRange(unexplained.Select(f => $"New: {f}"));
        return problems;
    }
}
