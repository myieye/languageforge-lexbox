namespace SyncChecks.RawFwData;

public enum Support
{
    /// <summary>Not in the list. The list has to say what is expected, so a change to it fails the run.</summary>
    Unlisted,
    /// <summary>A change has to reach the other side.</summary>
    Supported,
    /// <summary>FwLite doesn't sync it yet. A change may stay behind, as long as the old value survives.</summary>
    Backlog,
}

/// <summary>
/// What FwLite syncs, by class and property of the .fwdata file. Move an entry up to <see cref="Supported"/> when FwLite starts to sync it.
/// </summary>
public static class FwLiteSupport
{
    private static readonly HashSet<string> Supported =
    [
        "LexEntry.(created)",
        "LexEntry.(deleted)",
        "LexEntry.CitationForm",
        "LexEntry.Comment",
        "LexEntry.DoNotPublishIn",
        "LexEntry.EntryRefs",
        "LexEntry.HomographNumber",
        "LexEntry.LexemeForm",
        "LexEntry.LiteralMeaning",
        "LexEntry.MorphoSyntaxAnalyses",
        "LexEntry.Senses",

        "MoStemAllomorph.(created)",
        "MoStemAllomorph.(deleted)",
        "MoStemAllomorph.(owner)",
        "MoStemAllomorph.Form",
        "MoStemAllomorph.MorphType",
        "MoAffixAllomorph.(created)",
        "MoAffixAllomorph.(deleted)",
        "MoAffixAllomorph.(owner)",
        "MoAffixAllomorph.Form",
        "MoAffixAllomorph.MorphType",

        "LexSense.(created)",
        "LexSense.(deleted)",
        "LexSense.(owner)",
        "LexSense.Definition",
        "LexSense.Examples",
        "LexSense.Gloss",
        "LexSense.MorphoSyntaxAnalysis",
        "LexSense.Pictures",
        "LexSense.SemanticDomains",

        "MoStemMsa.(created)",
        "MoStemMsa.(deleted)",
        "MoStemMsa.(owner)",
        "MoStemMsa.PartOfSpeech",
        "MoUnclassifiedAffixMsa.(created)",
        "MoUnclassifiedAffixMsa.(deleted)",
        "MoUnclassifiedAffixMsa.(owner)",
        "MoUnclassifiedAffixMsa.PartOfSpeech",
        "MoInflAffMsa.PartOfSpeech",
        "MoDerivStepMsa.PartOfSpeech",
        "MoDerivAffMsa.FromPartOfSpeech",

        "LexExampleSentence.(created)",
        "LexExampleSentence.(deleted)",
        "LexExampleSentence.(owner)",
        "LexExampleSentence.Example",
        "LexExampleSentence.Reference",
        "LexExampleSentence.Translations",

        "CmPicture.(created)",
        "CmPicture.(deleted)",
        "CmPicture.(owner)",
        "CmPicture.Caption",
        "CmPicture.PictureFile",

        "LexEntryRef.ComplexEntryTypes",
        "LexEntryRef.ComponentLexemes",

        "PartOfSpeech.(created)",
        "PartOfSpeech.(deleted)",
        "PartOfSpeech.Name",
        "MoMorphType.Abbreviation",
        "MoMorphType.Name",

        "LangProject.CurAnalysisWss",
        "LangProject.CurVernWss",
    ];

    /// <summary>Properties of classes that FwLite does sync something of, each with what it is or the issue about it.</summary>
    private static readonly Dictionary<string, string> Backlog = new()
    {
        ["LexEntry.Bibliography"] = "Entry field",
    };

    /// <summary>Classes that FwLite syncs nothing of, or that other data uses too.</summary>
    private static readonly Dictionary<string, string> BacklogClasses = new()
    {
        [RawProject.OtherFileClass] = "Files that only FLEx writes",
    };

    /// <param name="subject"><c>Class.Property</c></param>
    public static Support Of(string subject)
    {
        if (Supported.Contains(subject)) return Support.Supported;
        if (Backlog.ContainsKey(subject) || BacklogClasses.ContainsKey(ClassOf(subject))) return Support.Backlog;
        return Support.Unlisted;
    }

    private static string ClassOf(string subject) => subject[..subject.LastIndexOf('.')];
}
