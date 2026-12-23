using SIL.LCModel;
using SIL.LCModel.Core.KernelInterfaces;
using SIL.LCModel.Core.Text;
using SIL.LCModel.Core.WritingSystems;
using SIL.LCModel.Infrastructure;
using SIL.WritingSystems;

namespace SyncChecks.GeneratedProjects;

/// <summary>
/// A FLEx project with the gaps, leftovers and strange text that projects collect over the years.
/// Each oddity uses objects of its own, so that a check can leave one out to see what the others do.
/// </summary>
public class UntidyProject
{
    public const string RightToLeft = "ar";
    public const string EndsInDigit = "es-419";
    public const string InBothLists = "fr";
    public const string Hidden = "de";
    public const string NotInAnyList = "pt";
    public const string WithoutName = "qaa-x-noname";
    /// <summary>
    /// liblcm keeps the id of an embedded object as 8 characters. D812 is half of a surrogate pair, so this one isn't valid Unicode.
    /// About one in five random ids is like that.
    /// </summary>
    private static readonly Guid IdWithHalfSurrogatePair = new("1a7a6385-d812-4938-b077-a461980d751a");

    private const string Vernacular = "qaa-x-alpha";

    public static readonly string[] AnalysisWritingSystems = ["en", EndsInDigit, InBothLists];
    public static readonly string[] VernacularWritingSystems = [Vernacular, RightToLeft, "qaa-x-beta"];

    public static readonly IReadOnlyDictionary<string, Action<UntidyProject>> Oddities = new Dictionary<string, Action<UntidyProject>>
    {
        ["writing system without a name"] = project => project.AddWritingSystemWithoutName(),
        ["writing system in both lists"] = project => project.AddWritingSystemInBothLists(),
        ["text in a hidden writing system"] = project => project.AddTextInHiddenWritingSystem(),
        ["text in a writing system that is in no list"] = project => project.AddTextInUnlistedWritingSystem(),
        ["text in a writing system whose code ends in a digit"] = project => project.AddTextInWritingSystemWithDigit(),
        ["right-to-left text"] = project => project.AddRightToLeftText(),
        ["part of speech without a name"] = project => project.AddPartOfSpeechWithoutName(),
        ["part of speech without an abbreviation"] = project => project.AddPartOfSpeechWithoutAbbreviation(),
        ["parts of speech with the same name"] = project => project.AddPartsOfSpeechWithSameName(),
        ["semantic domain without a name"] = project => project.AddSemanticDomainWithoutName(),
        ["semantic domain without an abbreviation"] = project => project.AddSemanticDomainWithoutAbbreviation(),
        ["publication without a name"] = project => project.AddPublicationWithoutName(),
        ["publications with the same name"] = project => project.AddPublicationsWithSameName(),
        ["complex form type without a name"] = project => project.AddComplexFormTypeWithoutName(),
        ["composed and decomposed text"] = project => project.AddComposedAndDecomposedText(),
        ["stray whitespace"] = project => project.AddStrayWhitespace(),
        ["special characters"] = project => project.AddSpecialCharacters(),
        ["styled text"] = project => project.AddStyledText(),
        ["text in several writing systems"] = project => project.AddMixedWritingSystems(),
        ["embedded links and objects"] = project => project.AddLinks(),
        ["embedded object whose id isn't valid text"] = project => project.AddObjectWithUnusualId(),
        ["empty text"] = project => project.AddEmptyText(),
        ["homographs with the same number"] = project => project.AddHomographs(),
        ["entry without senses"] = project => project.AddEntry("no senses"),
        ["entry without a lexeme form"] = project => project.AddEntryWithoutLexemeForm(),
        ["entry without anything"] = project => project._editor.CreateEntry(),
        ["entry named in the second language only"] = project => project.AddEntryNamedInSecondLanguage(),
        ["senses with gaps"] = project => project.AddSensesWithGaps(),
        ["missing morph type"] = project => project.AddEntryWithoutMorphType(),
        ["allomorphs of another morph type"] = project => project.AddMixedMorphTypes(),
        ["examples with gaps"] = project => project.AddExamplesWithGaps(),
        ["translations of the same type"] = project => project.AddTranslationsOfSameType(),
        ["grammatical info with gaps"] = project => project.AddGrammaticalInfoWithGaps(),
        ["complex form without components"] = project => project.AddComplexFormWithoutComponents(),
        ["component listed twice"] = project => project.AddComponentTwice(),
        ["component in two references"] = project => project.AddComponentInTwoReferences(),
        ["pictures with gaps"] = project => project.AddPicturesWithGaps(),
        ["reversal entries without senses"] = project => project.AddReversalEntriesWithoutSenses(),
        ["entry left out of every publication"] = project => project.AddEntryInNoPublication(),
    };

