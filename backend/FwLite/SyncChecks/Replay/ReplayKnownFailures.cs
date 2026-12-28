using SyncChecks.Checks;
using static SyncChecks.Checks.FindingKind;

namespace SyncChecks.Replay;

/// <summary>Open bugs that replay runs into. The issue numbers are those of sillsdev/languageforge-lexbox.</summary>
public static class ReplayKnownFailures
{
    public static IReadOnlyList<KnownFailure> All { get; } =
    [
        .. SameBug("#3204",
            "FLEx hid or removed writing systems. Sync adds them back to FLEx, and the next sync crashes. That ended the scenario, so the backward sync was not checked.",
            (Crash, "Forward again: ValidationException in MiniLcmValidators.ValidateAndThrow", [("cf1566a28cb7", 1)]),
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
            "FLEx changed the morph type of an existing entry",
            (NotApplied, "MoStemAllomorph.MorphType", [("cdaa868cb260", 67), ("46de7b5cf060", 122), ("6ec6a25d6087", 7), ("fc2da7ec3853", 2), ("594857a4001e", 4)])),

        .. SameBug("#3246",
            "Homograph numbers drift: FLEx numbers homographs itself, so the number FwLite syncs is overwritten or was already different",
            (Damaged, "LexEntry.HomographNumber", [("2612c66affb0", 1), ("46de7b5cf060", 1)]),
            (DiffersFromImport, "Entries.HomographNumber", [("2612c66affb0", 1), ("46de7b5cf060", 4), ("cf1566a28cb7", 1), ("594857a4001e", 2), ("73f56f17d9d2", 1)]),
            (NotApplied, "LexEntry.HomographNumber", [("2612c66affb0", 4), ("cdaa868cb260", 13), ("46de7b5cf060", 1), ("935e6a9e7834", 2), ("73f56f17d9d2", 1)]),
            (WrongValue, "LexEntry.HomographNumber", [("2612c66affb0", 12), ("46de7b5cf060", 3), ("a57a55e0f7d1", 2), ("594857a4001e", 4)])),

        .. SameBug("#3246",
            "Several senses share one grammatical info object, and FLEx changed the part of speech of one of them",
            (Damaged, "LexSense.(part of speech)", [("46de7b5cf060", 5), ("6ec6a25d6087", 1)]),
            (Damaged, "MoStemMsa.PartOfSpeech", [("46de7b5cf060", 7), ("6ec6a25d6087", 2)]),
            (SecondSyncNotEmpty, "Backward again, SetPartOfSpeechChange", [("46de7b5cf060", 6), ("6ec6a25d6087", 1)]),
            (WrongValue, "LexSense.(part of speech)", [("46de7b5cf060", 1)])),

        .. SameBug("#3246",
            "The second sync takes back what the first could not write to FLEx: homograph numbers and morph types",
            (SecondSyncNotEmpty, "Backward again, jsonPatch:Entry", [("2612c66affb0", 17), ("cdaa868cb260", 73), ("46de7b5cf060", 127), ("935e6a9e7834", 2), ("a57a55e0f7d1", 2), ("6ec6a25d6087", 7), ("fc2da7ec3853", 2), ("594857a4001e", 8), ("73f56f17d9d2", 1)]),
            (SecondSyncNotEmpty, "Forward again, jsonPatch:Entry", [("2612c66affb0", 1), ("46de7b5cf060", 4), ("594857a4001e", 2), ("73f56f17d9d2", 1)])),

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
            "FLEx allows a writing system without a language name, for example a private one, but WritingSystemValidator requires it. That ended the scenario at the import.",
            (Crash, "Import: ValidationException in MiniLcmValidators.ValidateAndThrow", [("547cdc6ee4d9", 1)])),

        .. SameBug(KnownFailure.NoIssueFound,
            "FLEx chose another default font for a writing system. Sync adds the new one to the file, but the old one is still marked as the default there. FwLite users can't choose a font yet.",
            (WrongValue, "(writing system file).special/external-resources", [("594857a4001e", 1)])),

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
            "FLEx moved a sense, and sync finds no neighbour for it in its new entry. InsertSense then calls Add, which leaves the sense's grammatical info in the old entry, where Insert would take it along. The next merge in FLEx Bridge deletes the info as unused, and the sense loses its part of speech.",
            (BrokenOwnership, "LexSense.MorphoSyntaxAnalysis (of another entry)", [("46de7b5cf060", 5), ("594857a4001e", 2), ("e3a3f92e7352", 1)])),

        .. SameBug(KnownFailure.NoIssueFound,
            "FLEx pointed a word analysis at another allomorph and deleted the old one. When sync deletes it, liblcm puts its text into the analysis instead.",
            (Damaged, "WfiMorphBundle.Form", [("46de7b5cf060", 1)])),

        .. SameBug(KnownFailure.NoIssueFound,
            "Senses got another part of speech and their old one was deleted before the next sync. Sync deletes it in FLEx first, which clears it on those senses, and then takes that for an edit in FLEx. The new part of speech is lost on both sides.",
            (CountMismatch, "FwLite (made changes, reported none)", [("67c805c09eeb", 1)]),
            (Echo, "Backward, SetPartOfSpeechChange", [("67c805c09eeb", 3)]),
            (WrongValue, "LexSense.(part of speech)", [("67c805c09eeb", 3)])),

        .. SameBug(KnownFailure.NoIssueFound,
            "Sync gives an object a new modified date though nothing in it changed, after a change to other entries",
            (Damaged, "LexEntry.DateModified (nothing else changed)", [("2612c66affb0", 4), ("b6e15dc63109", 1), ("46de7b5cf060", 1), ("a57a55e0f7d1", 2), ("4cebe65071e9", 1), ("594857a4001e", 1)]),
            (Damaged, "ReversalIndex.DateModified (nothing else changed)", [("b6e15dc63109", 2), ("4cebe65071e9", 2), ("6ec6a25d6087", 2)])),
    ];

    private static IEnumerable<KnownFailure> SameBug(string issue, string situation,
        params (FindingKind Kind, string Subject, (string Commit, int Count)[] Commits)[] findings) =>
        findings.Select(f => new KnownFailure(f.Kind, f.Subject, issue, situation)
        {
            Scenarios = f.Commits.ToDictionary(c => RevisionPair.ScenarioOf(c.Commit), c => c.Count),
        });
}
