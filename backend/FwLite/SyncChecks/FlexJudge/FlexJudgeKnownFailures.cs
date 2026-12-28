using SyncChecks.Checks;
using static SyncChecks.Checks.FindingKind;

namespace SyncChecks.FlexJudge;

public static class FlexJudgeKnownFailures
{
    public static IReadOnlyList<KnownFailure> All { get; } =
    [
        .. Bug(KnownFailure.NoIssueFound,
            "FLEx gives a new infix the position in which it can stand, and creates that environment if the project has none. Sync leaves it out, and FLEx's parser (HCLoader) skips an infix without one.",
            "SameEditTests.Affixes_Created", [new(DiffersFromFlex, "MoAffixAllomorph.Position", 2), new(DiffersFromFlex, "PhPhonData.Environments"), new(DiffersFromFlex, "PhEnvironment.(missing)")]),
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
    ];

    /// <summary>All that one bug leads to in one test.</summary>
    private static IEnumerable<KnownFailure> Bug(string issue, string situation, string scenario, Finding[] findings) =>
        findings.Select(f => new KnownFailure(f.Kind, f.Subject, issue, situation) { Scenarios = new Dictionary<string, int> { [scenario] = f.Count } });
}