    /// <summary>Oddities that sync can't cope with today. Each needs a scenario of its own, or it hides what the others do.</summary>
    public static readonly string[] OwnScenario =
    [
        "writing system without a name",
        "complex form type without a name",
        "semantic domain without a name",
        "semantic domain without an abbreviation",
        "embedded object whose id isn't valid text",
    ];

    private readonly ProjectEditor _editor;

    private UntidyProject(LcmCache cache, string idSeed) => _editor = new ProjectEditor(cache, idSeed);

    private LcmCache Cache => _editor.Cache;
    private ILangProject Project => Cache.LangProject;
    private ILexDb LexDb => Project.LexDbOA;

    /// <param name="cache">A new project with the writing systems above</param>
    public static void Fill(LcmCache cache, params string[] without)
    {
        if (without.Except(Oddities.Keys).ToArray() is { Length: > 0 } unknown)
            throw new ArgumentException($"No such oddity: {string.Join(", ", unknown)}");
        NonUndoableUnitOfWorkHelper.Do(cache.ActionHandlerAccessor, () => AddTo(cache, [.. Oddities.Keys.Except(without)]));
        cache.ActionHandlerAccessor.Commit();
    }

    /// <summary>Adds some of the <see cref="Oddities"/> to a project that is being edited.</summary>
    public static void AddTo(LcmCache cache, string[] oddities)
    {
        PrepareWritingSystems(cache);
        foreach (var name in oddities) Oddities[name](new UntidyProject(cache, $"untidy/{name}"));
    }

    private static void PrepareWritingSystems(LcmCache cache)
    {
        var writingSystems = cache.ServiceLocator.WritingSystemManager;
        writingSystems.Get(RightToLeft).RightToLeftScript = true;
        foreach (var tag in new[] { Vernacular, "qaa-x-beta" })
        {
            var ws = writingSystems.Get(tag);
            ws.Language = new LanguageSubtag(ws.Language, $"Untidy {tag}");
        }
    }

    private CoreWritingSystemDefinition GetOrCreateWritingSystem(string tag)
    {
        Cache.ServiceLocator.WritingSystemManager.GetOrSet(tag, out var ws);
        return ws;
    }

    private void AddWritingSystemWithoutName()
    {
        Cache.ServiceLocator.WritingSystems.AddToCurrentVernacularWritingSystems(GetOrCreateWritingSystem(WithoutName));
        _editor.Set(AddEntry("unnamed language").LexemeFormOA, "Form", (WithoutName, "text in an unnamed language"));
    }

    private void AddWritingSystemInBothLists()
    {
        Cache.ServiceLocator.WritingSystems.AddToCurrentVernacularWritingSystems(GetOrCreateWritingSystem(InBothLists));
        var entry = AddEntry("both lists");
        _editor.Set(entry.LexemeFormOA, "Form", (InBothLists, "form in both lists"));
        AddSense(entry, "in both lists", (InBothLists, "gloss in both lists"));
    }

    private void AddTextInHiddenWritingSystem()
    {
        // In the full list but not in the current one, which is what clearing its box in FLEx does
        Cache.ServiceLocator.WritingSystems.AnalysisWritingSystems.Add(GetOrCreateWritingSystem(Hidden));
        AddTextIn(Hidden);
    }

