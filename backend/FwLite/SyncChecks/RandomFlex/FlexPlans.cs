namespace SyncChecks.RandomFlex;

/// <summary>Short plans for what went wrong once, or still does. The first line says in which project.</summary>
public static class FlexPlans
{
    public static IReadOnlyDictionary<string, string[]> All { get; } = new Dictionary<string, string[]>
    {
        ["Every kind of edit of a word"] =
        [
            "in full", "word e1 MoMorphType1 qaa-x-alpha a b", "text e1.CitationForm qaa-x-alpha ab", "pos e1s PartOfSpeech1", "add LexExampleSentence x1 to e1s.Examples",
            "text x1.Example qaa-x-alpha bold", "picture i1 to e1s picture1", "sync", "add LexSense s1 to e1.Senses before e1s", "text s1.Gloss en z", "text s1.DiscourseNote en b",
            "complex e1 of LexEntry1", "undo", "variant e1 of LexEntry2 none", "sync",
        ],
        ["Complex form type put first"] =
        [
            "in full", "put LexEntryType5 in LexEntryRef5.ComplexEntryTypes", "sync", "put LexEntryType3 in LexEntryRef5.ComplexEntryTypes before LexEntryType5", "sync",
        ],
        ["FwLite edits the same words"] =
        [
            "in full", "text LexSense1.Gloss en z", "lite text LexSense1.Gloss fr b", "lite text LexSense1.Definition en ab", "lite sense m1 to LexEntry1 a", "lite pos LexSense2 none",
            "lite word w1 abc", "sync", "text w1.Comment en b", "text m1.SemanticsNote en a", "lite move m1 to w1", "sync",
        ],
        ["Writing systems hidden"] = ["in full", "ws hide qaa-x-beta vernacular ab", "ws hide fr analysis ab", "sync"],
        ["Merge that makes two words components of each other"] =
        [
            "in full", "word e1 MoMorphType1 qaa-x-alpha a a", "word e2 MoMorphType1 qaa-x-alpha b b", "word e3 MoMorphType1 qaa-x-alpha ab ab",
            "complex e1 of e2", "complex e3 of e1", "merge e3 into e2", "sync",
        ],
        ["Only the writing system of a text changed"] = ["in untidy", "text LexExampleSentence12.Reference es-419 ab", "sync", "text LexExampleSentence12.Reference en mixed", "sync"],
        ["Part of speech of a derivational affix changed"] = ["in full", "pos LexSense12 PartOfSpeech2", "sync"],
        ["Gloss of one space in FwLite"] = ["in full", "lite text LexSense1.Gloss en space", "sync"],
        ["Meaning moved into another word and deleted there with its parent"] = ["in full", "move LexSense2 to LexSense9.Senses", "delete LexSense9", "sync"],
        ["First text of a word that FieldWorks merges one with a text into"] =
        [
            "in full", "lite text LexEntry2.CitationForm qaa-x-alpha none", "text LexEntry3.CitationForm qaa-x-alpha z", "sync",
            "lite text LexEntry2.CitationForm qaa-x-alpha ab", "merge LexEntry3 into LexEntry2", "sync",
        ],
        ["Text of a meaning that FieldWorks moves to another word meanwhile"] = ["in untidy", "move LexSense6 to LexSense46.Senses", "lite text LexSense6.Gloss fr ab", "sync"],
        ["Words merged in FieldWorks into one that FwLite deletes"] =
        [
            "in full", "merge LexEntry4 into LexEntry13", "merge LexEntry13 into LexEntry5", "lite delete LexEntry5", "sync",
        ],
        ["Meaning moved away in FwLite, whose grammatical info is in a third word and in a stem name"] = ["in full", "move LexSense2 to LexSense1.Senses", "sync", "lite move LexSense2 to LexEntry6", "sync"],
        ["Meaning moved away in FwLite, whose grammatical info is in a stem name"] = ["in full", "lite move LexSense2 to LexEntry6", "sync"],
        ["Meaning moved away in FieldWorks, whose grammatical info is in a stem name"] = ["in full", "move LexSense2 to LexEntry6.Senses", "sync"],
        ["Links to two words, one without a text"] = ["in untidy", "variant LexEntry25 of LexEntry43 LexEntryType11", "variant LexEntry30 of LexEntry5 LexEntryType11", "sync"],
        ["Part of speech in FwLite of a meaning that FieldWorks moves to another word meanwhile"] =
        [
            "in untidy", "pos LexSense45 none", "lite pos LexSense45 PartOfSpeech3", "move LexSense45 to LexEntry15.Senses", "sync",
        ],
        ["Word deleted in FwLite while a meaning of it gets a subsense in FieldWorks"] =
        [
            "in untidy", "add LexSense o1 to LexEntry21.Senses", "sync", "add LexSense o2 to o1.Senses", "lite delete LexEntry21", "sync",
        ],
        ["Meaning of another word combined in FieldWorks with one that gets a text in FwLite"] =
        [
            "in full", "move LexSense12 to LexEntry5.Senses", "merge LexSense12 into LexSense5", "lite text LexSense5.Gloss fr ba", "sync",
        ],
        ["Meaning moved away in FwLite while it gets a subsense in FieldWorks"] = ["in full", "move LexSense11 to LexSense4.Senses", "lite move LexSense4 to LexEntry12", "sync"],
    };
}
