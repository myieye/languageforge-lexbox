using SyncChecks.Checks;
using static SyncChecks.Checks.FindingKind;

namespace SyncChecks.Replay;

/// <summary>Open bugs that replay runs into. The issue numbers are those of sillsdev/languageforge-lexbox.</summary>
public static class ReplayKnownFailures
{
    public static IReadOnlyList<KnownFailure> All { get; } =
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

        .. SameBug("#3246",
            "Homograph numbers drift: FLEx numbers homographs itself, so the number FwLite syncs is overwritten or was already different",
            (Damaged, "LexEntry.HomographNumber", [("2612c66affb0", 1), ("46de7b5cf060", 1)]),
            (DiffersFromImport, "Entries.HomographNumber", [("2612c66affb0", 1), ("46de7b5cf060", 4), ("cf1566a28cb7", 1), ("594857a4001e", 2), ("73f56f17d9d2", 1)]),
            (NotApplied, "LexEntry.HomographNumber", [("2612c66affb0", 4), ("46de7b5cf060", 1), ("935e6a9e7834", 2), ("73f56f17d9d2", 1)]),
            (WrongValue, "LexEntry.HomographNumber", [("2612c66affb0", 12), ("46de7b5cf060", 3), ("a57a55e0f7d1", 2), ("594857a4001e", 4)])),

        .. SameBug("#3246",
            "The second sync takes back what the first could not write to FLEx: homograph numbers",
            (SecondSyncNotEmpty, "Backward again, jsonPatch:Entry", [("2612c66affb0", 17), ("46de7b5cf060", 5), ("935e6a9e7834", 2), ("a57a55e0f7d1", 2), ("594857a4001e", 4), ("73f56f17d9d2", 1)]),
            (SecondSyncNotEmpty, "Forward again, jsonPatch:Entry", [("2612c66affb0", 1), ("46de7b5cf060", 4), ("cf1566a28cb7", 1), ("594857a4001e", 2), ("73f56f17d9d2", 1)])),

