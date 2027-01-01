using SyncChecks.Checks;

namespace SyncChecks.RandomFlex;

/// <summary>What is still wrong. Each has a plan in <see cref="FlexPlans"/>. All are proposed: nobody else has judged them yet.</summary>
public static class FlexKnownFailures
{
    public static IReadOnlyList<KnownFailure> All { get; } =
    [
        .. Proposed("Complex form type put first",
            "FieldWorks keeps the types of a complex form in order. FwLite appends each new one (ComplexFormTypesDiffApi), and no later sync puts them right.",
            new Finding(FindingKind.SidesDiffer, "Entries.ComplexFormTypes (order)")),
    ];

    /// <summary>No failure, because nothing that a user has can get lost. Also proposed.</summary>
    public static readonly IReadOnlyDictionary<string, string> Allowed = new Dictionary<string, string>
    {
        ["Entries.Senses.ExampleSentences.Translations (order)"] = "FieldWorks keeps them as a collection without an order, and lists them in the order of the file, which follows random ids",
    };

    public static bool IsAllowed(Finding finding) => finding.Kind is FindingKind.SidesDiffer or FindingKind.DiffersFromImport && Allowed.ContainsKey(finding.Subject);

    private static IEnumerable<KnownFailure> Proposed(string plan, string situation, params Finding[] findings) =>
        findings.Select(f => new KnownFailure(f.Kind, f.Subject, KnownFailure.NoIssueFound, $"Proposed: {situation}") { Scenarios = new Dictionary<string, int> { [plan] = f.Count } });

    /// <remarks>What differs from FieldWorks also differs from a new import, which a plan only looks at after that.</remarks>
    public static bool IsKnown(Finding finding) =>
        All.Any(known => known.Subject == finding.Subject && (known.Kind == finding.Kind || (known.Kind, finding.Kind) == (FindingKind.SidesDiffer, FindingKind.DiffersFromImport)));
}
