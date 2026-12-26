using SyncChecks.Checks;
using static SyncChecks.Checks.FindingKind;

namespace SyncChecks.Footprint;

public static class FootprintKnownFailures
{
    private const string DeletedListItem =
        "Sync deletes the item in FLEx before it reads the entries, and FLEx takes it out of their lists. Sync takes that for an edit in FLEx, so it removes the item again. That stores a pointless change and loses nothing.";

    private const string HiddenWritingSystem = "FLEx keeps a hidden writing system. Sync takes it for deleted in FLEx and new in FwLite, so FLEx shows it again.";

    private const string DeletedWritingSystem = "Sync doesn't delete writing systems in FwLite, so it takes one that FLEx deleted for new and adds it to FLEx again.";

    private const string DefaultWritingSystem =
        "The headwords in links between entries come from the default vernacular writing system, and FwLite's differ from FLEx's when that isn't the first one any more.";

    private const string CreatedWritingSystem =
        "Sync leaves the font of a new writing system to FLEx on purpose, and FwLite gets it only with the next sync.";

    private const string PublicationCopies = "FwLite keeps a copy of a publication in each entry that is in it, and the copies keep the old name.";

    public static IReadOnlyList<KnownFailure> All { get; } =
    [
        .. Bug(KnownFailure.NoIssueFound, DeletedListItem, "ReplacedListItemTests.SemanticDomain", [new(StoredChangesDiffer, "RemoveSemanticDomainChange, expected 0")]),
        .. Bug(KnownFailure.NoIssueFound, DeletedListItem, "ReplacedListItemTests.ComplexFormType", [new(StoredChangesDiffer, "RemoveComplexFormTypeChange, expected 0")]),
        .. Bug(KnownFailure.NoIssueFound, "Deleting a publication in FwLite leaves it in the entries that are in it. Only the next sync takes it out, after FLEx did.",
            "ReplacedListItemTests.Publication", [new(StoredChangesDiffer, "RemovePublicationChange, expected 0", 47), new(Damaged, "FwLite Entry.PublishIn", 46)]),
        .. Bug("#3246", "FLEx numbers homographs when a form changes. FwLite gets the numbers only with the next sync.",
            "EntryTests.LexemeForm_BecomesAHomographInFwLite",
            [new(SidesDiffer, "Entries.HomographNumber", 2), new(SecondSyncNotEmpty, "jsonPatch:Entry", 2)]),
        .. Bug("#3246", "FLEx gives the first component of an entry the type 'unspecified complex form'. FwLite gets it only with the next sync.",
            "ComplexFormTests.FirstComponent_AddedInFwLite",
        [
            new(Damaged, "LexEntryRef.ComplexEntryTypes"),
            new(SidesDiffer, "Entries.ComplexFormTypes (extra)"),
            new(SecondSyncNotEmpty, "AddComplexFormTypeChange"),
        ]),
        .. Bug(KnownFailure.NoIssueFound, "Send/Receive failed after a sync that added homographs to FwLite whose numbers have gaps or occur twice. The next sync numbers them again in FLEx. The cause isn't known.",
            "NoEditTests.Homographs_AddedAfterTheImport", [new(ChangedByRetry, "FLEx LexEntry.HomographNumber", 3)]),
        .. Bug(KnownFailure.NoIssueFound, "An entry has two complex form references. FwLite shows a new component last. FLEx adds it to the first reference, but sync to the second, because the last component is in that one.",
            "HiddenNeighbourTests.ComponentAddedBesideTwoComplexFormReferences",
            [new(Damaged, "LexEntryRef.ComponentLexemes"), new(NotApplied, "LexEntryRef.ComponentLexemes")]),
        .. Bug("#3224", "FLEx also stores the two parts of a circumfix as allomorphs.", "EntryTests.Entry_CreatedInFwLite(Circumfix)",
        [
            new(NotApplied, "LexEntry.AlternateForms"),
            new(NotApplied, "MoAffixAllomorph.(created)", 2),
            new(NotApplied, "MoAffixAllomorph.Form", 2),
            new(NotApplied, "MoAffixAllomorph.MorphType", 2),
        ]),
        .. Bug("#3204", HiddenWritingSystem, "WritingSystemTests.WritingSystem_HiddenInFlex", [new(Damaged, "LangProject.CurVernWss")]),
        .. Bug("#3204", HiddenWritingSystem, "WritingSystemTests.DefaultWritingSystem_HiddenInFlex", [new(Damaged, "LangProject.CurVernWss")]),
        .. Bug("#3204", "A hidden writing system that FLEx shows again must not become its default, so it goes behind the first shown one in FwLite too.",
            "WritingSystemTests.DefaultWritingSystem_HiddenInFlex",
            [new(Damaged, "FwLite WritingSystems.Vernacular"), new(StoredChangesDiffer, "SetOrderChange:WritingSystem, expected 0")]),
        .. Bug(KnownFailure.NoIssueFound, DefaultWritingSystem, "WritingSystemTests.DefaultWritingSystem_HiddenInFlex", HeadwordsDiffer),
        .. Bug("#3204", HiddenWritingSystem, "WritingSystemTests.WritingSystem_HiddenTwiceInFlex", [new(Damaged, "LangProject.CurVernWss")]),
        .. Bug("#3204", DeletedWritingSystem, "WritingSystemTests.WritingSystem_DeletedInFlex", DeletedWritingSystemIsBack),
        .. Bug("#3204", DeletedWritingSystem, "WritingSystemTests.WritingSystem_DeletedInFlexWhileTextInItIsEditedInFwLite",
            [.. DeletedWritingSystemIsBack, new(Damaged, "MoStemAllomorph.Form")]),
        .. Bug(KnownFailure.NoIssueFound, DefaultWritingSystem, "WritingSystemTests.DefaultWritingSystem_MovedToTheEndInFlex", HeadwordsDiffer),
        .. Bug("#2770", "A writing system that is in both lists is one object in FLEx and two in FwLite. The other one gets the change with the next sync.",
            "WritingSystemTests.WritingSystemInBothLists_EditedInFwLite",
            [new(SidesDiffer, "WritingSystems.Analysis.Abbreviation"), new(SecondSyncNotEmpty, "jsonPatch:WritingSystem")]),
        .. Bug(KnownFailure.NoIssueFound, CreatedWritingSystem, "WritingSystemTests.WritingSystem_CreatedInFwLite(Vernacular)", CreatedWritingSystemDiffers("Vernacular")),
        .. Bug(KnownFailure.NoIssueFound, CreatedWritingSystem, "WritingSystemTests.WritingSystem_CreatedInFwLite(Analysis)", CreatedWritingSystemDiffers("Analysis")),
        .. Bug(KnownFailure.NoIssueFound, "An edit in FwLite after sync read the entries and before it saved the synced state. The next sync takes it for undone in FLEx.",
            "InterruptedSyncTests.EditBetweenTheSyncAndSavingItsState",
            [new(NotApplied, "LexSense.Gloss"), new(Damaged, "FwLite Sense.Gloss")]),
        .. Bug(KnownFailure.NoIssueFound, CreatedWritingSystem, "WritingSystemTests.PrivateWritingSystem_AddedInFwLite", CreatedWritingSystemDiffers("Vernacular")),
        .. Bug(KnownFailure.NoIssueFound, PublicationCopies, "ListTests.PublicationName_EditedInFwLite", [new(SidesDiffer, "Entries.PublishIn.Name", 53)]),
        .. Bug(KnownFailure.NoIssueFound, PublicationCopies, "ListTests.PublicationName_EditedInFlex", [new(SidesDiffer, "Entries.PublishIn.Name", 53)]),
        .. Bug(KnownFailure.NoIssueFound, "Sync refuses to move a translation to another example sentence, and stops without syncing anything.",
            "ExampleTests.Translation_MovedToAnotherExampleInFlex", [new(Crash, "Sync: MoveNotSupportedException in SyncContext")]),
    ];