        .. SameBug("#3246",
            "Writing back homograph numbers, see above, changes only dates in FLEx",
            (Echo, "Forward, FLEx files", [("46de7b5cf060", 1), ("594857a4001e", 1)])),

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
            "FLEx uses its own names for registered languages, so the second sync takes back two names. It also brings the abbreviation from above to both lists.",
            (SecondSyncNotEmpty, "Backward again, jsonPatch:WritingSystem", [("547cdc6ee4d9", 4)])),

        .. SameBug(KnownFailure.NoIssueFound,
            "FLEx added a part of speech. FwLite doesn't sync its abbreviation, and sync fills it in from the name.",
            (WrongValue, "PartOfSpeech.Abbreviation", [("2612c66affb0", 1), ("e1173e162cf7", 1)])),

        .. SameBug(KnownFailure.NoIssueFound,
            "FLEx merged an entry into another. Sync deletes the merged entry with everything in it that FwLite does not know, where FLEx moved those objects to the other entry.",
            (Damaged, "CmMedia.(deleted)", [("f84968209677", 3)]),
            (Damaged, "LexPronunciation.(deleted)", [("f84968209677", 1)]),
            (Damaged, "LexSense.MorphoSyntaxAnalysis", [("f84968209677", 2)]),
            (Damaged, "MoStemMsa.(deleted)", [("f84968209677", 2)])),

        .. SameBug(KnownFailure.NoIssueFound,
            "FLEx added a subsense, or moved a sense between being a subsense and a sense of the entry. FwLite has only one level, so the sense keeps its old owner or gets the wrong one.",
            (Damaged, "LexEntry.Senses", [("46de7b5cf060", 1), ("594857a4001e", 1)]),
            (WrongValue, "LexEntry.Senses", [("46de7b5cf060", 9), ("594857a4001e", 2)]),
            (WrongValue, "LexSense.(owner)", [("46de7b5cf060", 10), ("594857a4001e", 3)])),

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
            "A sense got a part of speech, and FLEx used its old, empty grammatical info object for a new sense. Sync puts the part of speech in that object, or deletes it if another one already has the same. The new sense gets no grammatical info. Every sense has the right part of speech.",
            (Damaged, "MoStemMsa.(deleted)", [("46de7b5cf060", 1)]),
            (Damaged, "MoStemMsa.PartOfSpeech", [("46de7b5cf060", 2), ("6ec6a25d6087", 1)])),

        .. SameBug(KnownFailure.NoIssueFound,
            "liblcm leaves out an empty list of pronunciations when it saves an entry. Nothing is lost. The wrong value is such an entry, in which FLEx added a pronunciation that FwLite doesn't support.",
            (Damaged, "LexEntry.Pronunciations (EmptyVsMissing)", [("cf1566a28cb7", 941)]),
            (WrongValue, "LexEntry.Pronunciations", [("cf1566a28cb7", 1)])),

        .. SameBug(KnownFailure.NoIssueFound,
            "Sync reads every custom field. liblcm then writes an empty element for each one that can have several languages and has no text, when it saves the entry (EmptyCustomTextTests). No text is changed or lost.",
            (Damaged, "LexEntry.(custom field) (EmptyVsMissing)", [("e1173e162cf7", 1), ("594857a4001e", 17), ("935e6a9e7834", 6), ("547cdc6ee4d9", 274), ("2612c66affb0", 415), ("9fa123437514", 6), ("4cebe65071e9", 2), ("ee20d4b44b2c", 5), ("5e66522f02bc", 9), ("d2f0459cd6ce", 8), ("a57a55e0f7d1", 2), ("fad224e434ea", 6), ("89ec3eceb976", 339), ("46de7b5cf060", 249), ("c93f67042186", 1), ("6d53fedf07fb", 1), ("cf1566a28cb7", 584), ("7d341a841af1", 34), ("b6e15dc63109", 2), ("73f56f17d9d2", 5), ("38ee99cf1304", 22), ("cdaa868cb260", 54)]),
            (WrongValue, "LexEntry.(custom field) (EmptyVsMissing)", [("e1173e162cf7", 1), ("594857a4001e", 13), ("2612c66affb0", 2), ("9fa123437514", 8), ("e3a3f92e7352", 1), ("374edfb2d120", 2), ("5e66522f02bc", 1), ("a57a55e0f7d1", 3), ("fad224e434ea", 8), ("46de7b5cf060", 316), ("c93f67042186", 7), ("6d53fedf07fb", 7), ("cf1566a28cb7", 1), ("38ee99cf1304", 4)])),

        .. SameBug(KnownFailure.NoIssueFound,
            "Sync gives an object a new modified date though nothing in it changed, after a change to other entries",
            (Damaged, "LexEntry.DateModified (nothing else changed)", [("46de7b5cf060", 1), ("594857a4001e", 1)]),
            (Damaged, "ReversalIndex.DateModified (nothing else changed)", [("b6e15dc63109", 2), ("4cebe65071e9", 2), ("6ec6a25d6087", 2)])),

        .. SameBug(KnownFailure.NoIssueFound,
            "FLEx deleted the main entry of a variant, and keeps the reference without a target. Sync deletes the reference with its last target.",
            (Damaged, "LexEntryRef(variant).(deleted)", [("2612c66affb0", 4), ("b6e15dc63109", 1), ("a57a55e0f7d1", 2), ("4cebe65071e9", 1)]),
            (Damaged, "LexEntry.EntryRefs", [("2612c66affb0", 4), ("b6e15dc63109", 1), ("a57a55e0f7d1", 2), ("4cebe65071e9", 1)])),

        .. SameBug(KnownFailure.NoIssueFound,
            "FLEx added a second reference from a variant to a main entry it already had one to. FwLite shows both as one link.",
            (NotApplied, "LexEntryRef(variant).(created)", [("fad224e434ea", 1), ("9fa123437514", 1)])),

        .. SameBug(KnownFailure.NoIssueFound,
            "FLEx added a variant reference without a main entry. FwLite doesn't show it, so sync can't create it.",
            (NotApplied, "LexEntryRef(variant).(created)", [("2612c66affb0", 1)])),

        .. SameBug(KnownFailure.NoIssueFound,
            "The first variant link that is read has no headword in the default writing system. SQLite has no type for the empty value, so linq2db logs an error at the first link that has one, and reads that query more slowly. The values are right.",
            (ErrorLogged, "LinqToDB.Data.DataConnection", [("fad224e434ea", 4), ("9fa123437514", 4), ("4cebe65071e9", 4), ("e1173e162cf7", 4), ("2612c66affb0", 4), ("b6e15dc63109", 4), ("73f56f17d9d2", 4)])),
    ];

    private static IEnumerable<KnownFailure> SameBug(string issue, string situation,
        params (FindingKind Kind, string Subject, (string Commit, int Count)[] Commits)[] findings) =>
        findings.Select(f => new KnownFailure(f.Kind, f.Subject, issue, situation)
        {
            Scenarios = f.Commits.ToDictionary(c => RevisionPair.ScenarioOf(c.Commit), c => c.Count),
        });
}
