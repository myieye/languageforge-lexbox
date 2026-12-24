using SyncChecks.Checks;
using static SyncChecks.Checks.FindingKind;

namespace SyncChecks.Footprint;

public static class FootprintKnownFailures
{
    private const string CountsPartOfSpeech =
        "SenseSync sets a part of speech without counting it. If nothing else changed, FwHeadless sees 0 changes and doesn't send the edit to FLEx users.";

    private const string DeletedPartOfSpeech =
        "Sync deletes a part of speech in FLEx before it reads the entries, and FLEx clears it on its senses. Sync takes that for an edit in FLEx, so it stores a pointless change for each sense, and a new part of speech that a sense got in FwLite is lost on both sides.";

    private const string DeletedListItem =
        "The same order of steps as with a deleted part of speech, but for a list only the deleted item is removed again. That stores a pointless change and loses nothing.";

    private const string TranslationWithoutId = "A translation that was created without an id gets another id on each side. The next sync removes it and adds it again.";

    private const string HiddenWritingSystem = "FLEx keeps a hidden writing system. Sync takes it for deleted, and fails because it can't create it again.";

    private const string DeletedWritingSystem = "Sync doesn't delete writing systems in FwLite, so it takes one that FLEx deleted for new and adds it to FLEx again.";

    private const string DefaultWritingSystem =
        "The headwords in links between entries come from the default vernacular writing system, and FwLite's differ from FLEx's when that isn't the first one any more.";

    private const string CreatedWritingSystem =
        "Sync leaves the font of a new writing system to FLEx on purpose, and FwLite gets it only with the next sync. If Send/Receive failed after that, every later sync fails.";

    private const string RetryAddsWritingSystemAgain =
        "Send/Receive failed after a sync that added a writing system to FwLite. Every later sync fails, because the old synced state doesn't have it and FwLite does.";

    private const string NamelessWritingSystem = "FLEx allows a writing system without a language name, for example a private one, but WritingSystemValidator requires it.";
    private const string NamelessComplexFormType = "FLEx allows a complex form type without a name, but ComplexFormTypeValidator requires it.";
    private const string NamelessSemanticDomain =
        "FLEx allows a semantic domain without a name or abbreviation, but SemanticDomainValidator requires both. An import doesn't validate them.";

    private const string PublicationCopies = "FwLite keeps a copy of a publication in each entry that is in it, and the copies keep the old name.";

    private const string EmbeddedObject =
        "The id of an object embedded in text is copied as 8 characters. JSON replaces the ones that aren't valid Unicode, which about one id in five has, and sync writes the damaged id to FLEx.";