    private void AddTextInUnlistedWritingSystem()
    {
        GetOrCreateWritingSystem(NotInAnyList);
        AddTextIn(NotInAnyList);
    }

    private void AddTextInWritingSystemWithDigit() => AddTextIn(EndsInDigit);

    private void AddTextIn(string ws)
    {
        var entry = AddEntry($"text in {ws}");
        _editor.Set(entry, "Comment", (ws, $"note in {ws}"));
        var sense = AddSense(entry, "several languages", (ws, $"gloss in {ws}"));
        _editor.Set(sense, "Definition", (ws, $"definition in {ws}"));
        AddTranslation(AddExample(sense, "example"), (ws, $"translation in {ws}"));
        _editor.Set(AddPossibility<IPartOfSpeech>(Project.PartsOfSpeechOA, ("en", $"named in {ws}")), "Name", (ws, $"name in {ws}"));
    }

    private void AddRightToLeftText()
    {
        var entry = AddEntry("right to left");
        _editor.Set(entry.LexemeFormOA, "Form", (RightToLeft, "نص تجريبي"));
        _editor.Set(entry, "CitationForm", (RightToLeft, "\u200fنص\u200f (1)"));
        _editor.Set(AddSense(entry, "both directions"), "Definition", ("en", "left نص right"));
    }

    private void AddPartOfSpeechWithoutName()
    {
        var partOfSpeech = AddPossibility<IPartOfSpeech>(Project.PartsOfSpeechOA);
        AddStemInfo(AddSense(AddEntry("nameless part of speech"), "nameless part of speech"), partOfSpeech);
    }

    private void AddPartOfSpeechWithoutAbbreviation() => AddPossibility<IPartOfSpeech>(Project.PartsOfSpeechOA, ("en", "no abbreviation"));

    private void AddPartsOfSpeechWithSameName()
    {
        AddPossibility<IPartOfSpeech>(Project.PartsOfSpeechOA, ("en", "same name"));
        AddPossibility<IPartOfSpeech>(Project.PartsOfSpeechOA, ("en", "same name"));
    }

    private void AddSemanticDomainWithoutName()
    {
        var domain = AddPossibility<ICmSemanticDomain>(Project.SemanticDomainListOA);
        _editor.Set(domain, "Abbreviation", ("en", "10.1"));
        AddSense(AddEntry("nameless domain"), "nameless domain").SemanticDomainsRC.Add(domain);
    }

    private void AddSemanticDomainWithoutAbbreviation()
    {
        var domain = AddPossibility<ICmSemanticDomain>(Project.SemanticDomainListOA, ("en", "no abbreviation"));
        AddSense(AddEntry("domain without abbreviation"), "domain without abbreviation").SemanticDomainsRC.Add(domain);
    }

    private void AddPublicationWithoutName() =>
        AddEntry("not in the nameless publication").DoNotPublishInRC.Add(AddPossibility<ICmPossibility>(LexDb.PublicationTypesOA));

    private void AddPublicationsWithSameName()
    {
        AddPossibility<ICmPossibility>(LexDb.PublicationTypesOA, ("en", "same name"));
        AddPossibility<ICmPossibility>(LexDb.PublicationTypesOA, ("en", "same name"));
    }

    private void AddComplexFormTypeWithoutName()
    {
        var type = AddPossibility<ILexEntryType>(LexDb.ComplexEntryTypesOA);
        AddComplexFormReference(AddEntry("nameless type"), AddEntry("component of nameless type")).ComplexEntryTypesRS.Add(type);
    }

    private void AddComposedAndDecomposedText()
    {
        const string composed = "\u00e9\u00f1\u1ec7";
        const string decomposed = "e\u0301n\u0303e\u0323\u0302";
        // Marks in an order that isn't canonical
        const string unordered = "e\u0302\u0323";
        foreach (var text in new[] { composed, decomposed, unordered })
        {
            var entry = AddEntry(text);
            _editor.Set(entry, "Comment", ("en", text));
            _editor.Set(AddSense(entry, text), "Definition", ("en", $"{composed} {decomposed} {unordered}"));
        }
    }

