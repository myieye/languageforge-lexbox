using SyncChecks.Checks;
using static SyncChecks.Checks.FindingKind;

namespace SyncChecks.FlexJudge;

public static class FlexJudgeKnownFailures
{
    private const string VariantOfNothing =
        "On purpose: FLEx keeps the variant type and comment of a word whose main entry was deleted. FwLite can't show a variant of nothing, so it deletes the link with the entry.";

    private const string FirstLexemeForm =
        "On purpose: FLEx's edit screen makes the first lexeme form of a word a root. FwLite makes it a stem, which is what a new word gets in both.";

    private const string GrammaticalInfoInTexts =
        "On purpose: when FLEx merges a sense into another one, texts that are analysed with it lose its grammatical info. FwLite gives them that of the other sense.";

    private const string SubsenseOfCombinedSense =
        "FLEx keeps a subsense below the sense that its parent was merged into. In a synced project it is behind the other senses in FwLite, so sync moves it there, to the top level.";

    public static IReadOnlyList<KnownFailure> All { get; } =
    [
        .. Bug("#111 on the fork",
            "Changing the part of speech removes the inflection features of the old one. FLEx leaves the emptied feature structure behind, and sync removes that too, on purpose. Nothing is lost.",
            "SameEditTests.AnalysedSenses_Edited",
        [
            new(DiffersFromFlex, "LexSense.MorphoSyntaxAnalysis"),
            new(DiffersFromFlex, "LexEntry.MorphoSyntaxAnalyses"),
            new(DiffersFromFlex, "WfiMorphBundle.Msa", 2),
        ]),
        .. Bug(KnownFailure.NoIssueFound, VariantOfNothing, "SameEntryEditTests.Senses_Edited",
        [
            new(DiffersFromFlex, "LexEntry.EntryRefs"),
            new(DiffersFromFlex, "LexEntryRef(variant).(missing)"),
        ]),
        .. Bug(KnownFailure.NoIssueFound, GrammaticalInfoInTexts, "SameEditTests.AnalysedSenses_MergedAndCombined", [new(DiffersFromFlex, "WfiMorphBundle.Msa")]),
        .. OnlyWhenSynced(KnownFailure.NoIssueFound, SubsenseOfCombinedSense, "SameEditTests.EntriesWithCombinedSenses_Merged",
        [
            new(DiffersFromFlex, "LexEntry.Senses"),
            new(DiffersFromFlex, "LexSense.Senses"),
            new(DiffersFromFlex, "LexSense.(owner)"),
        ]),
        .. Bug(KnownFailure.NoIssueFound, FirstLexemeForm, "SameTextAndFileEditTests.LexemeForm_Typed",
        [
            new(DiffersFromFlex, "MoStemAllomorph.MorphType", 2),
        ]),
    ];

    /// <summary>All that one bug leads to in one test, both in a synced project and in a FieldWorks project.</summary>
    private static IEnumerable<KnownFailure> Bug(string issue, string situation, string scenario, Finding[] findings) =>
        findings.Select(f => new KnownFailure(f.Kind, f.Subject, issue, situation) { Scenarios = new Dictionary<string, int> { [scenario] = f.Count, [scenario + SameEditComparison.FieldWorksProject] = f.Count } });

    private static IEnumerable<KnownFailure> OnlyWhenSynced(string issue, string situation, string scenario, Finding[] findings) =>
        findings.Select(f => new KnownFailure(f.Kind, f.Subject, issue, situation) { Scenarios = new Dictionary<string, int> { [scenario] = f.Count } });
}