    private static Finding[] CreatedWritingSystemDiffers(string list) =>
    [
        new(SidesDiffer, $"WritingSystems.{list}.Font"),
        new(SecondSyncNotEmpty, "jsonPatch:WritingSystem"),
    ];

    private static Finding[] DeletedWritingSystemIsBack =>
    [
        new(Damaged, "LangProject.CurVernWss"),
        new(Damaged, "LangProject.VernWss"),
        new(Damaged, "(writing system file).(created)"),
        new(Damaged, "(shared settings).(created)"),
    ];

    private static Finding[] HeadwordsDiffer =>
    [
        new(SidesDiffer, "Entries.ComplexForms.ComplexFormHeadword", 4),
        new(SidesDiffer, "Entries.ComplexForms.ComponentHeadword", 4),
        new(SidesDiffer, "Entries.Components.ComplexFormHeadword", 4),
        new(SidesDiffer, "Entries.Components.ComponentHeadword", 4),
    ];

    /// <summary>All that one bug leads to in one scenario.</summary>
    private static IEnumerable<KnownFailure> Bug(string issue, string situation, string scenario, Finding[] findings) =>
        findings.Select(f => new KnownFailure(f.Kind, f.Subject, issue, situation) { Scenarios = new Dictionary<string, int> { [scenario] = f.Count } });
}
