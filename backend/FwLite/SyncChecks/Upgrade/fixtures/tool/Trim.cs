using FwDataMiniLcmBridge.Api;
using SIL.LCModel;
using SIL.LCModel.Core.KernelInterfaces;
using SIL.LCModel.Core.Text;
using SIL.LCModel.Core.WritingSystems;
using SIL.LCModel.Infrastructure;
using SIL.WritingSystems;

/// <summary>Cuts sena-3 down to a few entries and fills every field FW Lite models, plus some it doesn't.</summary>
static class Trim
{
    const int EntriesToKeep = 40;

    public static void Run(FwDataMiniLcmApi api)
    {
        var cache = api.Cache;
        var project = cache.LangProject;
        T Factory<T>() => cache.ServiceLocator.GetInstance<T>();

        NonUndoableUnitOfWorkHelper.Do(cache.ActionHandlerAccessor, () =>
        {
            var all = project.LexDbOA.Entries.OrderBy(e => e.Guid).ToArray();
            var keep = all.Where(e => e.EntryRefsOS.Count > 0).Take(8)
                .SelectMany(e => e.EntryRefsOS.SelectMany(r => r.ComponentLexemesRS)
                    .Select(c => c as ILexEntry ?? ((ILexSense)c).Entry).Prepend(e))
                .Concat(all.GroupBy(e => e.PrimaryMorphType).Select(g => g.First()))
                .Concat(all.Where(e => e.HomographNumber > 0).GroupBy(e => e.HomographForm).Take(2).SelectMany(g => g))
                .Concat(all.Where(e => e.AllSenses.Any(x => x.ExamplesOS.Count > 1 && x.SemanticDomainsRC.Count > 0)))
                .Distinct().Take(EntriesToKeep).ToHashSet();
            foreach (var entry in all.Where(e => !keep.Contains(e))) entry.Delete();

            var usedDomains = keep.SelectMany(e => e.AllSenses).SelectMany(x => x.SemanticDomainsRC).ToHashSet();
            // Children go with their parent, so a top-level domain stays when anything below it is used
            foreach (var domain in Factory<ICmSemanticDomainRepository>().AllInstances().OrderByDescending(d => d.Hvo).ToArray())
            {
                if (!domain.IsValidObject || usedDomains.Contains(domain)) continue;
                if (domain.SubPossibilitiesOS.Count == 0 && domain.OwnerOfClass<ICmSemanticDomain>() is not null) domain.Delete();
            }
        });
        api.Save();

        NonUndoableUnitOfWorkHelper.Do(cache.ActionHandlerAccessor, () =>
        {
            var (vern, anal) = (cache.DefaultVernWs, cache.DefaultAnalWs);
            var otherAnal = project.CurrentAnalysisWritingSystems.Last().Handle;
            ITsString Text(string text, int ws) => TsStringUtils.MakeString(text, ws);
            ITsString Styled(int ws)
            {
                var text = TsStringUtils.MakeStrBldr();
                text.Replace(0, 0, "plain ", TsStringUtils.PropsForWs(ws));
                text.Replace(6, 6, "emphasized", TsStringUtils.PropsForWs(ws));
                text.SetStrPropValue(6, 16, (int)FwTextPropType.ktptNamedStyle, "Emphasized Text");
                text.Replace(16, 16, " vernacular", TsStringUtils.PropsForWs(vern));
                return text.GetString();
            }

            var entry = project.LexDbOA.Entries.OrderBy(e => e.Guid)
                .First(e => e.SensesOS.Count > 0 && e.SensesOS[0].ExamplesOS.Count > 1);
            var sense = entry.SensesOS[0];
            var example = sense.ExamplesOS[0];

            entry.CitationForm.set_String(vern, Text("citation", vern));
            entry.LiteralMeaning.set_String(anal, Styled(anal));
            entry.LiteralMeaning.set_String(otherAnal, Text("literal", otherAnal));
            entry.Comment.set_String(anal, Styled(anal));
            sense.Definition.set_String(anal, Styled(anal));
            sense.Definition.set_String(otherAnal, Text("definition", otherAnal));
            example.Reference = Text("reference", anal);
            example.AddLiteralTranslation(Factory<ICmTranslationFactory>(), cache, Text("second translation", anal));
            // Example with an empty translation, as FLEx leaves behind when one is cleared
            Factory<ICmTranslationFactory>().Create(sense.ExamplesOS[1], FreeTranslation(cache));

            // Fields FW Lite doesn't model must survive too
            entry.Bibliography.set_String(anal, Text("bibliography", anal));
            entry.SummaryDefinition.set_String(anal, Text("summary", anal));
            sense.GeneralNote.set_String(anal, Styled(anal));
            sense.ScientificName = Text("scientific", anal);
            var pronunciation = Factory<ILexPronunciationFactory>().Create();
            entry.PronunciationsOS.Add(pronunciation);
            pronunciation.Form.set_String(vern, Text("pronunciation", vern));
            var subsense = Factory<ILexSenseFactory>().Create();
            sense.SensesOS.Add(subsense);
            subsense.Gloss.set_String(anal, Text("subsense", anal));

            var publications = project.LexDbOA.PublicationTypesOA;
            var second = Factory<ICmPossibilityFactory>().Create();
            publications.PossibilitiesOS.Add(second);
            second.Name.set_String(anal, Text("Second dictionary", anal));
            entry.DoNotPublishInRC.Add(second);
            sense.DoNotPublishInRC.Add(second);

            var pictures = Path.Combine(api.Project.ProjectFolder, "LinkedFiles", "Pictures");
            Directory.CreateDirectory(pictures);
            foreach (var name in new[] { "one", "two" })
            {
                var file = Path.Combine(pictures, name + ".png");
                File.WriteAllBytes(file, Convert.FromBase64String(
                    "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg=="));
                var picture = Factory<ICmPictureFactory>().Create();
                sense.PicturesOS.Add(picture);
                picture.UpdatePicture(file, Text("caption " + name, vern), CmFolderTags.LocalPictures, vern);
                picture.Caption.set_String(anal, Text("caption " + name, anal));
            }

            project.DefaultVernacularWritingSystem.DefaultCollation =
                new IcuRulesCollationDefinition("standard") { IcuRules = "&B < ny" };

            Factory<WritingSystemManager>().GetOrSet("seh-Zxxx-x-audio", out var audio);
            project.CurrentVernacularWritingSystems.Add(audio);
            project.VernacularWritingSystems.Add(audio);
            var recordings = Path.Combine(api.Project.ProjectFolder, "LinkedFiles", "AudioVisual");
            Directory.CreateDirectory(recordings);
            File.WriteAllBytes(Path.Combine(recordings, "word.wav"), "RIFF"u8.ToArray());
            entry.CitationForm.set_String(audio.Handle, Text("word.wav", audio.Handle));

            // A component that is a sense, and one entry with two complex form types
            var complex = project.LexDbOA.Entries.OrderBy(e => e.Guid)
                .First(e => e.EntryRefsOS.Any(r => r.RefType == LexEntryRefTags.krtComplexForm));
            var complexRef = complex.EntryRefsOS.First(r => r.RefType == LexEntryRefTags.krtComplexForm);
            if (complex != entry) complexRef.ComponentLexemesRS.Add(sense);
            foreach (var type in project.LexDbOA.ComplexEntryTypesOA.PossibilitiesOS.OfType<ILexEntryType>().Take(2))
                if (!complexRef.ComplexEntryTypesRS.Contains(type)) complexRef.ComplexEntryTypesRS.Add(type);
        });
        cache.ServiceLocator.WritingSystemManager.Save();
        api.Save();
        Console.WriteLine($"{project.LexDbOA.Entries.Count()} entries, {Factory<ICmSemanticDomainRepository>().Count} semantic domains, " +
            $"{Factory<ILexEntryRefRepository>().Count} entry refs, {Factory<ICmPictureRepository>().Count} pictures");
    }

    static ICmPossibility FreeTranslation(LcmCache cache) =>
        cache.ServiceLocator.GetInstance<ICmPossibilityRepository>().GetObject(CmPossibilityTags.kguidTranFreeTranslation);

    static void AddLiteralTranslation(this ILexExampleSentence example, ICmTranslationFactory factory, LcmCache cache, ITsString text) =>
        factory.Create(example, cache.ServiceLocator.GetInstance<ICmPossibilityRepository>()
            .GetObject(CmPossibilityTags.kguidTranLiteralTranslation)).Translation.set_String(cache.DefaultAnalWs, text);
}
