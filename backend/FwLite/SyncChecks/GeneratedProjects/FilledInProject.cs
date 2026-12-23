using SIL.LCModel;
using SIL.LCModel.Core.Cellar;
using SIL.LCModel.DomainServices;
using SIL.LCModel.Infrastructure;
using SIL.WritingSystems;

namespace SyncChecks.GeneratedProjects;

/// <summary>
/// A FLEx project in which every lexicon property that FLEx has is used. The objects whose combination matters are made here;
/// <see cref="PropertyFiller"/> gives the rest a value.
/// </summary>
public class FilledInProject
{
    public const string PicturePath = "Pictures/filled-in.png";
    public static readonly string[] AnalysisWritingSystems = ["en", "fr"];
    public static readonly string[] VernacularWritingSystems = ["qaa-x-alpha", "qaa-x-beta"];

    /// <summary>Properties that no object in the project has a value for, with the reason.</summary>
    public static readonly IReadOnlyDictionary<string, string> CannotBeFilled = new Dictionary<string, string>
    {
        ["StTxtPara.TextObjects"] = "liblcm never sets it, and the model does not say what it should hold",
        ["StTxtPara.AnalyzedTextObjects"] = "liblcm never sets it, and the model does not say what it should hold",
        ["MoMorphType.SubPossibilities"] = "FLEx doesn't let users add to the list of morph types (it is marked as closed)",
        ["MoBinaryCompoundRule.Linker"] = LinkerReason,
        ["MoCoordinateCompound.Linker"] = LinkerReason,
        ["MoEndoCompound.Linker"] = LinkerReason,
        ["MoExoCompound.Linker"] = LinkerReason,
    };

    private const string LinkerReason = "liblcm throws when an allomorph is created anywhere but in an entry";

    private readonly ProjectEditor _editor;
    private readonly List<ICmObject> _roots = [];

    private FilledInProject(LcmCache cache) => _editor = new ProjectEditor(cache, "filled-in");

    private LcmCache Cache => _editor.Cache;
    private ILexDb LexDb => Cache.LangProject.LexDbOA;

    /// <param name="cache">A new project with the writing systems above</param>
    /// <returns>What kept a property from being filled, by property name</returns>
    public static IReadOnlyDictionary<string, string> Fill(LcmCache cache)
    {
        IReadOnlyDictionary<string, string> problems = new Dictionary<string, string>();
        NonUndoableUnitOfWorkHelper.Do(cache.ActionHandlerAccessor, () => problems = AddTo(cache));
        cache.ActionHandlerAccessor.Commit();
        return problems;
    }

    /// <summary>Fills a project that is being edited.</summary>
    public static IReadOnlyDictionary<string, string> AddTo(LcmCache cache) => new FilledInProject(cache).Fill();

    private SortedDictionary<string, string> Fill()
    {
        NameWritingSystems();
        WritePicture();
        AddCustomFields(_editor.CreateCustomList("Filled-in list"));
        AddLists();
        AddPhonologicalRuleFeatures();
        AddEntries();
        _roots.Add(Cache.LangProject);
        var filler = new PropertyFiller(_editor);
        filler.Fill(_roots);
        return filler.Problems;
    }

    private void NameWritingSystems()
    {
        // liblcm knows the names of real languages only
        foreach (var tag in VernacularWritingSystems)
        {
            var ws = Cache.ServiceLocator.WritingSystemManager.Get(tag);
            ws.Language = new LanguageSubtag(ws.Language, $"Filled-in {tag}");
            ws.Abbreviation = tag[^4..];
        }
    }

