using SIL.LCModel;
using SIL.LCModel.DomainServices;
using SyncChecks.RawFwData;

namespace SyncChecks.GeneratedProjects;

/// <summary>
/// Gives words of a real project what FwLite doesn't show, on top of what they have.
/// The words are used in the project's texts, so their forms, senses and grammatical info are in word analyses as well.
/// </summary>
public static class HiddenData
{
    private const int StemCount = 24;
    private const string EntryText = "hidden text of the word", SenseText = "hidden text of the sense";

    private static readonly string[] EntryTexts = ["Bibliography", "Restrictions", "SummaryDefinition"];
    private static readonly string[] SenseTexts = ["AnthroNote", "Bibliography", "DiscourseNote", "EncyclopedicInfo", "GeneralNote", "GrammarNote", "PhonologyNote", "Restrictions", "SemanticsNote", "SocioLinguisticsNote"];

    /// <summary>Stems without links to other words, in the same order each time. Several have more than one sense, and those come first.</summary>
    public static RawObject[] Stems(RawProject files) => [.. WithHiddenData(files).Where(e => files.Owned(e, "LexemeForm")[0].Class == "MoStemAllomorph" && !IsLinked(files, e))];

    /// <summary>Inflectional affixes with a slot</summary>
    public static RawObject[] Affixes(RawProject files) => [.. WithHiddenData(files).Where(e => files.Owned(e, "LexemeForm")[0].Class == "MoAffixAllomorph")];

    /// <summary>A complex form of two words, the second of which is its sense</summary>
    public static RawObject ComplexForm(RawProject files) => WithHiddenData(files).First(e => files.Owned(e, "EntryRefs").Any(r => r.Class == "LexEntryRef"));

    public static RawObject Variant(RawProject files) => WithHiddenData(files).First(e => files.Owned(e, "EntryRefs").Any(r => r.Class == RawObject.VariantClass));

    private static IEnumerable<RawObject> WithHiddenData(RawProject files) => files.All("LexEntry")
        .Where(e => e.Parts.GetValueOrDefault(new("Bibliography", files.Analysis[0]))?.Value == EntryText)
        .OrderByDescending(e => files.Senses(e).Length > 1);

    private static bool IsLinked(RawProject files, RawObject entry)
    {
        var ids = files.WithOwned(entry).Select(o => o.Id).ToHashSet();
        return entry.OwnedObjects.ContainsKey("EntryRefs")
            || files.All("LexEntryRef").Concat(files.All(RawObject.VariantClass)).Any(r => r.References("ComponentLexemes").Any(ids.Contains));
    }

