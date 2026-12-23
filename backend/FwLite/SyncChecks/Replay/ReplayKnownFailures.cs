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
            (NotApplied, "MoStemAllomorph.MorphType", [("cdaa868cb260", 67), ("46de7b5cf060", 122), ("6ec6a25d6087", 7), ("fc2da7ec3853", 2)])),

        .. SameBug("#3246",
            "Homograph numbers drift: FLEx numbers homographs itself, so the number FwLite syncs is overwritten or was already different",
            (Damaged, "LexEntry.HomographNumber", [("2612c66affb0", 1), ("46de7b5cf060", 1)]),
            (DiffersFromImport, "Entries.HomographNumber", [("2612c66affb0", 1), ("46de7b5cf060", 4), ("cf1566a28cb7", 1)]),
            (NotApplied, "LexEntry.HomographNumber", [("2612c66affb0", 4), ("cdaa868cb260", 13), ("46de7b5cf060", 1), ("935e6a9e7834", 2)]),
            (WrongValue, "LexEntry.HomographNumber", [("2612c66affb0", 12), ("46de7b5cf060", 3), ("a57a55e0f7d1", 2)])),

        .. SameBug("#3246",
            "The second sync takes back what the first could not write to FLEx: homograph numbers and morph types",
            (SecondSyncNotEmpty, "Backward again, jsonPatch:Entry", [("2612c66affb0", 17), ("cdaa868cb260", 73), ("46de7b5cf060", 127), ("935e6a9e7834", 2), ("a57a55e0f7d1", 2), ("6ec6a25d6087", 7), ("fc2da7ec3853", 2)]),
            (SecondSyncNotEmpty, "Forward again, jsonPatch:Entry", [("2612c66affb0", 1), ("46de7b5cf060", 4)])),

        .. SameBug("#3246",
            "Writing back homograph numbers, see above, changes only dates in FLEx",
            (Echo, "Forward, FLEx files", [("46de7b5cf060", 1)])),

        .. SameBug(KnownFailure.NoIssueFound,
            "FLEx added a part of speech. Sync creates it too, but at another place in the list.",
            (WrongValue, "CmPossibilityList.Possibilities", [("6ec6a25d6087", 1)])),

        .. SameBug(KnownFailure.NoIssueFound,
            "FLEx added a translation that isn't a free translation. Sync creates it as a free translation.",
            (WrongValue, "CmTranslation.Type", [("fac44ee798af", 1), ("a2c7779e90db", 1)])),

        .. SameBug(KnownFailure.NoIssueFound,
            "FLEx deleted a publication. Sync then stores a change for each entry that was in it, though deleting the publication already did that.",
            (Echo, "Backward, RemovePublicationChange", [("46de7b5cf060", 2364)])),

        .. SameBug(KnownFailure.NoIssueFound,
            "FLEx deleted the complex form reference of an entry. Sync empties the reference but leaves it there.",
            (NotApplied, "LexEntryRef.(deleted)", [("5f0db1e9c379", 2), ("cdaa868cb260", 2)])),

        .. SameBug(KnownFailure.NoIssueFound,
            "FLEx merged an entry into another. Sync deletes the merged entry with everything in it that FwLite does not know, where FLEx moved those objects to the other entry.",
            (Damaged, "CmMedia.(deleted)", [("f84968209677", 3)]),
            (Damaged, "LexPronunciation.(deleted)", [("f84968209677", 1)]),
            (Damaged, "LexSense.MorphoSyntaxAnalysis", [("f84968209677", 2)]),
            (Damaged, "MoStemMsa.(deleted)", [("f84968209677", 2)])),

        .. SameBug(KnownFailure.NoIssueFound,
            "FLEx moved a sense between being a subsense and a sense of the entry. FwLite has only one level, so the sense keeps its old owner or gets the wrong one.",
            (Damaged, "LexEntry.Senses", [("46de7b5cf060", 1)]),
            (WrongValue, "LexEntry.Senses", [("46de7b5cf060", 9)]),
            (WrongValue, "LexSense.(owner)", [("46de7b5cf060", 10)])),

        .. SameBug(KnownFailure.NoIssueFound,
            "FLEx moved senses that are used in texts to another entry. When sync moves such a sense, liblcm points the word analysis at an allomorph of the new entry and copies its text. If none has the same forms and recordings, it adds an allomorph with those of the old entry, which FLEx's own result doesn't have.",
            (Damaged, "MoForm(not the lexeme form).(created)", [("46de7b5cf060", 3)]),
            (Damaged, "WfiMorphBundle.Form", [("46de7b5cf060", 4)]),
            (WrongValue, "LexEntry.AlternateForms", [("46de7b5cf060", 3)]),
            (WrongValue, "WfiMorphBundle.Morph", [("46de7b5cf060", 3)])),

        .. SameBug(KnownFailure.NoIssueFound,
            "A sense got a part of speech, and FLEx used its old, empty grammatical info object for a new sense. Sync deletes that object as unused and leaves the new sense without one. Neither has a part of speech.",
            (Damaged, "MoStemMsa.(deleted)", [("46de7b5cf060", 3), ("6ec6a25d6087", 1)])),

        .. SameBug(KnownFailure.NoIssueFound,
            "Senses got another part of speech and their old one was deleted before the next sync. Sync deletes it in FLEx first, which clears it on those senses, and then takes that for an edit in FLEx. The new part of speech is lost on both sides.",
            (Echo, "Backward, SetPartOfSpeechChange", [("67c805c09eeb", 3)]),
            (WrongValue, "LexSense.(part of speech)", [("67c805c09eeb", 3)])),

        .. SameBug(KnownFailure.NoIssueFound,
            "Sync gives an object a new modified date though nothing in it changed, after a change to other entries",
            (Damaged, "LangProject.DateModified (nothing else changed)", [("46de7b5cf060", 1)]),
            (Damaged, "LexEntry.DateModified (nothing else changed)", [("2612c66affb0", 4), ("b6e15dc63109", 1), ("46de7b5cf060", 1), ("a57a55e0f7d1", 2), ("4cebe65071e9", 1)]),
            (Damaged, "ReversalIndex.DateModified (nothing else changed)", [("b6e15dc63109", 2), ("4cebe65071e9", 2), ("6ec6a25d6087", 2)])),
    ];

    private static IEnumerable<KnownFailure> SameBug(string issue, string situation,
        params (FindingKind Kind, string Subject, (string Commit, int Count)[] Commits)[] findings) =>
        findings.Select(f => new KnownFailure(f.Kind, f.Subject, issue, situation)
        {
            Scenarios = f.Commits.ToDictionary(c => RevisionPair.ScenarioOf(c.Commit), c => c.Count),
        });
}