    private void WritePicture()
    {
        // The smallest valid PNG: one transparent pixel
        const string png = "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNkYPhfDwAChwGA60e6kgAAAABJRU5ErkJggg==";
        var path = Path.Combine(Cache.LangProject.LinkedFilesRootDir, PicturePath);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, Convert.FromBase64String(png));
    }

    private void AddCustomFields(ICmPossibilityList list)
    {
        _roots.Add(list);
        _editor.Create<ICmCustomItem>(list, "Possibilities");
        foreach (var className in new[] { "LexEntry", "LexSense", "LexExampleSentence", "MoForm" })
        {
            AddCustomField("text", CellarPropertyType.String, 0, WritingSystemServices.kwsAnal);
            AddCustomField("text in several languages", CellarPropertyType.MultiUnicode, 0, WritingSystemServices.kwsAnals);
            AddCustomField("styled text in several languages", CellarPropertyType.MultiString, 0, WritingSystemServices.kwsAnals);
            AddCustomField("paragraphs", CellarPropertyType.OwningAtomic, StTextTags.kClassId);
            AddCustomField("list item", CellarPropertyType.ReferenceAtomic, CmPossibilityTags.kClassId, listId: list.Guid);
            AddCustomField("list items", CellarPropertyType.ReferenceCollection, CmPossibilityTags.kClassId, listId: list.Guid);
            AddCustomField("date", CellarPropertyType.GenDate);
            AddCustomField("number", CellarPropertyType.Integer);

            void AddCustomField(string kind, CellarPropertyType type, int targetClass = 0, int ws = 0, Guid listId = default) =>
                _editor.Model.AddCustomField(className, $"Custom {kind}", type, targetClass, $"A custom field with {kind}", ws, listId);
        }
    }

    private void AddLists()
    {
        foreach (var list in new[]
                 {
                     LexDb.PublicationTypesOA, Cache.LangProject.SemanticDomainListOA, Cache.LangProject.PartsOfSpeechOA,
                     LexDb.ComplexEntryTypesOA, LexDb.LanguagesOA, LexDb.DialectLabelsOA, Cache.LangProject.LocationsOA,
                     Cache.LangProject.AnthroListOA, LexDb.UsageTypesOA, LexDb.DomainTypesOA, LexDb.SenseTypesOA, Cache.LangProject.PeopleOA,
                 })
        {
            var item = _editor.Create(list, CmPossibilityListTags.kflidPossibilities, list.ItemClsid);
            _editor.Set(item, "Name", ("en", $"filled-in {item.ClassName}"));
            _editor.Set(item, "Abbreviation", ("en", "filled"));
            var subItem = _editor.Create(item, CmPossibilityTags.kflidSubPossibilities, list.ItemClsid);
            _editor.Set(subItem, "Name", ("en", $"filled-in nested {item.ClassName}"));
            _editor.Set(subItem, "Abbreviation", ("en", "nested"));
        }
        foreach (var mappingType in Enum.GetValues<LexRefTypeTags.MappingTypes>())
        {
            var relation = _editor.Create<ILexRefType>(LexDb.ReferencesOA, "Possibilities");
            relation.MappingType = (int)mappingType;
            _editor.Set(relation, "Name", ("en", $"filled-in {mappingType}"));
        }
    }

    private void AddPhonologicalRuleFeatures()
    {
        // FLEx makes this list when the user adds the first inflection class or exception feature to a rule
        var phonology = Cache.LangProject.PhonologicalDataOA;
        var list = phonology.PhonRuleFeatsOA ?? _editor.Create<ICmPossibilityList>(phonology, "PhonRuleFeats");
        list.ItemClsid = PhPhonRuleFeatTags.kClassId;
        _editor.Create<IPhPhonRuleFeat>(list, "Possibilities").ItemRA = Cache.LangProject.PartsOfSpeechOA.PossibilitiesOS[0];
    }

    private void AddEntries()
    {
        var stem = AddEntry<IMoStemAllomorph>("stem", MoMorphTypeTags.kguidMorphStem);
        var otherStem = AddEntry<IMoStemAllomorph>("other stem", MoMorphTypeTags.kguidMorphStem);
        AddEntry<IMoStemAllomorph>("other stem", MoMorphTypeTags.kguidMorphStem); // a homograph
        AddAllomorph<IMoStemAllomorph>(stem, "AlternateForms", "stem allomorph", MoMorphTypeTags.kguidMorphBoundStem);
        var subsense = _editor.Create<ILexSense>(stem.SensesOS[0], "Senses");
        _editor.Set(subsense, "Gloss", ("en", "subsense"));

        AddGrammaticalInfo<IMoStemMsa>(stem.SensesOS[0]);
        AddGrammaticalInfo<IMoDerivStepMsa>(otherStem.SensesOS[0]);

        AddGrammaticalInfo<IMoDerivAffMsa>(AddEntry<IMoAffixAllomorph>("prefix", MoMorphTypeTags.kguidMorphPrefix).SensesOS[0]);
        var suffix = AddEntry<IMoAffixAllomorph>("suffix", MoMorphTypeTags.kguidMorphSuffix);
        AddAllomorph<IMoAffixProcess>(suffix, "AlternateForms", "suffix process", MoMorphTypeTags.kguidMorphSuffix);
        AddGrammaticalInfo<IMoInflAffMsa>(suffix.SensesOS[0]);
        AddGrammaticalInfo<IMoUnclassifiedAffixMsa>(AddEntry<IMoAffixAllomorph>("infix", MoMorphTypeTags.kguidMorphInfix).SensesOS[0]);
        var circumfix = AddEntry<IMoAffixAllomorph>("circumfix", MoMorphTypeTags.kguidMorphCircumfix);
        AddAllomorph<IMoAffixAllomorph>(circumfix, "AlternateForms", "left part", MoMorphTypeTags.kguidMorphPrefix);
        AddAllomorph<IMoAffixAllomorph>(circumfix, "AlternateForms", "right part", MoMorphTypeTags.kguidMorphSuffix);

        var complexFormTypes = LexDb.ComplexEntryTypesOA.PossibilitiesOS.Cast<ILexEntryType>().ToArray();
        // Every combination of a known and an unknown type with a component that is an entry or a sense
        AddComplexForm("complex form with a type", [complexFormTypes[0]], stem, otherStem);
        AddComplexForm("complex form with several types", complexFormTypes[..2], stem.SensesOS[0], subsense);
        AddComplexForm("complex form without a type", [], stem, otherStem.SensesOS[0]);
        var twice = AddComplexForm("complex form with two references", [complexFormTypes[0]], stem, otherStem);
        AddReference(twice, LexEntryRefTags.krtComplexForm, suffix, stem).ComplexEntryTypesRS.Add(complexFormTypes[1]);

        var variantTypes = LexDb.VariantEntryTypesOA.ReallyReallyAllPossibilities.Cast<ILexEntryType>().ToArray();
        var variant = AddEntry<IMoStemAllomorph>("variant", MoMorphTypeTags.kguidMorphStem);
        var variantReference = AddReference(variant, LexEntryRefTags.krtVariant, stem);
        variantReference.VariantEntryTypesRS.Add(variantTypes.First(type => type is not ILexEntryInflType));
        variantReference.VariantEntryTypesRS.Add(variantTypes.OfType<ILexEntryInflType>().First());
        AddReference(variant, LexEntryRefTags.krtVariant, otherStem.SensesOS[0]);
        AddReference(AddEntry<IMoStemAllomorph>("variant and complex form", MoMorphTypeTags.kguidMorphStem), LexEntryRefTags.krtVariant, stem);
        AddReference((ILexEntry)_roots[^1], LexEntryRefTags.krtComplexForm, stem, otherStem).ComplexEntryTypesRS.Add(complexFormTypes[0]);

        AddRelations(stem, otherStem);
        AddReversalEntries(stem.SensesOS[0], subsense);

        // Properties that can refer to any class
        _editor.SetReferences(stem, _editor.Property(stem, "MainEntriesOrSenses"), otherStem);
    }

    private ILexEntry AddEntry<TForm>(string text, Guid morphType) where TForm : IMoForm
    {
        var entry = _editor.CreateEntry();
        AddAllomorph<TForm>(entry, "LexemeForm", text, morphType);
        _editor.Set(_editor.Create<ILexSense>(entry, "Senses"), "Gloss", [.. AnalysisWritingSystems.Select(ws => (ws, $"{text} gloss ({ws})"))]);
        _roots.Add(entry);
        return entry;
    }

    private void AddAllomorph<TForm>(ILexEntry entry, string property, string text, Guid morphType) where TForm : IMoForm
    {
        var form = _editor.Create<TForm>(entry, property);
        form.MorphTypeRA = Cache.ServiceLocator.GetInstance<IMoMorphTypeRepository>().GetObject(morphType);
        _editor.Set(form, "Form", [.. VernacularWritingSystems.Select(ws => (ws, $"{text} ({ws})"))]);
    }

    private void AddGrammaticalInfo<T>(ILexSense sense) where T : IMoMorphSynAnalysis =>
        sense.MorphoSyntaxAnalysisRA = _editor.Create<T>(sense.Entry, "MorphoSyntaxAnalyses");

    private ILexEntry AddComplexForm(string text, ILexEntryType[] types, params ICmObject[] components)
    {
        var entry = AddEntry<IMoStemAllomorph>(text, MoMorphTypeTags.kguidMorphStem);
        var reference = AddReference(entry, LexEntryRefTags.krtComplexForm, components);
        foreach (var type in types) reference.ComplexEntryTypesRS.Add(type);
        return entry;
    }

    private ILexEntryRef AddReference(ILexEntry entry, int refType, params ICmObject[] components)
    {
        var reference = _editor.Create<ILexEntryRef>(entry, "EntryRefs");
        reference.RefType = refType;
        foreach (var component in components) reference.ComponentLexemesRS.Add(component);
        if (refType != LexEntryRefTags.krtComplexForm) return reference;
        reference.PrimaryLexemesRS.Add(components[0]);
        reference.ShowComplexFormsInRS.Add(components[^1]);
        return reference;
    }

    private void AddRelations(ILexEntry first, ILexEntry second)
    {
        foreach (var type in LexDb.ReferencesOA.PossibilitiesOS.Cast<ILexRefType>())
        {
            var betweenSenses = ((LexRefTypeTags.MappingTypes)type.MappingType).ToString().StartsWith("kmtSense");
            var relation = _editor.Create<ILexReference>(type, "Members");
            relation.TargetsRS.Add(betweenSenses ? first.SensesOS[0] : first);
            relation.TargetsRS.Add(betweenSenses ? second.SensesOS[0] : second);
        }
    }

    private void AddReversalEntries(ILexSense sense, ILexSense subsense)
    {
        var index = LexDb.ReversalIndexesOC.Single();
        var entry = _editor.Create<IReversalIndexEntry>(index, "Entries");
        _editor.Set(entry, "ReversalForm", ("en", "reversal"));
        entry.SensesRS.Add(sense);
        var subentry = _editor.Create<IReversalIndexEntry>(entry, "Subentries");
        _editor.Set(subentry, "ReversalForm", ("en", "nested reversal"));
        subentry.SensesRS.Add(sense);
        subentry.SensesRS.Add(subsense);
    }
}