    private void AddStrayWhitespace()
    {
        foreach (var text in new[] { " leading", "trailing ", "double  space", "\ttab\t", "line\nbreak", "line\u2028separator", "no-break\u00a0space\u00a0", " ", "\u200b" })
        {
            var entry = AddEntry(text);
            _editor.Set(entry, "CitationForm", (Vernacular, text));
            _editor.Set(entry, "Comment", ("en", text));
            var sense = AddSense(entry, text);
            _editor.Set(sense, "Definition", ("en", text));
            var example = AddExample(sense, text);
            example.Reference = _editor.Text(text, "en");
            AddTranslation(example, ("en", text));
        }
    }

    private void AddSpecialCharacters()
    {
        foreach (var text in new[] { "<b>&amp; \"quoted\" 'text'</b>", "\U0001F600 outside the basic plane \U00010330", "\u0301starts with a mark", "\ue000 private use", "soft\u00adhyphen", "a/b~c" })
            _editor.Set(AddSense(AddEntry(text), text), "Definition", ("en", text));
    }

    private void AddStyledText()
    {
        var entry = AddEntry("styled");
        SetStyled(entry, "Comment",
            Run("plain "),
            Run("strong", props => SetString(props, FwTextPropType.ktptNamedStyle, "Strong")),
            Run(" bold", props => SetNumber(props, FwTextPropType.ktptBold, FwTextPropVar.ktpvEnum, (int)FwTextToggleVal.kttvForceOn)),
            Run(" italic", props => SetNumber(props, FwTextPropType.ktptItalic, FwTextPropVar.ktpvEnum, (int)FwTextToggleVal.kttvInvert)));
        SetStyled(entry, "LiteralMeaning",
            Run("style that doesn't exist", props => SetString(props, FwTextPropType.ktptNamedStyle, "No Such Style")));
        var sense = AddSense(entry, "styled");
        SetStyled(sense, "Definition",
            Run("large", props => SetNumber(props, FwTextPropType.ktptFontSize, FwTextPropVar.ktpvMilliPoint, 18000)),
            Run("colored", props =>
            {
                SetNumber(props, FwTextPropType.ktptForeColor, FwTextPropVar.ktpvDefault, 0x0000ff);
                SetNumber(props, FwTextPropType.ktptBackColor, FwTextPropVar.ktpvDefault, 0x00ffff);
                SetNumber(props, FwTextPropType.ktptUnderColor, FwTextPropVar.ktpvDefault, 0xff0000);
                SetNumber(props, FwTextPropType.ktptUnderline, FwTextPropVar.ktpvEnum, (int)FwUnderlineType.kuntSquiggle);
            }),
            Run("raised", props => SetNumber(props, FwTextPropType.ktptSuperscript, FwTextPropVar.ktpvEnum, (int)FwSuperscriptVal.kssvSuper)),
            Run("another font", props => SetString(props, FwTextPropType.ktptFontFamily, "Courier New")));
        SetStyled(AddExample(sense, "styled"), "Example",
            Run("whole text in one style", props => SetString(props, FwTextPropType.ktptNamedStyle, "Emphasized Text")));
    }

    private void AddMixedWritingSystems()
    {
        var entry = AddEntry("mixed languages");
        SetStyled(entry, "Comment", Run("English "), Run("vernacular", ws: Vernacular), Run(" français", ws: "fr"), Run(" ", ws: RightToLeft), Run("نص", ws: RightToLeft));
        var sense = AddSense(entry, "mixed languages");
        // The text of the English alternative is marked as another language throughout
        SetStyled(sense, "Definition", Run("en français", ws: "fr"));
        AddExample(sense, "mixed").Reference = Join(Run("Source ", ws: "en"), Run("vernacular", ws: Vernacular));
    }

