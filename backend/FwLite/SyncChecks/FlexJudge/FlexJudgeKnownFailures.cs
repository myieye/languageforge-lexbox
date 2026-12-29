using SyncChecks.Checks;
using static SyncChecks.Checks.FindingKind;

namespace SyncChecks.FlexJudge;

public static class FlexJudgeKnownFailures
{
    private const string VariantOfNothing =
        "On purpose: FLEx keeps the variant type and comment of a word whose main entry was deleted. FwLite can't show a variant of nothing, so it deletes the link with the entry.";

    private const string FirstLexemeForm =
        "On purpose: FLEx's edit screen makes the first lexeme form of a word a root. FwLite makes it a stem, which is what a new word gets in both.";

    public static IReadOnlyList<KnownFailure> All { get; } =
    [
        .. Bug("#3224", "FLEx also stores the two parts of a circumfix as allomorphs, and marks the whole as abstract.", "SameEditTests.Circumfix_Created",
        [
            new(DiffersFromFlex, "MoForm(not the lexeme form).(missing)", 2),
            new(DiffersFromFlex, "MoAffixAllomorph.IsAbstract"),
            new(DiffersFromFlex, "LexEntry.AlternateForms"),
        ]),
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
        .. Bug(KnownFailure.NoIssueFound, FirstLexemeForm, "SameTextAndFileEditTests.LexemeForm_Typed",
        [
            new(DiffersFromFlex, "MoStemAllomorph.MorphType", 2),
        ]),
    ];

    /// <summary>All that one bug leads to in one test, both in a synced project and in a FieldWorks project.</summary>
    private static IEnumerable<KnownFailure> Bug(string issue, string situation, string scenario, Finding[] findings) =>
        findings.Select(f => new KnownFailure(f.Kind, f.Subject, issue, situation) { Scenarios = new Dictionary<string, int> { [scenario] = f.Count, [scenario + SameEditComparison.FieldWorksProject] = f.Count } });
}