    public static IReadOnlyList<KnownFailure> All { get; } =
    [
        .. Bug(KnownFailure.NoIssueFound, CountsPartOfSpeech, "PartOfSpeechTests.PartOfSpeechOfTheOnlySense_EditedInFwLite", OnlyPartOfSpeechChanged),
        .. Bug(KnownFailure.NoIssueFound, CountsPartOfSpeech, "PartOfSpeechTests.PartOfSpeech_ClearedInFwLite", OnlyPartOfSpeechChanged),
        .. Bug(KnownFailure.NoIssueFound, CountsPartOfSpeech, "PartOfSpeechTests.PartOfSpeechOfADerivationalAffix_EditedInFwLite", OnlyPartOfSpeechChanged),
        .. Bug("#3246", "Two senses share their grammatical info. Setting the part of speech of one changes the shared object, so the other sense changes too, and on the next sync also in FwLite.",
            "PartOfSpeechTests.PartOfSpeechOfOneOfTwoSensesThatShareIt_EditedInFwLite",
        [
            new(CountMismatch, "FLEx (made changes, reported none)"),
            new(CountMismatch, "FwLite (made changes, reported none)", 2),
            new(Damaged, "MoStemMsa.PartOfSpeech"),
            new(Damaged, "LexSense.(part of speech)"),
            new(NotApplied, "MoStemMsa.(created)"),
            new(NotApplied, "MoStemMsa.PartOfSpeech"),
            new(NotApplied, "LexEntry.MorphoSyntaxAnalyses"),
            new(NotApplied, "LexSense.MorphoSyntaxAnalysis"),
            new(SidesDiffer, "Entries.Senses.PartOfSpeechId"),
            new(SidesDiffer, "Entries.Senses.PartOfSpeech.Id"),
            new(SidesDiffer, "Entries.Senses.PartOfSpeech.Name"),
            new(SidesDiffer, "Entries.Senses.PartOfSpeech.Predefined"),
            new(SecondSyncNotEmpty, "SetPartOfSpeechChange"),
        ]),
        .. Bug(KnownFailure.NoIssueFound, DeletedPartOfSpeech, "PartOfSpeechTests.PartOfSpeechWithNestedOnes_DeletedInFwLite",
            [new(StoredChangesDiffer, "SetPartOfSpeechChange, expected 0", 18), new(CountMismatch, "FwLite (made changes, reported none)")]),
        .. Bug(KnownFailure.NoIssueFound, DeletedPartOfSpeech, "ReplacedListItemTests.PartOfSpeech",
        [
            new(WrongValue, "MoStemMsa.PartOfSpeech"),
            new(WrongValue, "LexSense.(part of speech)"),
            new(Damaged, "FwLite Sense.PartOfSpeech"),
            new(Damaged, "FwLite Sense.PartOfSpeechId"),
            new(StoredChangesDiffer, "SetPartOfSpeechChange, expected 0"),
            new(CountMismatch, "FwLite (made changes, reported none)"),
        ]),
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
        .. Bug("#3246", "An entry has two complex form references. Sync adds a new component once from the side of each entry, and each time to another reference.",
            "HiddenNeighbourTests.ComponentAddedBesideTwoComplexFormReferences",
        [
            new(Damaged, "LexEntryRef.ComponentLexemes"),
            new(SidesDiffer, "Entries.Components.ComponentEntryId", 2),
            new(SidesDiffer, "Entries.Components.ComponentHeadword", 2),
            new(SecondSyncNotEmpty, "SetOrderChange:ComplexFormComponent"),
        ]),
        .. Bug("#3246", "UpdateEntryProxy has no way to set a morph type. It only prints that, and the next sync undoes the edit in FwLite.", "EntryTests.MorphType_EditedInFwLite",
        [
            new(CountMismatch, "FLEx (reported changes, made none)"),
            new(NotApplied, "MoStemAllomorph.MorphType"),
            new(SidesDiffer, "Entries.MorphType"),
            new(SecondSyncNotEmpty, "jsonPatch:Entry"),
        ]),
        .. Bug("#2868", TranslationWithoutId, "ExampleTests.EntryWithTranslationsWithoutIds_CreatedInFwLite", TranslationsGetAnotherId),
        .. Bug("#2868", TranslationWithoutId, "ExampleTests.EntryWithTranslationsWithoutIds_CreatedAndEditedInFwLite", TranslationsGetAnotherId),
        .. Bug("#3224", "FLEx also stores the two parts of a circumfix as allomorphs.", "EntryTests.Entry_CreatedInFwLite(Circumfix)",
        [
            new(NotApplied, "LexEntry.AlternateForms"),
            new(NotApplied, "MoAffixAllomorph.(created)", 2),
            new(NotApplied, "MoAffixAllomorph.Form", 2),
            new(NotApplied, "MoAffixAllomorph.MorphType", 2),
        ]),
        .. Bug("#3237", "A component that names a sense of another entry than the component entry.",
            "ComplexFormTests.ComponentLinkedToASenseOfAnotherEntry_AddedInFwLite", [new(Crash, "Sync: InvalidOperationException in FwDataMiniLcmApi")]),
        .. Bug("#3204", HiddenWritingSystem, "WritingSystemTests.WritingSystem_HiddenInFlex", [CannotCreateInFlex("Sync")]),
        .. Bug("#3204", HiddenWritingSystem, "WritingSystemTests.DefaultWritingSystem_HiddenInFlex", [CannotCreateInFlex("Sync")]),
        .. Bug("#3204", HiddenWritingSystem, "WritingSystemTests.HiddenWritingSystem_ShownAgainInFlex", [CannotCreateInFlex("First edit")]),
        .. Bug("#3204", DeletedWritingSystem, "WritingSystemTests.WritingSystem_DeletedInFlex", DeletedWritingSystemIsBack),
        .. Bug("#3204", DeletedWritingSystem, "WritingSystemTests.WritingSystem_DeletedInFlexWhileTextInItIsEditedInFwLite",
            [.. DeletedWritingSystemIsBack, new(Damaged, "MoStemAllomorph.Form")]),
        .. Bug(KnownFailure.NoIssueFound, DefaultWritingSystem, "WritingSystemTests.DefaultWritingSystem_MovedToTheEndInFlex",
        [
            new(SidesDiffer, "Entries.ComplexForms.ComplexFormHeadword", 4),
            new(SidesDiffer, "Entries.ComplexForms.ComponentHeadword", 4),
            new(SidesDiffer, "Entries.Components.ComplexFormHeadword", 4),
            new(SidesDiffer, "Entries.Components.ComponentHeadword", 4),
        ]),
        .. Bug("#2770", "A writing system that is in both lists is one object in FLEx and two in FwLite. The other one gets the change with the next sync.",
            "WritingSystemTests.WritingSystemInBothLists_EditedInFwLite",
            [new(SidesDiffer, "WritingSystems.Analysis.Abbreviation"), new(SecondSyncNotEmpty, "jsonPatch:WritingSystem")]),
        .. Bug(KnownFailure.NoIssueFound, RetryAddsWritingSystemAgain, "WritingSystemTests.WritingSystem_AddedInFlex",
            [new(Crash, "Retry: DuplicateObjectException in CrdtWritingSystemApi.CreateWritingSystem")]),
        .. Bug(KnownFailure.NoIssueFound, RetryAddsWritingSystemAgain, "WritingSystemTests.WritingSystem_AddedInTheMiddleInFlex",
            [new(Crash, "Retry: DuplicateObjectException in CrdtWritingSystemApi.CreateWritingSystem")]),
        .. Bug(KnownFailure.NoIssueFound, CreatedWritingSystem, "WritingSystemTests.WritingSystem_CreatedInFwLite(Vernacular)", CreatedWritingSystemDiffers("Vernacular")),
        .. Bug(KnownFailure.NoIssueFound, CreatedWritingSystem, "WritingSystemTests.WritingSystem_CreatedInFwLite(Analysis)", CreatedWritingSystemDiffers("Analysis")),
        .. Bug(KnownFailure.NoIssueFound, "An edit in FwLite after sync read the entries and before it saved the synced state. The next sync takes it for undone in FLEx.",
            "InterruptedSyncTests.EditBetweenTheSyncAndSavingItsState",
            [new(NotApplied, "LexSense.Gloss"), new(Damaged, "FwLite Sense.Gloss")]),
        .. Bug(KnownFailure.NoIssueFound,
            "Sync creates a private writing system in FLEx without the language name it has in FwLite. Every later sync then fails, because WritingSystemValidator requires a name. The font isn't copied either, on purpose.",
            "WritingSystemTests.PrivateWritingSystem_AddedInFwLite",
        [
            new(SidesDiffer, "WritingSystems.Vernacular.Name"),
            new(SidesDiffer, "WritingSystems.Vernacular.Font"),
            new(Crash, "Second sync: ValidationException in MiniLcmValidators.ValidateAndThrow"),
        ]),
        .. Bug(KnownFailure.NoIssueFound, PublicationCopies, "ListTests.PublicationName_EditedInFwLite", [new(SidesDiffer, "Entries.PublishIn.Name", 53)]),
        .. Bug(KnownFailure.NoIssueFound, PublicationCopies, "ListTests.PublicationName_EditedInFlex", [new(SidesDiffer, "Entries.PublishIn.Name", 53)]),
        .. Bug(KnownFailure.NoIssueFound, "Sync refuses to move a translation to another example sentence, and stops without syncing anything.",
            "ExampleTests.Translation_MovedToAnotherExampleInFlex", [new(Crash, "Sync: MoveNotSupportedException in SyncContext")]),
        .. Bug(KnownFailure.NoIssueFound, "To move a component to the end, sync removes it and adds it again. With that, FLEx also starts to show the complex form under it.",
            "ComplexFormTests.Components_ReorderedInFwLite", [new(Damaged, "LexEntryRef.ShowComplexFormsIn")]),
        .. Bug(KnownFailure.NoIssueFound, "To move a component to the end, sync removes it and adds it again. With that, FLEx also starts to show the complex form under it.",
            "FullEntryInFwLiteTests.EveryList_Reordered", [new(Damaged, "LexEntryRef.ShowComplexFormsIn")]),
        .. Bug(KnownFailure.NoIssueFound, NamelessWritingSystem, "NoEditTests.Oddity_Imported(writing system without a name)", [FailsValidation("Setup")]),
        .. Bug(KnownFailure.NoIssueFound, NamelessWritingSystem, "NoEditTests.Oddity_AddedAfterTheImport(writing system without a name)", [FailsValidation("Sync")]),
        .. Bug(KnownFailure.NoIssueFound, NamelessComplexFormType, "NoEditTests.Oddity_Imported(complex form type without a name)", [FailsValidation("Setup")]),
        .. Bug(KnownFailure.NoIssueFound, NamelessComplexFormType, "NoEditTests.Oddity_AddedAfterTheImport(complex form type without a name)", [FailsValidation("Sync")]),
        .. Bug(KnownFailure.NoIssueFound, NamelessSemanticDomain, "NoEditTests.Oddity_AddedAfterTheImport(semantic domain without a name)", [FailsValidation("Sync")]),
        .. Bug(KnownFailure.NoIssueFound, NamelessSemanticDomain, "NoEditTests.Oddity_AddedAfterTheImport(semantic domain without an abbreviation)", [FailsValidation("Sync")]),
        .. Bug(KnownFailure.NoIssueFound, EmbeddedObject, "NoEditTests.Oddity_AddedAfterTheImport(embedded object whose id isn't valid text)",
            [new(Damaged, "LexSense.Definition (StyleOnly)")]),
        .. Bug(KnownFailure.NoIssueFound, EmbeddedObject, "NoEditTests.Oddity_Imported(embedded object whose id isn't valid text)",
            [new(Damaged, "LexSense.Definition (StyleOnly)"), new(StoredChangesDiffer, "jsonPatch:Sense, expected 0")]),
    ];

