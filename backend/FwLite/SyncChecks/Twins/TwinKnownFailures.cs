using SyncChecks.Checks;
using static SyncChecks.Checks.FindingKind;

namespace SyncChecks.Twins;

/// <summary>What is still wrong. Each has a plan in <see cref="TwinPlans"/>, which says when it is fixed.</summary>
public static class TwinKnownFailures
{
    public static IReadOnlyList<KnownFailure> All { get; } =
    [
        .. Bug("Empty text after the last one", "A formatted text ends with a piece that has no text. FwLite stores that piece, FieldWorks leaves it out, so the next sync sees a difference.",
            [new(TwinsDiffer, "add e: Entries.Note")]),
        .. Bug("Reference with an empty text", "ExampleSentenceValidator doesn't look at the reference, so FwLite stores an empty one. FieldWorks stores none.",
            [new(TwinsDiffer, "set : Entries.Senses.ExampleSentences.Reference")]),
        .. Bug("Non-breaking space at the end of a headword",
            "FwLite only trims spaces from the headword that a link shows (QueryLinkName), FieldWorks projects also non-breaking spaces and direction marks (LcmHelpers.WhitespaceChars).",
            [new(TwinsDiffer, "link e: Entries.ComplexForms.ComponentHeadword"), new(TwinsDiffer, "link e: Entries.Components.ComponentHeadword")]),
        .. Bug("Word without a morph type merged", "In FieldWorks a word without a morph type takes that of the word that is merged into it (MergeObject). In FwLite it stays without one until the next sync.",
            [new(TwinsDiffer, "merge e: Entries.MorphType")]),
        .. Bug("Complex form types merged", "After a merge, LexEntryMerge puts the types of the word that is gone first, FwLite those of the one that stays. Both have all types.",
            [new(TwinsDiffer, "merge e: Entries.ComplexFormTypes (order)")]),
    ];

    private static IEnumerable<KnownFailure> Bug(string plan, string situation, Finding[] findings) =>
        findings.Select(f => new KnownFailure(f.Kind, f.Subject, KnownFailure.NoIssueFound, situation) { Scenarios = new Dictionary<string, int> { [plan] = f.Count } });

    /// <summary>A random plan stops at the first difference, so it is known if that is.</summary>
    public static bool IsKnown(IReadOnlyList<Finding> findings) => findings.All(f => All.Any(known => WithoutStep(new(known.Kind, known.Subject)) == WithoutStep(f)));

    /// <summary>One fault shows up after many kinds of steps.</summary>
    public static string WithoutStep(Finding finding) => $"{finding.Kind}: {finding.Subject[(finding.Subject.IndexOf(": ", StringComparison.Ordinal) + 2)..]}";
}
