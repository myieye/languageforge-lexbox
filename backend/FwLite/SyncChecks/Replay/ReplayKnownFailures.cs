using SyncChecks.Checks;
using static SyncChecks.Checks.FindingKind;

namespace SyncChecks.Replay;

/// <summary>Open bugs that replay runs into. The issue numbers are those of sillsdev/languageforge-lexbox.</summary>
public static class ReplayKnownFailures
{
    public static IReadOnlyList<KnownFailure> All => [.. InTheNormalRun, .. OutsideTheNormalRun];

    private static IReadOnlyList<KnownFailure> InTheNormalRun { get; } =
    [
        .. SameBug("#3204",
            "FLEx hid or removed writing systems. Sync adds them back to FLEx.",
            (Damaged, "(shared settings).(created)", [("cf1566a28cb7", 2)]),
            (Damaged, "(shared settings).Abbreviation", [("cf1566a28cb7", 3)]),
            (Damaged, "LangProject.AnalysisWss", [("cf1566a28cb7", 1)]),
            (Damaged, "LangProject.CurAnalysisWss", [("cf1566a28cb7", 1)]),
            (Damaged, "LangProject.CurVernWss", [("cf1566a28cb7", 1)]),
            (Damaged, "LangProject.VernWss", [("cf1566a28cb7", 1)]),
            (DiffersFromImport, "WritingSystems.Analysis (count)", [("cf1566a28cb7", 1)]),
            (DiffersFromImport, "WritingSystems.Vernacular (count)", [("cf1566a28cb7", 1)]),
            (Echo, "Forward, FLEx files", [("cf1566a28cb7", 1)])),

        .. SameBug(KnownFailure.NoIssueFound,
            "Two homographs both had the number 0 in FLEx, before and after the user's edits. Such numbers come from Send/Receive. The sync numbers them, as liblcm does when one of them changes.",
            (Damaged, "LexEntry.HomographNumber", [("73f56f17d9d2", 2)]),
            (DiffersFromImport, "Entries.HomographNumber", [("73f56f17d9d2", 2)]),
            (Echo, "Forward, FLEx files", [("73f56f17d9d2", 1)])),

        .. SameBug(KnownFailure.NoIssueFound,
            "FLEx added a part of speech. Sync creates it too, but at another place in the list.",
            (WrongValue, "CmPossibilityList.Possibilities", [("6ec6a25d6087", 1)])),

        .. SameBug(KnownFailure.NoIssueFound,
            "FLEx added a translation that isn't a free translation. Sync creates it as a free translation.",
            (WrongValue, "CmTranslation.Type", [("fac44ee798af", 1), ("a2c7779e90db", 1), ("594857a4001e", 1)])),

        .. SameBug(KnownFailure.NoIssueFound,
            "FLEx deleted a publication. Sync then stores a change for each entry that was in it, though deleting the publication already did that.",
            (Echo, "Backward, RemovePublicationChange", [("46de7b5cf060", 2364), ("89ec3eceb976", 601)])),

        .. SameBug(KnownFailure.NoIssueFound,
            "FLEx deleted the complex form reference of an entry. Sync empties the reference but leaves it there.",
            (NotApplied, "LexEntryRef.(deleted)", [("5f0db1e9c379", 2), ("cdaa868cb260", 2), ("89ec3eceb976", 2)])),

        .. SameBug(KnownFailure.NoIssueFound,
            "FLEx chose another default font for a writing system. Sync adds the new one to the file, but the old one is still marked as the default there. FwLite users can't choose a font yet.",
            (WrongValue, "(writing system file).special/external-resources", [("594857a4001e", 1)])),

        .. SameBug(KnownFailure.NoIssueFound,
            "Sync gives new audio the fonts and the spelling dictionary of its text, as FLEx's own button for adding audio does. The FLEx user had set up these two differently. Audio has no text that would use them.",
            (WrongValue, "(writing system file).special/external-resources", [("cf1566a28cb7", 1)]),
            (WrongValue, "(shared settings).SpellCheckingId", [("cf1566a28cb7", 1)])),

        .. SameBug("#3204",
            "FLEx replaced a writing system that has an old code, which FLEx would shorten today. Sync can't add it back to FLEx under that code, so only FwLite keeps it. On the way back, sync adds the new one to FLEx beside the old one.",
            (DiffersFromImport, "WritingSystems.Analysis (count)", [("547cdc6ee4d9", 1)]),
            (DiffersFromImport, "WritingSystems.Vernacular (count)", [("547cdc6ee4d9", 1)]),
            (WrongValue, "LangProject.AnalysisWss", [("547cdc6ee4d9", 1)]),
            (WrongValue, "LangProject.CurAnalysisWss", [("547cdc6ee4d9", 1)]),
            (WrongValue, "LangProject.CurVernWss", [("547cdc6ee4d9", 1)]),
            (WrongValue, "LangProject.VernWss", [("547cdc6ee4d9", 1)])),

        .. SameBug(KnownFailure.NoIssueFound,
            "The names of two private languages are missing in FLEx's files. Sync fills them in from FwLite, which creates the shared settings with an entry for each. The fourth object is the entry of the writing system that sync adds on the way back.",
            (Damaged, "(shared settings).(created)", [("547cdc6ee4d9", 4)]),
            (Echo, "Forward, FLEx files", [("547cdc6ee4d9", 1)])),

        .. SameBug(KnownFailure.NoIssueFound,
            "A writing system with an old code and the one with the shortened code get the same abbreviation when liblcm opens the project again. The edit of one changed the other.",
            (LostOnSave, "WritingSystems.Analysis.Abbreviation", [("547cdc6ee4d9", 1)]),
            (LostOnSave, "WritingSystems.Vernacular.Abbreviation", [("547cdc6ee4d9", 1)])),

        .. SameBug(KnownFailure.NoIssueFound,
            "FLEx uses its own names for registered languages, so the sync takes back two names. The second one brings the abbreviation from above to both lists.",
            (Echo, "Backward, jsonPatch:WritingSystem", [("547cdc6ee4d9", 2)]),
            (SecondSyncNotEmpty, "Backward again, jsonPatch:WritingSystem", [("547cdc6ee4d9", 2)])),

        .. SameBug(KnownFailure.NoIssueFound,
            "FLEx added a part of speech. FwLite doesn't sync its abbreviation, and sync fills it in from the name.",
            (WrongValue, "PartOfSpeech.Abbreviation", [("2612c66affb0", 1), ("e1173e162cf7", 1)])),

        .. SameBug(KnownFailure.NoIssueFound,
            "FLEx moved a sense that is used in texts to another entry. When sync moves such a sense, liblcm points the word analysis at an allomorph of the new entry and copies its text. It adds the old form as one if none is exactly equal, where the FLEx user had the new entry's own form, which differs only in its recordings.",
            (Damaged, "WfiMorphBundle.Form", [("46de7b5cf060", 4)]),
            (WrongValue, "WfiMorphBundle.Morph", [("46de7b5cf060", 3)]),
            (WrongValue, "LexEntry.AlternateForms", [("46de7b5cf060", 3)]),
            (Damaged, "MoForm(not the lexeme form).(created)", [("46de7b5cf060", 3)])),

        .. SameBug(KnownFailure.NoIssueFound,
            "Reversal entries only go from FLEx to FwLite, so far. On the way back sync gives FwLite FLEx's old ones again. FwLite users can't edit them yet.",
            (Echo, "Backward, CreateReversalEntryChange", [("46de7b5cf060", 2)]),
            (Echo, "Backward, jsonPatch:ReversalEntry", [("cf1566a28cb7", 1)])),

        .. SameBug(KnownFailure.NoIssueFound,
            "liblcm leaves out an empty list of pronunciations when it saves an entry. Nothing is lost. The wrong value is such an entry, in which FLEx added a pronunciation that FwLite doesn't support.",
            (Damaged, "LexEntry.Pronunciations (EmptyVsMissing)", [("cf1566a28cb7", 941)]),
            (WrongValue, "LexEntry.Pronunciations", [("cf1566a28cb7", 1)])),

        .. SameBug(KnownFailure.NoIssueFound,
            "FLEx merged an entry into another. FieldWorks' own merge, which sync uses, reads every custom field of both. liblcm then writes an empty element for one that can have several languages and has no text. No text is changed or lost.",
            (Damaged, "LexEntry.(custom field) (EmptyVsMissing)", [("f84968209677", 1)])),

        .. SameBug(KnownFailure.NoIssueFound,
            "FLEx added a second reference from a variant to a main entry it already had one to. FwLite shows both as one link.",
            (NotApplied, "LexEntryRef(variant).(created)", [("fad224e434ea", 1), ("9fa123437514", 1)])),

        .. SameBug(KnownFailure.NoIssueFound,
            "FLEx added a variant reference without a main entry. FwLite doesn't show it, so sync can't create it.",
            (NotApplied, "LexEntryRef(variant).(created)", [("2612c66affb0", 1)])),
    ];

