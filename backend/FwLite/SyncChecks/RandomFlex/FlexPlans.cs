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
        ["Second translation"] = ["in untidy", "add CmTranslation o2 to LexExampleSentence18.Translations", "sync"],
    };
}