    private void AddLinks()
    {
        var entry = AddEntry("links");
        SetStyled(entry, "Comment",
            Run("see "),
            Run("a website", props => SetString(props, FwTextPropType.ktptObjData, (char)FwObjDataTypes.kodtExternalPathName + "https://example.org/?a=1&b=2")),
            Run(" and "),
            Run("another entry", props => SetString(props, FwTextPropType.ktptObjData,
                (char)FwObjDataTypes.kodtExternalPathName + $"silfw://localhost/link?database=this%24&tool=lexiconEdit&guid={entry.Guid}&tag=")));
        Embed(entry.Guid);
    }

    private void AddObjectWithUnusualId() => Embed(IdWithHalfSurrogatePair);

    /// <summary>
    /// Puts an object in the middle of a text the way FLEx does: a placeholder character with the object's id.
    /// FLEx embeds pictures, but liblcm gives those a random id, so this uses an entry.
    /// </summary>
    private void Embed(Guid id)
    {
        var entries = Cache.ServiceLocator.GetInstance<ILexEntryRepository>();
        if (!entries.TryGetObject(id, out _)) Cache.ServiceLocator.GetInstance<ILexEntryFactory>().Create(id, LexDb);
        var text = _editor.Text("before  after", "en").GetBldr();
        TsStringUtils.InsertOrcIntoPara(id, FwObjDataTypes.kodtGuidMoveableObjDisp, text, 7, 7, _editor.Ws("en"));
        _editor.Data.SetMultiStringAlt(AddSense(AddEntry("embedded object"), "embedded object").Hvo, LexSenseTags.kflidDefinition, _editor.Ws("en"), text.GetString());
    }

    private void AddEmptyText()
    {
        var entry = AddEntry("");
        _editor.Set(entry, "CitationForm", (Vernacular, ""));
        _editor.Set(entry, "Comment", ("en", ""), ("fr", "not empty"));
        var sense = AddSense(entry, "", ("fr", ""));
        _editor.Set(sense, "Definition", ("en", ""));
        var example = AddExample(sense, "");
        example.Reference = TsStringUtils.EmptyString(_editor.Ws("en"));
        AddTranslation(example, ("en", ""));
    }

    private void AddHomographs()
    {
        // Two people who each added the same word, and then Send/Receive, leave the same number twice
        foreach (var number in new[] { 1, 1, 0, 5 })
        {
            var entry = AddEntry("homograph");
            AddSense(entry, $"homograph numbered {number}");
            entry.HomographNumber = number;
        }
    }

    private void AddEntryWithoutLexemeForm()
    {
        var entry = _editor.CreateEntry();
        _editor.Set(entry, "CitationForm", (Vernacular, "citation form only"));
        AddSense(entry, "no lexeme form");
    }

    private void AddEntryNamedInSecondLanguage()
    {
        var entry = _editor.CreateEntry();
        entry.LexemeFormOA = CreateForm(entry, MoMorphTypeTags.kguidMorphStem);
        _editor.Set(entry.LexemeFormOA, "Form", ("qaa-x-beta", "only in the second language"));
        AddSense(entry, "named in the second language");
    }

    private void AddSensesWithGaps()
    {
        var entry = AddEntry("senses with gaps");
        _editor.Create<ILexSense>(entry, "Senses");
        _editor.Set(_editor.Create<ILexSense>(entry, "Senses"), "Definition", ("en", "a definition but no gloss"));
        AddSense(entry, "same gloss");
        AddSense(entry, "same gloss");
        _editor.Create<ILexSense>(_editor.Create<ILexSense>(entry, "Senses"), "Senses");
    }

    private void AddEntryWithoutMorphType()
    {
        var entry = AddEntry("no morph type");
        entry.LexemeFormOA.MorphTypeRA = null;
        AddSense(entry, "no morph type");
    }