    public static void AddTo(ProjectEditor flex, RawProject files)
    {
        var bundles = files.All("WfiMorphBundle").ToArray();
        var analysed = bundles.SelectMany(b => b.References("Sense")).ToHashSet();
        var used = files.All("LexEntry").Where(e => !IsLinked(files, e) && files.Senses(e).Any(s => analysed.Contains(s.Id))).ToArray();
        var stems = used.Where(e => files.Owned(e, "LexemeForm")[0].Class == "MoStemAllomorph" && files.Senses(e).All(s => files.Reference(s, "MorphoSyntaxAnalysis")?.Class == "MoStemMsa"))
            .OrderByDescending(e => files.Senses(e).Length > 1).ThenByDescending(e => e.OwnedObjects.ContainsKey("AlternateForms")).Take(StemCount).Select(e => flex.Get<ILexEntry>(e.Id)).ToArray();
        var affixes = used.Where(e => files.Senses(e).All(s => files.Reference(s, "MorphoSyntaxAnalysis") is { Class: "MoInflAffMsa" } info && info.References("Slots").Length > 0))
            .Take(4).Select(e => flex.Get<ILexEntry>(e.Id)).ToArray();

        var (project, lexDb) = (flex.Cache.LangProject, flex.Cache.LangProject.LexDbOA);
        var stratum = flex.Create<IMoStratum>(project.MorphologicalDataOA, "Strata");
        flex.Set(stratum, "Name", (files.Analysis[0], "stratum"));
        var slot = files.All("MoInflAffixSlot").Select(s => flex.Get<IMoInflAffixSlot>(s.Id)).First();
        var (vernacular, analysis) = (files.Vernacular[0], files.Analysis[0]);
        var index = lexDb.ReversalIndexesOC.First();
        var words = stems.Concat(affixes).ToArray();
        var relations = AddRelationTypes(flex, analysis);

        foreach (var (i, entry) in words.Index())
        {
            foreach (var property in EntryTexts) flex.Set(entry, property, (analysis, EntryText));
            var pronunciation = flex.Create<ILexPronunciation>(entry, "Pronunciations");
            flex.Set(pronunciation, "Form", (vernacular, $"pronunciation {i}"));
            var etymology = flex.Create<ILexEtymology>(entry, "Etymology");
            flex.Set(etymology, "Form", (vernacular, $"source {i}"));
            var allomorph = AddAllomorph(entry);
            // An analysis that uses the other form of the word
            if (entry.LexemeFormOA.ReferringObjects.OfType<IWfiMorphBundle>().OrderBy(b => b.Guid).FirstOrDefault() is { } bundle) bundle.MorphRA = allomorph;

            foreach (var sense in entry.AllSenses)
            {
                foreach (var property in SenseTexts) flex.Set(sense, property, (analysis, SenseText));
                sense.AnthroCodesRC.Add((ICmAnthroItem)project.AnthroListOA.PossibilitiesOS[0]);
                sense.DoNotPublishInRC.Add(lexDb.PublicationTypesOA.PossibilitiesOS[^1]);
                var note = flex.Create<ILexExtendedNote>(sense, "ExtendedNote");
                flex.Set(note, "Discussion", (analysis, "discussion"));
                var reversal = flex.Create<IReversalIndexEntry>(index, "Entries");
                flex.Set(reversal, "ReversalForm", (index.WritingSystem, $"reversal {i}"));
                reversal.SensesRS.Add(sense);
                if (sense.MorphoSyntaxAnalysisRA is IMoStemMsa stemInfo)
                {
                    stemInfo.StratumRA = stratum;
                    stemInfo.SlotsRC.Add(slot);
                }
                if (sense.ExamplesOS.Count == 0) flex.Set(flex.Create<ILexExampleSentence>(sense, "Examples"), "Example", (vernacular, $"example {i}"));
                foreach (var example in sense.ExamplesOS) example.DoNotPublishInRC.Add(lexDb.PublicationTypesOA.PossibilitiesOS[^1]);
                var picture = flex.Create<ICmPicture>(sense, "Pictures");
                picture.UpdatePicture(WritePicture(flex), flex.Text($"caption {i}", vernacular), CmFolderTags.DefaultPictureFolder, flex.Ws(vernacular));
                picture.ScaleFactor = 50;
            }

            var next = words[(i + 1) % words.Length];
            foreach (var (type, betweenSenses) in relations)
            {
                var relation = flex.Create<ILexReference>(type, "Members");
                relation.TargetsRS.Add(betweenSenses ? entry.SensesOS[0] : entry);
                relation.TargetsRS.Add(betweenSenses ? next.SensesOS[0] : next);
            }
        }

        AddLinks(stems[^6..]);
        // The project didn't change today
        foreach (var entry in words) entry.DateModified = new DateTime(2020, 1, 2, 3, 4, 5);

        IMoForm AddAllomorph(ILexEntry entry)
        {
            IMoForm allomorph = entry.LexemeFormOA is IMoAffixAllomorph ? flex.Create<IMoAffixAllomorph>(entry, "AlternateForms") : flex.Create<IMoStemAllomorph>(entry, "AlternateForms");
            allomorph.MorphTypeRA = entry.LexemeFormOA.MorphTypeRA;
            flex.Set(allomorph, "Form", (vernacular, $"other{entry.LexemeFormOA.Form.get_String(flex.Ws(vernacular)).Text}"));
            var environment = project.PhonologicalDataOA.EnvironmentsOS[0];
            if (allomorph is IMoStemAllomorph stem) stem.PhoneEnvRC.Add(environment);
            else ((IMoAffixAllomorph)allomorph).PhoneEnvRC.Add(environment);
            return allomorph;
        }

        void AddLinks(ILexEntry[] linked)
        {
            var complexForm = flex.Create<ILexEntryRef>(linked[0], "EntryRefs");
            complexForm.RefType = LexEntryRefTags.krtComplexForm;
            complexForm.ComplexEntryTypesRS.Add((ILexEntryType)lexDb.ComplexEntryTypesOA.PossibilitiesOS[0]);
            complexForm.ComponentLexemesRS.Add(linked[1]);
            complexForm.ComponentLexemesRS.Add(linked[2].SensesOS[0]);
            complexForm.PrimaryLexemesRS.Add(linked[1]);
            complexForm.ShowComplexFormsInRS.Add(linked[2].SensesOS[0]);
            flex.Set(complexForm, "Summary", (analysis, "summary"));
            foreach (var (variant, main) in new[] { (linked[3], (ICmObject)linked[4]), (linked[5], linked[4].SensesOS[0]) })
            {
                var reference = flex.Create<ILexEntryRef>(variant, "EntryRefs");
                reference.RefType = LexEntryRefTags.krtVariant;
                reference.VariantEntryTypesRS.Add((ILexEntryType)lexDb.VariantEntryTypesOA.PossibilitiesOS[0]);
                reference.ComponentLexemesRS.Add(main);
                flex.Set(reference, "Summary", (analysis, "comment"));
                variant.DoNotShowMainEntryInRC.Add(lexDb.PublicationTypesOA.PossibilitiesOS[0]);
            }
        }
    }

    private static (ILexRefType Type, bool BetweenSenses)[] AddRelationTypes(ProjectEditor flex, string analysis) =>
    [
        .. new[] { LexRefTypeTags.MappingTypes.kmtSensePair, LexRefTypeTags.MappingTypes.kmtEntryCollection, LexRefTypeTags.MappingTypes.kmtSenseSequence, LexRefTypeTags.MappingTypes.kmtEntryAsymmetricPair }.Select(mapping =>
        {
            var type = flex.Create<ILexRefType>(flex.Cache.LangProject.LexDbOA.ReferencesOA, "Possibilities");
            type.MappingType = (int)mapping;
            flex.Set(type, "Name", (analysis, $"{mapping}"));
            return (type, $"{mapping}".StartsWith("kmtSense"));
        }),
    ];

    private static string WritePicture(ProjectEditor flex)
    {
        var path = Path.Combine(flex.Cache.LangProject.LinkedFilesRootDir, "Pictures", "hidden-data.png");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        if (!File.Exists(path)) File.WriteAllBytes(path, [1, 2, 3]);
        return path;
    }
}