    /// <summary>
    /// The same for commits that only a full run replays, traced by Claude on December 30, 2026. No person has approved these.
    /// lab-notes/replays.md lists every commit that has been replayed.
    /// </summary>
    private static IReadOnlyList<KnownFailure> OutsideTheNormalRun { get; } =
    [
        .. SameBug(KnownFailure.NoIssueFound,
            "FLEx deleted the complex form reference of an entry. It had a type and no components. Sync takes out the type and leaves an empty reference, as liblcm does when both are cleared.",
            (NotApplied, "LexEntryRef.(deleted)", [("c53a530d84e1", 5), ("8b74151edd13", 1), ("61e79327ccf5", 1), ("669b9af703c7", 1), ("416f0dcfee43", 8), ("2f6153c2226d", 3), ("b862c9104873", 1), ("1dfdb749997e", 1), ("f107578de4ff", 1), ("d4206a7769a6", 4), ("0b15943683bb", 1), ("c1cef53a7d2c", 1), ("7e32ea336740", 1)])),

        .. SameBug(KnownFailure.NoIssueFound,
            "FLEx added or deleted a reference that says nothing: a complex form without a type and components, or a variant without a main entry. FwLite doesn't show it, so sync leaves FLEx as it was.",
            (NotApplied, "LexEntryRef.(deleted)", [("f531bb5eea10", 2), ("1ec435292622", 1), ("668a62ae7fb9", 1), ("0ff2edb440a1", 2), ("dbd16b871c84", 1), ("36055aa26e9b", 1), ("6af6529cdd15", 4), ("4d36319f4875", 1), ("83bdb60fecde", 1), ("2498af3dd670", 1), ("47542ec72d84", 1), ("134fa9724b30", 1)]),
            (NotApplied, "LexEntryRef.(created)", [("69a24b0d7cf6", 1), ("d20ade48fba3", 1)]),
            (NotApplied, "LexEntryRef(variant).(deleted)", [("416f0dcfee43", 1), ("120da58da810", 1)]),
            (NotApplied, "LexEntryRef(variant).(created)", [("9dec9a02bbf2", 1)])),

        .. SameBug(KnownFailure.NoIssueFound,
            "FLEx deleted a variant reference together with its main entry. Sync deletes only the main entry, and liblcm leaves the reference with its type, as it does when a FLEx user deletes only the main entry.",
            (NotApplied, "LexEntryRef(variant).(deleted)", [("a6f833f33eaf", 1)])),

        .. SameBug(KnownFailure.NoIssueFound,
            "FLEx deleted the main entry of a variant and changed the type of the reference that is left. FwLite has no link without a main entry, so sync doesn't know the new type, and FLEx keeps the old one.",
            (NotApplied, "LexEntryRef(variant).VariantEntryTypes", [("6f4141322c40", 1), ("fe23cf6a2f66", 1)])),

        .. SameBug(KnownFailure.NoIssueFound,
            "FLEx added a part of speech. FwLite doesn't sync its abbreviation, and sync fills it in from the name.",
            (WrongValue, "PartOfSpeech.Abbreviation", [("b86fb585b2f9", 1), ("61e79327ccf5", 3), ("416f0dcfee43", 3), ("8818ec955fa0", 1), ("36055aa26e9b", 1), ("2f6153c2226d", 2), ("6af6529cdd15", 3), ("b7dc3f74e90d", 1), ("335142376d1e", 1), ("d4206a7769a6", 2), ("6ec6a25d6087", 2), ("2307f8a179d1", 2), ("4d36319f4875", 1), ("83bdb60fecde", 1), ("ae793e352171", 1)])),

        .. SameBug(KnownFailure.NoIssueFound,
            "FLEx added a part of speech. Sync creates it too, but at another place in the list.",
            (WrongValue, "CmPossibilityList.Possibilities", [("61e79327ccf5", 1), ("416f0dcfee43", 1), ("2f6153c2226d", 1), ("d4206a7769a6", 1), ("2307f8a179d1", 1), ("4d36319f4875", 1), ("83bdb60fecde", 1)])),

        .. SameBug(KnownFailure.NoIssueFound,
            "FLEx chose another default font for a writing system. Sync adds the new one to the file, but the old one is still marked as the default there. FwLite users can't choose a font yet.",
            (WrongValue, "(writing system file).special/external-resources", [("0ff2edb440a1", 1), ("a812bfe882a3", 1), ("416f0dcfee43", 1), ("da7ab13ace70", 1), ("ed23e06340f3", 1), ("a8094c9a0b4c", 1), ("cf69f3796da5", 1), ("30495e3ce79c", 1), ("4460401389a8", 1)])),

        .. SameBug(KnownFailure.NoIssueFound,
            "FLEx added a pronunciation, which FwLite doesn't support, to an entry with an empty list of them. liblcm leaves out the empty list when it saves the entry.",
            (WrongValue, "LexEntry.Pronunciations", [("f531bb5eea10", 2), ("5edd41a1bc30", 1), ("6af6529cdd15", 5), ("7e78a0808756", 1), ("a6f833f33eaf", 5), ("2fb7b6a884e0", 1), ("15f75eb9af03", 1), ("5975b832b000", 1), ("9965b4c413fd", 1), ("134fa9724b30", 2), ("49fdc9c54ffd", 1), ("ac128ab2114a", 1)])),

        .. SameBug(KnownFailure.NoIssueFound,
            "FLEx added a translation that isn't a free translation. Sync creates it as a free translation.",
            (WrongValue, "CmTranslation.Type", [("83b9fdc5dd09", 1)])),

        .. SameBug(KnownFailure.NoIssueFound,
            "Sync numbers homographs one after the other. These entries end with the number they had, but liblcm dated them on the way. FLEx dated them in this commit too.",
            (Damaged, "LexEntry.DateModified (nothing else changed)", [("416f0dcfee43", 4), ("b7dc3f74e90d", 1), ("a8094c9a0b4c", 1), ("d95016652f26", 1)])),

        .. SameBug(KnownFailure.NoIssueFound,
            "FLEx left a homograph number on an entry without a headword, for example when the headword was cleared. Words without a headword have the number 0 in FwLite, and sync corrects it in FLEx.",
            (DiffersFromImport, "Entries.HomographNumber", [("36055aa26e9b", 1), ("6354686c9540", 1), ("d4153ca52d8c", 1), ("09c281204449", 1), ("9965b4c413fd", 1), ("1d22f42b6e7c", 1)]),
            (Echo, "Forward, FLEx files", [("36055aa26e9b", 1), ("6354686c9540", 1), ("d4153ca52d8c", 1), ("09c281204449", 1), ("9965b4c413fd", 1), ("1d22f42b6e7c", 1)]),
            (Damaged, "LexEntry.HomographNumber", [("36055aa26e9b", 1), ("6354686c9540", 1), ("d4153ca52d8c", 1), ("09c281204449", 1), ("9965b4c413fd", 1), ("1d22f42b6e7c", 1)])),

        .. SameBug(KnownFailure.NoIssueFound,
            "FLEx moved a sense that is used in a text to a new entry. When sync moves such a sense, liblcm copies the old form into the word analysis, and adds it to the new entry as an allomorph if that has another form.",
            (Damaged, "WfiMorphBundle.Form", [("52c9b3e32c28", 1), ("416f0dcfee43", 1), ("6192daed173e", 1), ("46431225888f", 1)]),
            (WrongValue, "WfiMorphBundle.Morph", [("416f0dcfee43", 1), ("6192daed173e", 1)]),
            (WrongValue, "LexEntry.AlternateForms", [("416f0dcfee43", 1), ("6192daed173e", 1)]),
            (Damaged, "MoForm(not the lexeme form).(created)", [("416f0dcfee43", 1), ("6192daed173e", 1)])),

        .. SameBug(KnownFailure.NoIssueFound,
            "FLEx had an example sentence that is only a space, and an old merge spoiled the mark that keeps it. FLEx reads it as empty now. Sync takes the empty text out.",
            (WrongValue, "LexExampleSentence.Example (EmptyVsMissing)", [("7c0a91a8f3d5", 1), ("5fcc62f803db", 1), ("3d3d6492102c", 1)])),

        .. SameBug(KnownFailure.NoIssueFound,
            "FLEx gave two senses the same new part of speech and made one new grammatical info object for both. Sync changes the object that one of them had and uses that for both.",
            (WrongValue, "LexSense.MorphoSyntaxAnalysis", [("8818ec955fa0", 1), ("aa5475c21480", 1), ("ae793e352171", 1)])),

        .. SameBug(KnownFailure.NoIssueFound,
            "Reversal entries only go from FLEx to FwLite, so far. On the way back sync gives FwLite FLEx's old ones again. FwLite users can't edit them yet.",
            (Echo, "Backward, delete:ReversalEntry", [("416f0dcfee43", 1), ("5ef6d26db592", 1)]),
            (Echo, "Backward, CreateReversalEntryChange", [("0230b8719be1", 1), ("e617dd76a474", 1)])),

        .. SameBug("#3204",
            "FLEx hid writing systems, or removed private ones from the project. Sync adds them back to FLEx.",
            (DiffersFromImport, "WritingSystems.Vernacular (count)", [("46be07a2d2c1", 1), ("776ceaa96f20", 1), ("ed23e06340f3", 1)]),
            (Echo, "Forward, FLEx files", [("46be07a2d2c1", 1), ("776ceaa96f20", 1), ("5e92fe1282d7", 1), ("ed23e06340f3", 1)]),
            (Damaged, "LangProject.CurVernWss", [("46be07a2d2c1", 1), ("776ceaa96f20", 1), ("ed23e06340f3", 1)]),
            (Damaged, "LangProject.VernWss", [("776ceaa96f20", 1)]),
            (DiffersFromImport, "WritingSystems.Analysis (count)", [("5e92fe1282d7", 1)]),
            (Damaged, "LangProject.AnalysisWss", [("5e92fe1282d7", 1)]),
            (Damaged, "LangProject.CurAnalysisWss", [("5e92fe1282d7", 1)]),
            (Damaged, "(shared settings).(created)", [("5e92fe1282d7", 1)])),

        .. SameBug(KnownFailure.NoIssueFound,
            "Two homographs both had the number 0 in FLEx after the user's edits. Such numbers come from Send/Receive. The sync numbers them, as liblcm does when one of them changes.",
            (DiffersFromImport, "Entries.HomographNumber", [("7efeca067837", 2)]),
            (Echo, "Forward, FLEx files", [("7efeca067837", 1)]),
            (Damaged, "LexEntry.HomographNumber", [("7efeca067837", 2)])),

        .. SameBug("#3204",
            "FLEx replaced a writing system that has an old code, which FLEx would shorten today. Sync can't add it back to FLEx under that code, so only FwLite keeps it. On the way back, sync adds the new one to FLEx beside the old one.",
            (DiffersFromImport, "WritingSystems.Analysis (count)", [("ab2c9c6db661", 1), ("659ac6c510be", 1)]),
            (DiffersFromImport, "WritingSystems.Vernacular (count)", [("ab2c9c6db661", 1), ("659ac6c510be", 1)]),
            (WrongValue, "LangProject.AnalysisWss", [("ab2c9c6db661", 1), ("659ac6c510be", 1)]),
            (WrongValue, "LangProject.CurAnalysisWss", [("ab2c9c6db661", 1), ("659ac6c510be", 1)]),
            (WrongValue, "LangProject.CurVernWss", [("ab2c9c6db661", 1), ("659ac6c510be", 1)]),
            (WrongValue, "LangProject.VernWss", [("ab2c9c6db661", 1), ("659ac6c510be", 1)])),

        .. SameBug(KnownFailure.NoIssueFound,
            "The new writing system from above has no entry in the shared settings. Sync creates one when it adds it.",
            (Damaged, "(shared settings).(created)", [("ab2c9c6db661", 1)])),

        .. SameBug(KnownFailure.NoIssueFound,
            "A writing system with an old code and the one with the shortened code get the same abbreviation when liblcm opens the project again. The edit of one changed the other, and sync takes that and two names back.",
            (LostOnSave, "WritingSystems.Analysis.Abbreviation", [("ab2c9c6db661", 1)]),
            (LostOnSave, "WritingSystems.Vernacular.Abbreviation", [("ab2c9c6db661", 1)]),
            (Echo, "Backward, jsonPatch:WritingSystem", [("ab2c9c6db661", 2)]),
            (SecondSyncNotEmpty, "Backward again, jsonPatch:WritingSystem", [("ab2c9c6db661", 2)])),

        .. SameBug(KnownFailure.NoIssueFound,
            "liblcm leaves out an empty list of pronunciations when it saves an entry. Nothing is lost.",
            (Damaged, "LexEntry.Pronunciations (EmptyVsMissing)", [("659ac6c510be", 768)])),
    ];

    private static IEnumerable<KnownFailure> SameBug(string issue, string situation,
        params (FindingKind Kind, string Subject, (string Commit, int Count)[] Commits)[] findings) =>
        findings.Select(f => new KnownFailure(f.Kind, f.Subject, issue, situation)
        {
            Scenarios = f.Commits.ToDictionary(c => RevisionPair.ScenarioOf(c.Commit), c => c.Count),
        });
}
