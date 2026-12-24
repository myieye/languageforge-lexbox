using SyncChecks.Checks;
using static SyncChecks.Checks.FindingKind;

namespace SyncChecks.FlexJudge;

public static class FlexJudgeKnownFailures
{
    private const string MovedToEntryWithoutSenses =
        "FwLite moves a sense to an entry that has none. InsertSense then calls Add, which leaves its grammatical info in the old entry, where Insert would take it along. "
        + "The next merge in FLEx Bridge deletes the info as unused, so the sense loses its part of speech.";

    public static IReadOnlyList<KnownFailure> All { get; } =
    [
        .. Bug(KnownFailure.NoIssueFound, MovedToEntryWithoutSenses, "SameEditTests.Sense_MovedToAnEntryWithoutSenses", [new(DiffersFromFlex, "LexEntry.MorphoSyntaxAnalyses", 2)]),
        .. Bug(KnownFailure.NoIssueFound, MovedToEntryWithoutSenses, "FlexJudgeGeneratedTests.Untidy", InfoInOldEntry),
        .. Bug(KnownFailure.NoIssueFound, MovedToEntryWithoutSenses, "FlexJudgeGeneratedTests.FilledIn", InfoInOldEntry),
        // Another sense still uses the info here, so the repair tool leaves it alone
        .. Bug(KnownFailure.NoIssueFound, MovedToEntryWithoutSenses, "FlexJudgeSena3Tests.Sena3", [InfoInOldEntry[0]]),
        .. Bug(KnownFailure.NoIssueFound,
            "FLEx gives every sense grammatical info, with or without a part of speech. Sync creates none for a sense without a part of speech. FLEx's parser (HCLoader) goes by that info, so it doesn't know such an entry.",
            "SameEditTests.EntriesWithoutPartOfSpeech_Created", [new(DiffersFromFlex, "LexEntry.MorphoSyntaxAnalyses", 2), new(DiffersFromFlex, "LexSense.MorphoSyntaxAnalysis", 2)]),
        .. Bug(KnownFailure.NoIssueFound,
            "FLEx gives a new infix the position in which it can stand, and creates that environment if the project has none. Sync leaves it out, and FLEx's parser (HCLoader) skips an infix without one.",
            "SameEditTests.Affixes_Created", [new(DiffersFromFlex, "MoAffixAllomorph.Position", 2), new(DiffersFromFlex, "PhPhonData.Environments"), new(DiffersFromFlex, "PhEnvironment.(missing)")]),
        .. Bug("#3224", "FLEx also stores the two parts of a circumfix as allomorphs, and marks the whole as abstract.", "SameEditTests.Circumfix_Created",
        [
            new(DiffersFromFlex, "MoForm(not the lexeme form).(missing)", 2),
            new(DiffersFromFlex, "MoAffixAllomorph.IsAbstract"),
            new(DiffersFromFlex, "LexEntry.AlternateForms"),
        ]),
        .. Bug(KnownFailure.NoIssueFound,
            "Sync adds the components of a new complex form in the order in which it comes across the entries. FLEx makes the first one that is added the primary one, under which a root-based dictionary lists the complex form.",
            "SameEditTests.Components_Added", [new(DiffersFromFlex, "LexEntryRef.PrimaryLexemes")]),
        .. Bug("#3246", "Two senses share their grammatical info. FLEx gives the edited one info of its own, and sync changes the info of both.", "SameEditTests.PartOfSpeechThatSensesShare_Changed",
        [
            new(DiffersFromFlex, "LexEntry.MorphoSyntaxAnalyses"),
            new(DiffersFromFlex, "LexSense.MorphoSyntaxAnalysis"),
            new(DiffersFromFlex, "LexSense.(part of speech)"),
            new(DiffersFromFlex, "WfiMorphBundle.Msa"),
        ]),
        .. Bug(KnownFailure.NoIssueFound,
            "A sense gets the part of speech of another sense of the entry. FLEx lets the two share their grammatical info, and sync leaves the entry with the same info twice.",
            "SameEditTests.PartOfSpeech_ChangedToThatOfAnotherSense", [new(DiffersFromFlex, "LexEntry.MorphoSyntaxAnalyses")]),
    ];

    private static Finding[] InfoInOldEntry =>
    [
        new(RejectedByFlex, "Delete, liblcm: LexSense.MorphoSyntaxAnalysis refers to something FLEx doesn't offer"),
        new(RejectedByFlex, "Delete, repair tool: UnusedRtElement"),
        new(RejectedByFlex, "Delete, repair tool: RemovingLinkToNonexistingObject"),
    ];

    /// <summary>All that one bug leads to in one test.</summary>
    private static IEnumerable<KnownFailure> Bug(string issue, string situation, string scenario, Finding[] findings) =>
        findings.Select(f => new KnownFailure(f.Kind, f.Subject, issue, situation) { Scenarios = new Dictionary<string, int> { [scenario] = f.Count } });
}
