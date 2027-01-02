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
        "LexEntry.HomographNumber",
        "LexEntry.LexemeForm",
        "LexEntry.LiteralMeaning",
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
        "LexSense.(part of speech)",
        "LexSense.Pictures",
        "LexSense.SemanticDomains",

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

        "CmTranslation.(created)",
        "CmTranslation.(deleted)",
        "CmTranslation.(owner)",
        "CmTranslation.Translation",

        "LexEntryRef.(created)",
        "LexEntryRef.(deleted)",
        "LexEntryRef.ComplexEntryTypes",
        "LexEntryRef.ComponentLexemes",

        $"{RawObject.VariantClass}.(created)",
        $"{RawObject.VariantClass}.(deleted)",
        $"{RawObject.VariantClass}.ComponentLexemes",
        $"{RawObject.VariantClass}.HideMinorEntry",
        $"{RawObject.VariantClass}.Summary",
        $"{RawObject.VariantClass}.VariantEntryTypes",

        "PartOfSpeech.(created)",
        "PartOfSpeech.(deleted)",
        "PartOfSpeech.Name",
        "MoMorphType.Abbreviation",
        "MoMorphType.Name",

        $"{RawObject.PublicationClass}.(created)",
        $"{RawObject.PublicationClass}.(deleted)",
        $"{RawObject.PublicationClass}.Name",

        "LangProject.CurAnalysisWss",
        "LangProject.CurVernWss",
        $"{RawProject.SharedSettingsClass}.Abbreviation",
    ];

    private const string GrammaticalInfo = "Grammatical info. FwLite syncs only its part of speech, compared as LexSense.(part of speech).";
    private const string ReversalIndexes = "Reversal indexes. FwLite only reads them, so nothing of it writes them.";

    private const string Grammar = "The grammar area";
    private const string PossibilityField = "A field that all list items have";

    /// <summary>Properties of classes that FwLite does sync something of, each with what it is or the issue about it.</summary>
    private static readonly Dictionary<string, string> Backlog = new()
    {
        ["LexEntry.(custom field)"] = "Custom fields",
        ["LexEntry.AlternateForms"] = "Allomorphs",
        ["LexEntry.Bibliography"] = "Entry field",
        ["LexEntry.DateCreated"] = "Entry field. A new entry gets the time of the sync.",
        ["LexEntry.DialectLabels"] = "Entry field",
        ["LexEntry.DoNotShowMainEntryIn"] = "Entry field",
        ["LexEntry.DoNotUseForParsing"] = "Entry field",
        ["LexEntry.EntryRefs"] = "The complex forms and variants in it are compared as objects. FwLite doesn't sync their order.",
        ["LexEntry.Etymology"] = "Etymologies",
        ["LexEntry.ImportResidue"] = "Left over from an import",
        ["LexEntry.LiftResidue"] = "Left over from a LIFT import",
        ["LexEntry.MainEntriesOrSenses"] = "Entry field",
        ["LexEntry.MorphoSyntaxAnalyses"] = GrammaticalInfo,
        ["LexEntry.Pronunciations"] = "Pronunciations",
        ["LexEntry.Restrictions"] = "Entry field",
        ["LexEntry.SummaryDefinition"] = "Entry field",

        ["LexSense.(custom field)"] = "Custom fields",
        ["LexSense.AnthroCodes"] = "Sense field",
        ["LexSense.AnthroNote"] = "Sense field",
        ["LexSense.Bibliography"] = "Sense field",
        ["LexSense.DialectLabels"] = "Sense field",
        ["LexSense.DiscourseNote"] = "Sense field",
        ["LexSense.DomainTypes"] = "Sense field",
        ["LexSense.DoNotPublishIn"] = "Publications of a sense",
        ["LexSense.EncyclopedicInfo"] = "Sense field",
        ["LexSense.GeneralNote"] = "Sense field",
        ["LexSense.GrammarNote"] = "Sense field",
        ["LexSense.ImportResidue"] = "Left over from an import",
        ["LexSense.LiftResidue"] = "Left over from a LIFT import",
        ["LexSense.MorphoSyntaxAnalysis"] = GrammaticalInfo,
        ["LexSense.PhonologyNote"] = "Sense field",
        ["LexSense.Restrictions"] = "Sense field",
        ["LexSense.ScientificName"] = "Sense field",
        ["LexSense.SemanticsNote"] = "Sense field",
        ["LexSense.Senses"] = "Subsenses, which FwLite shows as senses of the entry",
        ["LexSense.SenseType"] = "Sense field",
        ["LexSense.SocioLinguisticsNote"] = "Sense field",
        ["LexSense.Source"] = "Sense field",
        ["LexSense.Status"] = "Sense field",
        ["LexSense.UsageTypes"] = "Sense field",

        ["LexSense.Appendixes"] = "Sense field",
        ["LexSense.Exemplar"] = "Sense field",
        ["LexSense.ThesaurusItems"] = "Sense field",
        ["LexSense.UsageNote"] = "Sense field",
        ["CmTranslation.Status"] = "Translation field",
        ["CmTranslation.Type"] = "FwLite reads all types, but creates every translation as a free translation",
        ["LexExampleSentence.(custom field)"] = "Custom fields",
        ["LexExampleSentence.DoNotPublishIn"] = "Publications of an example sentence",
        ["LexExampleSentence.LiftResidue"] = "Left over from a LIFT import",

        ["LexSense.ExtendedNote"] = "Extended notes",
        ["LexSense.ReversalEntries"] = ReversalIndexes,

        ["LexDb.ReversalIndexes"] = ReversalIndexes,
        ["LangProject.AnalysisWss"] = "Includes hidden writing systems, which FwLite doesn't sync",
        ["LangProject.TranslatedScripture"] = "Scripture",
        ["LangProject.VernWss"] = "Includes hidden writing systems, which FwLite doesn't sync",
        ["LangProject.CurPronunWss"] = "The writing systems of pronunciations",
        ["LangProject.Styles"] = "Styles",

        ["PartOfSpeech.(owner)"] = "Sub-parts of speech, which FwLite shows in one list",
        ["PartOfSpeech.Abbreviation"] = "#3091",
        ["PartOfSpeech.BackColor"] = PossibilityField,
        ["PartOfSpeech.CatalogSourceId"] = PossibilityField,
        ["PartOfSpeech.DateCreated"] = PossibilityField,
        ["PartOfSpeech.Description"] = PossibilityField,
        ["PartOfSpeech.ForeColor"] = PossibilityField,
        ["PartOfSpeech.Hidden"] = PossibilityField,
        ["PartOfSpeech.IsProtected"] = PossibilityField,
        ["PartOfSpeech.SortSpec"] = PossibilityField,
        ["PartOfSpeech.SubPossibilities"] = "Sub-parts of speech, which FwLite shows in one list",
        ["PartOfSpeech.UnderColor"] = PossibilityField,
        ["PartOfSpeech.UnderStyle"] = PossibilityField,
        [$"{RawObject.PublicationClass}.Abbreviation"] = PossibilityField,
        [$"{RawObject.PublicationClass}.BackColor"] = PossibilityField,
        [$"{RawObject.PublicationClass}.DateCreated"] = PossibilityField,
        [$"{RawObject.PublicationClass}.Description"] = PossibilityField,
        [$"{RawObject.PublicationClass}.ForeColor"] = PossibilityField,
        [$"{RawObject.PublicationClass}.Hidden"] = PossibilityField,
        [$"{RawObject.PublicationClass}.IsProtected"] = "Marks the main publication, which FwLite reads but never changes",
        [$"{RawObject.PublicationClass}.SortSpec"] = PossibilityField,
        [$"{RawObject.PublicationClass}.SubPossibilities"] = PossibilityField,
        [$"{RawObject.PublicationClass}.UnderColor"] = PossibilityField,
        [$"{RawObject.PublicationClass}.UnderStyle"] = PossibilityField,

        ["MoStemAllomorph.IsAbstract"] = "Allomorph field",
        ["MoStemAllomorph.LiftResidue"] = "Left over from a LIFT import",
        ["MoStemAllomorph.PhoneEnv"] = "Allomorph field",
        ["MoAffixAllomorph.IsAbstract"] = "Allomorph field",
        ["MoAffixAllomorph.LiftResidue"] = "Left over from a LIFT import",
        ["MoAffixAllomorph.PhoneEnv"] = "Allomorph field",

        ["MoStemAllomorph.(custom field)"] = "Custom fields",
        ["MoStemAllomorph.StemName"] = "Allomorph field",
        ["MoAffixAllomorph.(custom field)"] = "Custom fields",
        ["MoAffixAllomorph.InflectionClasses"] = "Allomorph field",
        ["MoAffixAllomorph.MsEnvFeatures"] = "Allomorph field",
        ["MoAffixAllomorph.MsEnvPartOfSpeech"] = "Allomorph field",
        ["MoAffixAllomorph.Position"] = "Allomorph field",
        ["LexEntryRef.HideMinorEntry"] = "Complex form field",
        ["LexEntryRef.LiftResidue"] = "Left over from a LIFT import",
        ["LexEntryRef.PrimaryLexemes"] = "Complex form field",
        ["LexEntryRef.RefType"] = "Says that it is a complex form",
        ["LexEntryRef.VariantEntryTypes"] = "Variant field, which a complex form can have too",
        ["LexEntryRef.ShowComplexFormsIn"] = "Complex form field",
        ["LexEntryRef.Summary"] = "Complex form field",
    };

    private static readonly string[] PossibilityFields =
    [
        "BackColor", "Confidence", "DateCreated", "Description", "Discussion", "ForeColor", "HelpId", "Hidden", "IsProtected",
        "Researchers", "Restrictions", "SortSpec", "Status", "SubPossibilities", "UnderColor", "UnderStyle",
    ];

    /// <summary>More of such properties, for classes that have many</summary>
    private static readonly HashSet<string> MoreBacklog =
    [
        .. PossibilityFields.Select(name => $"PartOfSpeech.{name}"),
        .. PossibilityFields.Select(name => $"{RawObject.PublicationClass}.{name}"),
        .. PossibilityFields.Select(name => $"MoMorphType.{name}"),
        .. new[] { "Postfix", "Prefix", "SecondaryOrder" }.Select(name => $"MoMorphType.{name}"),
        // The grammar area
        .. new[]
        {
            "AffixSlots", "AffixTemplates", "BearableFeatures", "DefaultFeatures", "DefaultInflectionClass", "EmptyParadigmCells", "InflectableFeats",
            "InflectionClasses", "InherFeatVal", "ReferenceForms", "RulesOfReferral", "StemNames",
        }.Select(name => $"PartOfSpeech.{name}"),
        // FieldWorks shows none of these for the picture of a sense
        .. new[] { "Description", "DoNotPublishIn", "LayoutPos", "LocationMax", "LocationMin", "LocationRangeType", "ScaleFactor" }.Select(name => $"CmPicture.{name}"),
    ];

    /// <summary>Classes that FwLite syncs nothing of, or that other data uses too.</summary>
    private static readonly Dictionary<string, string> BacklogClasses = new()
    {
        [RawProject.ProjectClass] = "The version of FLEx's data model",
        [RawProject.CustomFieldClass] = "Custom fields",
        [RawProject.WritingSystemClass] = "FwLite syncs only the font of these files",
        [RawProject.SharedSettingsClass] = "Settings that all users of the FLEx project share. FwLite syncs only the abbreviations of writing systems.",
        [RawProject.OtherFileClass] = "Files that only FLEx writes",
        [RawObject.OtherAllomorphClass] = "Allomorphs",
        [RawObject.OtherTranslationClass] = "Scripture",
        [RawObject.VariantClass] = "The fields that FwLite doesn't show for a variant",
        ["MoStemMsa"] = GrammaticalInfo,
        ["MoInflAffMsa"] = GrammaticalInfo,
        ["MoDerivAffMsa"] = GrammaticalInfo,
        ["MoDerivStepMsa"] = GrammaticalInfo,
        ["MoUnclassifiedAffixMsa"] = GrammaticalInfo,
        ["CmFile"] = "Media files",
        ["CmFolder"] = "Media files",
        ["CmMedia"] = "Media files of pronunciations",
        ["LexPronunciation"] = "Pronunciations",
        ["LexEtymology"] = "Etymologies",
        ["LexExtendedNote"] = "Extended notes",
        ["LexReference"] = "Lexical relations",
        ["LexRefType"] = "Lexical relations",
        ["ReversalIndex"] = ReversalIndexes,
        ["ReversalIndexEntry"] = ReversalIndexes,
        ["CmPossibility"] = "Items of many lists. Publications have a class of their own here.",
        ["CmPossibilityList"] = "The lists themselves",
        // FwLite syncs the texts of these two. Only the comparison of both sides checks that, because no old property tells it from the rest.
        ["CmSemanticDomain"] = "Semantic domains",
        ["CmDomainQ"] = "Questions about a semantic domain",
        ["LexEntryType"] = "Types of complex forms and variants",
        ["LexEntryInflType"] = "Types of variants",
        ["CmAnthroItem"] = "The list of anthropology categories",
        ["CmPerson"] = "The list of people",
        ["PhPhonRuleFeat"] = Grammar,
        ["FsClosedValue"] = Grammar,
        ["FsComplexValue"] = Grammar,
        ["FsDisjunctiveValue"] = Grammar,
        ["FsFeatStruc"] = Grammar,
        ["FsFeatStrucDisj"] = Grammar,
        ["FsNegatedValue"] = Grammar,
        ["FsOpenValue"] = Grammar,
        ["FsSharedValue"] = Grammar,
        ["MoAffixProcess"] = Grammar,
        ["MoCopyFromInput"] = Grammar,
        ["MoInflAffixSlot"] = Grammar,
        ["MoInflAffixTemplate"] = Grammar,
        ["MoInflClass"] = Grammar,
        ["MoInsertNC"] = Grammar,
        ["MoInsertPhones"] = Grammar,
        ["MoModifyFromInput"] = Grammar,
        ["MoReferralRule"] = Grammar,
        ["MoStemName"] = Grammar,
        ["PhIterationContext"] = Grammar,
        ["PhSequenceContext"] = Grammar,
        ["PhSimpleContextBdry"] = Grammar,
        ["PhSimpleContextNC"] = Grammar,
        ["PhSimpleContextSeg"] = Grammar,
        ["CmCustomItem"] = "Items of custom lists",
        ["CmLocation"] = "The list of locations",
        ["CmResource"] = "Settings",
        ["StStyle"] = "Styles",

        ["DsConstChart"] = "Texts",
        ["DsDiscourseData"] = "Texts",
        ["PunctuationForm"] = "Texts",
        ["Segment"] = "Texts",
        ["StText"] = "Texts",
        ["StTxtPara"] = "Texts",
        ["Text"] = "Texts",
        ["WfiAnalysis"] = "Word analyses",
        ["WfiGloss"] = "Word analyses",
        ["WfiMorphBundle"] = "Word analyses",
        ["WfiWordform"] = "Word analyses",
        ["Scripture"] = "Scripture",
        ["ScrBookAnnotations"] = "Scripture",
        ["ScrBookRef"] = "Scripture",
        ["ScrRefSystem"] = "Scripture",
        ["ScrBook"] = "Scripture",
        ["ScrFootnote"] = "Scripture",
        ["ScrImportP6Project"] = "Scripture",
        ["ScrImportSet"] = "Scripture",
        ["ScrMarkerMapping"] = "Scripture",
        ["ScrSection"] = "Scripture",
        ["ScrTxtPara"] = "Scripture",
    };

    public static IReadOnlyCollection<string> SupportedSubjects => Supported;

    /// <summary>Backlog properties in which an object that sync creates may differ from the one FLEx created, each with the reason.</summary>
    private static readonly Dictionary<string, string> MayDifferInNewObjects = new()
    {
        ["LexEntry.DateCreated"] = "The time of the sync",
        ["PartOfSpeech.DateCreated"] = "The time of the sync",
        [$"{RawObject.PublicationClass}.DateCreated"] = "The time of the sync",
        ["LexSense.MorphoSyntaxAnalysis"] = GrammaticalInfo,
    };

    public static bool MayDifferInNewObject(string subject) => MayDifferInNewObjects.ContainsKey(subject);

    /// <param name="subject"><c>Class.Property</c></param>
    public static Support Of(string subject)
    {
        // Something that sync did, not a kind of edit, so it isn't in the list
        if (subject == $"LexEntryRef.{RawComparison.Emptied}") subject = $"LexEntryRef.{RawComparison.Deleted}";
        if (Supported.Contains(subject)) return Support.Supported;
        if (Backlog.ContainsKey(subject) || MoreBacklog.Contains(subject) || BacklogClasses.ContainsKey(ClassOf(subject))) return Support.Backlog;
        return Support.Unlisted;
    }

    private static string ClassOf(string subject) => subject[..subject.LastIndexOf('.')];
}