    private void AddMixedMorphTypes()
    {
        var entry = AddEntry("mixed morph types");
        var allomorph = _editor.Create<IMoAffixAllomorph>(entry, "AlternateForms");
        allomorph.MorphTypeRA = MorphType(MoMorphTypeTags.kguidMorphPrefix);
        _editor.Set(allomorph, "Form", (Vernacular, "prefix of a stem"));
        AddSense(entry, "mixed morph types");
    }

    private void AddExamplesWithGaps()
    {
        var sense = AddSense(AddEntry("examples with gaps"), "examples with gaps");
        _editor.Create<ILexExampleSentence>(sense, "Examples");
        _editor.Create<ILexExampleSentence>(sense, "Examples").Reference = _editor.Text("only a reference", "en");
        AddTranslation(_editor.Create<ILexExampleSentence>(sense, "Examples"), ("en", "only a translation"));
        _editor.Create<ICmTranslation>(AddExample(sense, "translation without type or text"), "Translations");
    }

    private void AddTranslationsOfSameType()
    {
        var example = AddExample(AddSense(AddEntry("translations"), "translations"), "translated twice");
        AddTranslation(example, ("en", "one free translation"));
        AddTranslation(example, ("en", "another free translation"));
        var withoutType = _editor.Create<ICmTranslation>(example, "Translations");
        _editor.Set(withoutType, "Translation", ("en", "translation without a type"));
    }

    private void AddGrammaticalInfoWithGaps()
    {
        var entry = AddEntry("grammatical info with gaps");
        AddStemInfo(AddSense(entry, "no part of speech"), null);
        AddSense(entry, "no grammatical info");
        _editor.Create<IMoStemMsa>(entry, "MorphoSyntaxAnalyses"); // left behind by a sense that was deleted
    }

    private void AddComplexFormWithoutComponents()
    {
        var reference = _editor.Create<ILexEntryRef>(AddEntry("no components"), "EntryRefs");
        reference.RefType = LexEntryRefTags.krtComplexForm;
        reference.ComplexEntryTypesRS.Add((ILexEntryType)LexDb.ComplexEntryTypesOA.PossibilitiesOS[0]);
        // Neither components nor types
        _editor.Create<ILexEntryRef>(AddEntry("empty reference"), "EntryRefs").RefType = LexEntryRefTags.krtComplexForm;
    }

    private void AddComponentTwice()
    {
        var component = AddEntry("reduplicated");
        AddComplexFormReference(AddEntry("reduplicated reduplicated"), component, component);
    }

    private void AddComponentInTwoReferences()
    {
        var component = AddEntry("shared component");
        var complexForm = AddEntry("two references");
        AddComplexFormReference(complexForm, component, AddEntry("first partner"));
        AddComplexFormReference(complexForm, component, AddEntry("second partner"));
    }

    private void AddPicturesWithGaps()
    {
        var sense = AddSense(AddEntry("pictures with gaps"), "pictures with gaps");
        _editor.Create<ICmPicture>(sense, "Pictures");
        var picture = _editor.Create<ICmPicture>(sense, "Pictures");
        _editor.Set(picture, "Caption", (Vernacular, "the file is missing"));
        var folder = Project.PicturesOC.FirstOrDefault() ?? _editor.Create<ICmFolder>(Project, "Pictures");
        var file = _editor.Create<ICmFile>(folder, "Files");
        file.InternalPath = "Pictures/missing.png";
        picture.PictureFileRA = file;
    }

    private void AddReversalEntriesWithoutSenses()
    {
        var index = LexDb.ReversalIndexesOC.Single(i => i.WritingSystem == "en");
        _editor.Create<IReversalIndexEntry>(index, "Entries");
        foreach (var _ in Enumerable.Range(0, 2))
            _editor.Set(_editor.Create<IReversalIndexEntry>(index, "Entries"), "ReversalForm", ("en", "no senses"));
    }

    private void AddEntryInNoPublication()
    {
        var entry = AddEntry("in no publication");
        foreach (var publication in LexDb.PublicationTypesOA.PossibilitiesOS) entry.DoNotPublishInRC.Add(publication);
    }

