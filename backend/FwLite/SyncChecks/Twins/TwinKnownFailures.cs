using SyncChecks.Checks;

namespace SyncChecks.Twins;

/// <summary>What is still wrong. Each has a plan in <see cref="TwinPlans"/>, which says when it is fixed.</summary>
public static class TwinKnownFailures
{
    public static IReadOnlyList<KnownFailure> All { get; } =
    [
    ];

    /// <summary>A random plan stops at the first difference, so it is known if that is.</summary>
    public static bool IsKnown(IReadOnlyList<Finding> findings) => findings.All(f => All.Any(known => WithoutStep(new(known.Kind, known.Subject)) == WithoutStep(f)));

    /// <summary>One fault shows up after many kinds of steps.</summary>
    public static string WithoutStep(Finding finding) => $"{finding.Kind}: {finding.Subject[(finding.Subject.IndexOf(": ", StringComparison.Ordinal) + 2)..]}";
}