    private static Finding[] OnlyPartOfSpeechChanged =>
        [new(CountMismatch, "FLEx (made changes, reported none)"), new(CountMismatch, "FwLite (made changes, reported none)")];

    private static Finding[] TranslationsGetAnotherId =>
    [
        new(SidesDiffer, "Entries.Senses.ExampleSentences.Translations (missing)", 2),
        new(SidesDiffer, "Entries.Senses.ExampleSentences.Translations (extra)", 2),
        new(SecondSyncNotEmpty, "AddTranslationChange", 2),
        new(SecondSyncNotEmpty, "RemoveTranslationChange", 2),
    ];

    private static Finding[] CreatedWritingSystemDiffers(string list) =>
    [
        new(SidesDiffer, $"WritingSystems.{list}.Font"),
        new(SecondSyncNotEmpty, "jsonPatch:WritingSystem"),
        new(Crash, "Retry: DuplicateObjectException in CrdtWritingSystemApi.CreateWritingSystem"),
    ];

    private static Finding[] DeletedWritingSystemIsBack =>
    [
        new(Damaged, "LangProject.CurVernWss"),
        new(Damaged, "LangProject.VernWss"),
        new(Damaged, "(writing system file).(created)"),
        new(Damaged, "(shared settings).(created)"),
    ];

    private static Finding CannotCreateInFlex(string step) => new(Crash, $"{step}: DuplicateObjectException in FwDataMiniLcmApi.CreateWritingSystem");

    private static Finding FailsValidation(string step) => new(Crash, $"{step}: ValidationException in MiniLcmValidators.ValidateAndThrow");

    /// <summary>All that one bug leads to in one scenario.</summary>
    private static IEnumerable<KnownFailure> Bug(string issue, string situation, string scenario, Finding[] findings) =>
        findings.Select(f => new KnownFailure(f.Kind, f.Subject, issue, situation) { Scenarios = new Dictionary<string, int> { [scenario] = f.Count } });
}