    private ILexEntry AddEntry(string lexemeForm)
    {
        var entry = _editor.CreateEntry();
        entry.LexemeFormOA = CreateForm(entry, MoMorphTypeTags.kguidMorphStem);
        _editor.Set(entry.LexemeFormOA, "Form", (Vernacular, lexemeForm));
        return entry;
    }

    private IMoStemAllomorph CreateForm(ILexEntry entry, Guid morphType)
    {
        var form = _editor.Create<IMoStemAllomorph>(entry, "LexemeForm");
        form.MorphTypeRA = MorphType(morphType);
        return form;
    }

    private IMoMorphType MorphType(Guid id) => Cache.ServiceLocator.GetInstance<IMoMorphTypeRepository>().GetObject(id);

    private ILexSense AddSense(ILexEntry entry, string gloss, params (string Ws, string Text)[] otherGlosses)
    {
        var sense = _editor.Create<ILexSense>(entry, "Senses");
        _editor.Set(sense, "Gloss", [("en", gloss), .. otherGlosses]);
        return sense;
    }

    private void AddStemInfo(ILexSense sense, IPartOfSpeech? partOfSpeech)
    {
        var info = _editor.Create<IMoStemMsa>(sense.Entry, "MorphoSyntaxAnalyses");
        info.PartOfSpeechRA = partOfSpeech;
        sense.MorphoSyntaxAnalysisRA = info;
    }

    private ILexExampleSentence AddExample(ILexSense sense, string text)
    {
        var example = _editor.Create<ILexExampleSentence>(sense, "Examples");
        _editor.Set(example, "Example", (Vernacular, text));
        return example;
    }

    private void AddTranslation(ILexExampleSentence example, params (string Ws, string Text)[] text)
    {
        var freeTranslation = Cache.ServiceLocator.GetInstance<ICmPossibilityRepository>().GetObject(CmPossibilityTags.kguidTranFreeTranslation);
        var translation = Cache.ServiceLocator.GetInstance<ICmTranslationFactory>().Create(example, freeTranslation, _editor.NextId("CmTranslation"));
        _editor.Set(translation, "Translation", text);
    }

    private T AddPossibility<T>(ICmPossibilityList list, params (string Ws, string Text)[] name) where T : ICmPossibility
    {
        var item = _editor.Create<T>(list, "Possibilities");
        _editor.Set(item, "Name", name);
        return item;
    }

    private ILexEntryRef AddComplexFormReference(ILexEntry complexForm, params ILexEntry[] components)
    {
        var reference = _editor.Create<ILexEntryRef>(complexForm, "EntryRefs");
        reference.RefType = LexEntryRefTags.krtComplexForm;
        foreach (var component in components) reference.ComponentLexemesRS.Add(component);
        reference.PrimaryLexemesRS.Add(components[0]);
        return reference;
    }

    private void SetStyled(ICmObject obj, string property, params ITsString[] runs) =>
        _editor.Data.SetMultiStringAlt(obj.Hvo, _editor.Property(obj, property), _editor.Ws(property == "Example" ? Vernacular : "en"), Join(runs));

    private ITsString Run(string text, Action<ITsPropsBldr>? style = null, string ws = "en")
    {
        var props = TsStringUtils.MakePropsBldr();
        props.SetIntPropValues((int)FwTextPropType.ktptWs, (int)FwTextPropVar.ktpvDefault, _editor.Ws(ws));
        style?.Invoke(props);
        return TsStringUtils.MakeString(text, props.GetTextProps());
    }

    private static ITsString Join(params ITsString[] runs)
    {
        var builder = TsStringUtils.MakeIncStrBldr();
        foreach (var run in runs) builder.AppendTsString(run);
        return builder.GetString();
    }

    private static void SetString(ITsPropsBldr props, FwTextPropType type, string value) => props.SetStrPropValue((int)type, value);

    private static void SetNumber(ITsPropsBldr props, FwTextPropType type, FwTextPropVar variation, int value) =>
        props.SetIntPropValues((int)type, (int)variation, value);
}
