namespace SyncChecks.Checks;

/// <summary>A bug that is still open. It excuses one finding, with one count, in each of the scenarios it lists, and nothing else.</summary>
/// <param name="Issue">The issue number, or <see cref="NoIssueFound"/></param>
/// <param name="Situation">When it happens, precise enough to reproduce it. No project content.</param>
public record KnownFailure(FindingKind Kind, string Subject, string Issue, string Situation)
{
    public const string NoIssueFound = "no issue found";

    /// <summary>The scenarios it happens in, with the count each one finds.</summary>
    public required IReadOnlyDictionary<string, int> Scenarios { get; init; }
}
