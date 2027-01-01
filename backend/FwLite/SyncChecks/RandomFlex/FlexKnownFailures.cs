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
        .. Proposed("Meaning moved into another word and deleted there with its parent",
            "LibLCM alone: it leaves the grammatical info of a subsense in the old word, and deletes it through the new one. The old word still lists it in the file. No sync has run yet.",
            new Finding(FindingKind.RejectedByFlex, "Edit in FieldWorks: LexEntry.MorphoSyntaxAnalyses refers to something that is gone")),
        .. Proposed("Writing systems hidden", "A writing system that is hidden in FieldWorks stays in FwLite (#3204).",
            new(FindingKind.SidesDiffer, "WritingSystems.Vernacular (count)"), new(FindingKind.SidesDiffer, "WritingSystems.Analysis (count)")),
        .. Proposed("Merge that makes two words components of each other",
            "FieldWorks refuses such a loop on its screens, but a merge can make one. FwLite never has one (AddEntryComponentChange.WouldCreateLoop), so the sync takes the component away in FieldWorks, and the main entry with it. "
            + "FieldWorks breaks loops too, but only when it updates a project to a new version.",
            new(FindingKind.Damaged, "LexEntryRef.ComponentLexemes"), new(FindingKind.Damaged, "LexEntryRef.PrimaryLexemes"), new(FindingKind.Damaged, "LexEntryRef.ShowComplexFormsIn"),
            new(FindingKind.Echo, "FLEx files")),
        .. Proposed("Meaning of another word combined in FieldWorks with one that gets a text in FwLite",
            "Only examples and pictures show that a meaning of another word was combined with this one (MergedEntries). Without them it is a text that both sides changed, and FieldWorks' stays.",
            new Finding(FindingKind.LostEdit, "LexSense.Gloss, typed in FwLite")),
        .. Proposed("Links to two words, one without a text", "LinqToDB logs it and goes on, see SimulatorKnownFailures", new Finding(FindingKind.ErrorLogged, ErrorRecorder.SlowMode)),
    ];

    /// <summary>No failure, because nothing that a user has can get lost. Also proposed.</summary>
    public static readonly IReadOnlyDictionary<string, string> Allowed = new Dictionary<string, string>
    {
        ["Entries.Senses.SemanticDomains (order)"] = "Also a collection without an order, as in TwinRules",
        ["Entries.Senses.ExampleSentences.Translations (order)"] = "FieldWorks keeps them as a collection without an order, and lists them in the order of the file, which follows random ids",
    };

    /// <summary>A plan goes on after it, because it is only about what is shown. Damage ends a plan, so that the cause of each can be seen.</summary>
    public static bool IsPassed(Finding finding) => finding.Kind is FindingKind.SidesDiffer or FindingKind.DiffersFromImport or FindingKind.ErrorLogged && IsKnown(finding);

    public static bool IsAllowed(Finding finding) => finding.Kind is FindingKind.SidesDiffer or FindingKind.DiffersFromImport && Allowed.ContainsKey(finding.Subject);

    private static IEnumerable<KnownFailure> Proposed(string plan, string situation, params Finding[] findings) =>
        findings.Select(f => new KnownFailure(f.Kind, f.Subject, KnownFailure.NoIssueFound, $"Proposed: {situation}") { Scenarios = new Dictionary<string, int> { [plan] = f.Count } });

    /// <remarks>What differs from FieldWorks also differs from a new import, which a plan only looks at after that.</remarks>
    public static bool IsKnown(Finding finding) =>
        // A lost text can have many causes, so a random plan with one is always reported
        finding.Kind != FindingKind.LostEdit && All.Any(known => known.Subject == finding.Subject && (known.Kind == finding.Kind || (known.Kind, finding.Kind) == (FindingKind.SidesDiffer, FindingKind.DiffersFromImport)));
}
