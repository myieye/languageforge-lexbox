using FwDataMiniLcmBridge.Tests.MiniLcmTests;
using FwLiteProjectSync.Tests.Fixtures;
using MiniLcm;
using MiniLcm.Models;
using SIL.LCModel;
using SIL.LCModel.Application;
using SIL.LCModel.Core.Cellar;
using SIL.LCModel.Core.KernelInterfaces;
using SIL.LCModel.Core.Text;
using SIL.LCModel.DomainServices;
using SIL.LCModel.Infrastructure;

namespace FwLiteProjectSync.Tests;

public class UndoLoss(SyncFixture fixture) : MergeSyncTestsBase(fixture)
{
    private readonly Dictionary<Guid, string> _label = [];

    [Theory]
    [InlineData("merge")]
    [InlineData("merge, combine")]
    [InlineData("delete")]
    [InlineData("merge B first")]
    public async Task Run(string how)
    {
        var cache = FwData.Cache;
        int en = cache.DefaultAnalWs, vern = cache.DefaultVernWs;
        await CreateEntry(FwData, "A", Sense("a1", "ea"), Sense("a2"));
        await CreateEntry(FwData, "B", Sense("b1", "eb"));
        await CreateEntry(FwData, "C", Sense("c1", "ec"));
        FieldDescription Field(string name, int cls, CellarPropertyType type)
        {
            var f = new FieldDescription(cache) { Userlabel = name, Class = cls, Type = type, WsSelector = en };
            if (type is CellarPropertyType.ReferenceAtomic or CellarPropertyType.ReferenceCollection) { f.DstCls = CmLocationTags.kClassId; f.ListRootId = cache.LangProject.LocationsOA.Guid; }
            NonUndoableUnitOfWorkHelper.Do(cache.ActionHandlerAccessor, f.UpdateCustomField);
            return f;
        }
        NonUndoableUnitOfWorkHelper.Do(cache.ActionHandlerAccessor, () => cache.LangProject.LocationsOA ??= Create<ICmPossibilityListFactory>().Create());
        var mdc = cache.ServiceLocator.GetInstance<IFwMetaDataCacheManaged>();
        foreach (var (cls, n) in new[] { (LexEntryTags.kClassId, "E"), (LexSenseTags.kClassId, "S"), (MoFormTags.kClassId, "F"), (LexExampleSentenceTags.kClassId, "X") })
        {
            if (mdc.GetFields(cls, false, (int)CellarPropertyTypeFilter.All).Any(f => mdc.IsCustom(f) && mdc.GetFieldName(f) == "num" + n)) continue;
            Field("num" + n, cls, CellarPropertyType.Integer);
            Field("date" + n, cls, CellarPropertyType.GenDate);
            Field("text" + n, cls, CellarPropertyType.String);
            Field("multi" + n, cls, CellarPropertyType.MultiUnicode);
            Field("item" + n, cls, CellarPropertyType.ReferenceAtomic);
            Field("list" + n, cls, CellarPropertyType.ReferenceCollection);
        }
        FwData.Do(() =>
        {
            var sl = cache.ServiceLocator;
            var place = sl.GetInstance<ICmLocationFactory>().Create(); cache.LangProject.LocationsOA.PossibilitiesOS.Add(place);
            var status = sl.GetInstance<ICmPossibilityFactory>().Create(); (cache.LangProject.StatusOA ??= Create<ICmPossibilityListFactory>().Create()).PossibilitiesOS.Add(status);
            ICmPossibility Poss(Func<ICmPossibilityList> get, Action<ICmPossibilityList> set) { var l = get(); if (l is null) { l = Create<ICmPossibilityListFactory>().Create(); set(l); } var p = sl.GetInstance<ICmPossibilityFactory>().Create(); l.PossibilitiesOS.Add(p); return p; }
            var lang = Poss(() => cache.LangProject.LexDbOA.LanguagesOA, l => cache.LangProject.LexDbOA.LanguagesOA = l);
            var lp = cache.LangProject;
            foreach (var name in new[] { "A", "B" })
            {
                var e = LexEntry(name);
                var both = name == "A" ? "A" : null;
                if (name == "B") continue;
                Customs(e, "E", place); Customs(e.LexemeFormOA, "F", place); Customs(e.SensesOS[0], "S", place); Customs(e.SensesOS[0].ExamplesOS[0], "X", place);
                e.Bibliography.set_String(en, "biblio"); e.Comment.set_String(en, "note"); e.Restrictions.set_String(en, "restr"); e.SummaryDefinition.set_String(en, "summary");
                e.LiteralMeaning.set_String(en, "literal"); e.ImportResidue = TsStringUtils.MakeString("import", en); e.DoNotUseForParsing = true;
                e.DateCreated = new DateTime(2001, 2, 3); 
                var ety = Create<ILexEtymologyFactory>().Create(); e.EtymologyOS.Add(ety); ety.Form.set_String(vern, "etyform"); ety.Gloss.set_String(en, "etygloss"); ety.LanguageRS.Add(lang);
                var pron = Create<ILexPronunciationFactory>().Create(); e.PronunciationsOS.Add(pron); pron.Form.set_String(vern, "pron"); pron.LocationRA = place;
                var allo = Create<IMoStemAllomorphFactory>().Create(); e.AlternateFormsOS.Add(allo); allo.Form.set_String(vern, "allo");
                e.LexemeFormOA.IsAbstract = true;
                var s = e.SensesOS[0];
                s.AnthroNote.set_String(en, "anthro"); s.Bibliography.set_String(en, "sbib"); s.DiscourseNote.set_String(en, "disc"); s.EncyclopedicInfo.set_String(en, "ency"); s.GeneralNote.set_String(en, "gen"); s.GrammarNote.set_String(en, "gram"); s.PhonologyNote.set_String(en, "phon"); s.Restrictions.set_String(en, "srestr"); s.SemanticsNote.set_String(en, "sem"); s.SocioLinguisticsNote.set_String(en, "socio"); s.Source = TsStringUtils.MakeString("source", en); s.ScientificName = TsStringUtils.MakeString("sci", en); s.StatusRA = status;
                var sub = Create<ILexSenseFactory>().Create(); s.SensesOS.Add(sub); Names[sub.Guid] = "sub"; sub.Gloss.set_String(en, "sub"); 
                var note = Create<ILexExtendedNoteFactory>().Create(); s.ExtendedNoteOS.Add(note); note.Discussion.set_String(en, "extnote");
                var msa = Create<IMoStemMsaFactory>().Create(); e.MorphoSyntaxAnalysesOC.Add(msa); s.MorphoSyntaxAnalysisRA = msa;
                var pos = Create<IPartOfSpeechFactory>().Create(); lp.PartsOfSpeechOA.PossibilitiesOS.Add(pos); pos.Name.set_String(en, "pos"); msa.PartOfSpeechRA = pos;
                var cls = Create<IMoInflClassFactory>().Create(); pos.InflectionClassesOC.Add(cls); msa.InflectionClassRA = cls;
                lp.LexDbOA.ReferencesOA ??= Create<ICmPossibilityListFactory>().Create();
                foreach (var (kind, own, to) in new (LexRefTypeTags.MappingTypes, ICmObject, ICmObject)[] { (LexRefTypeTags.MappingTypes.kmtSensePair, s, LexSense("c1")), (LexRefTypeTags.MappingTypes.kmtEntryPair, e, LexEntry("C")) })
                {
                    var type = Create<ILexRefTypeFactory>().Create(); lp.LexDbOA.ReferencesOA.PossibilitiesOS.Add(type); type.MappingType = (int)kind;
                    var rel = Create<ILexReferenceFactory>().Create(); type.MembersOC.Add(rel); rel.TargetsRS.Add(own); rel.TargetsRS.Add(to);
                }
                var index = Create<IReversalIndexRepository>().FindOrCreateIndexForWs(en); var rev = Create<IReversalIndexEntryFactory>().Create(); index.EntriesOC.Add(rev); rev.SensesRS.Add(s);
                var word = Create<IWfiWordformFactory>().Create(TsStringUtils.MakeString("A" + Guid.NewGuid(), vern)); var an = Create<IWfiAnalysisFactory>().Create(); word.AnalysesOC.Add(an);
                var bundle = Create<IWfiMorphBundleFactory>().Create(); an.MorphBundlesOS.Add(bundle); bundle.MorphRA = e.LexemeFormOA; bundle.SenseRA = s; bundle.MsaRA = msa;
            }
        });
        if (how == "merge B first") FwData.Do(() => Customs(LexEntry("B"), "E", null));
        await Import();
        var before = Facts("A").Concat(Facts("B").Select(f => f)).ToArray();
        var changed = LexEntry("A").DateModified;

        if (how == "delete")
        {
            await Crdt.DeleteEntry(Id("A")); await Sync();
            await Crdt.Merges.GetEvenIfMerged<Entry>(Id("A"));
            return;
        }
        var combine = how == "merge, combine" ? new[] { ("a1", "b1") } : [];
        await MergeInLite("A", "B", combine);
        await Sync();
        await Crdt.Merges.UndoMergeEntries(Id("A"));
        await Sync();
        var after = Facts("A").Concat(Facts("B")).ToArray();
        var next = await Sync();
        await using var w = new StreamWriter($"/tmp/run/mr2-loss-{how.Replace(", ", "-").Replace(' ', '-')}.txt");
        await w.WriteLineAsync($"next sync {next}; before {before.Length} facts");
        var a = after.ToList(); foreach (var f in before) if (!a.Remove(f)) await w.WriteLineAsync("GONE  " + f);
        var b = before.ToList(); foreach (var f in after) if (!b.Remove(f)) await w.WriteLineAsync("NEW   " + f);
    }

    private void Customs(ICmObject o, string n, ICmObject? place)
    {
        var mdc = FwData.Cache.ServiceLocator.GetInstance<IFwMetaDataCacheManaged>();
        var d = FwData.Cache.DomainDataByFlid; var m = FwData.Cache.ServiceLocator.GetInstance<ISilDataAccessManaged>();
        int F(string name) => mdc.GetFieldId2(o.ClassID, name + n, true);
        d.SetInt(o.Hvo, F("num"), 4); m.SetGenDate(o.Hvo, F("date"), new GenDate(GenDate.PrecisionType.Exact, 1, 2, 1990, true));
        d.SetString(o.Hvo, F("text"), TsStringUtils.MakeString("ctext", FwData.Cache.DefaultAnalWs)); d.SetMultiStringAlt(o.Hvo, F("multi"), FwData.Cache.DefaultAnalWs, TsStringUtils.MakeString("cmulti", FwData.Cache.DefaultAnalWs));
        if (place is null) return;
        d.SetObjProp(o.Hvo, F("item"), place.Hvo); d.Replace(o.Hvo, F("list"), 0, 0, [place.Hvo], 1);
    }

    private IEnumerable<string> Facts(string entry)
    {
        var cache = FwData.Cache; var mdc = cache.ServiceLocator.GetInstance<IFwMetaDataCacheManaged>(); var d = cache.DomainDataByFlid; var m = cache.ServiceLocator.GetInstance<ISilDataAccessManaged>();
        return Of(LexEntry(entry), entry).ToArray();
        string L(int hvo) { var o = cache.ServiceLocator.GetObject(hvo); return o.ClassName + (Names.TryGetValue(o.Guid, out var n) ? ":" + n : ""); }
        IEnumerable<string> Of(ICmObject o, string path)
        {
            foreach (var r in o.ReferringObjects.Where(r => r.OwnerOfClass<ILexEntry>() != LexEntry(entry))) yield return $"{path} <- {r.ClassName}{(r is IWfiMorphBundle wb ? " " + (wb.MorphRA == o ? "form" : wb.SenseRA == o ? "sense" : "msa") : "")}";
            foreach (var f in mdc.GetFields(o.ClassID, true, (int)CellarPropertyTypeFilter.All).Where(f => !mdc.get_IsVirtual(f)))
            {
                var name = mdc.GetFieldName(f); if (name is "DateModified" or "HomographNumber") continue;
                var p = path + "." + name;
                switch ((CellarPropertyType)mdc.GetFieldType(f))
                {
                    case CellarPropertyType.Boolean: if (d.get_BooleanProp(o.Hvo, f)) yield return p; break;
                    case CellarPropertyType.Integer: if (d.get_IntProp(o.Hvo, f) != 0) yield return $"{p}={d.get_IntProp(o.Hvo, f)}"; break;
                    case CellarPropertyType.GenDate: if (!m.get_GenDateProp(o.Hvo, f).IsEmpty) yield return $"{p}={m.get_GenDateProp(o.Hvo, f)}"; break;
                    case CellarPropertyType.Time: yield return $"{p}={d.get_TimeProp(o.Hvo, f) / 100000000}"; break;
                    case CellarPropertyType.String: if (d.get_StringProp(o.Hvo, f) is { Length: > 0 } s) yield return $"{p}={s.Text}"; break;
                    case CellarPropertyType.MultiString: case CellarPropertyType.MultiUnicode:
                        var ms = d.get_MultiStringProp(o.Hvo, f); for (var i = 0; i < ms.StringCount; i++) if (ms.GetStringFromIndex(i, out _).Text is { Length: > 0 } t) yield return $"{p}={t}"; break;
                    case CellarPropertyType.ReferenceAtomic: if (d.get_ObjectProp(o.Hvo, f) is not 0 and var h) yield return $"{p}->{L(h)}"; break;
                    case CellarPropertyType.ReferenceCollection: case CellarPropertyType.ReferenceSequence:
                        for (var i = 0; i < d.get_VecSize(o.Hvo, f); i++) yield return $"{p}->{L(d.get_VecItem(o.Hvo, f, i))}"; break;
                    case CellarPropertyType.OwningAtomic: if (d.get_ObjectProp(o.Hvo, f) is not 0 and var ow) foreach (var x in Of(cache.ServiceLocator.GetObject(ow), p)) yield return x; break;
                    case CellarPropertyType.OwningCollection: case CellarPropertyType.OwningSequence:
                        for (var i = 0; i < d.get_VecSize(o.Hvo, f); i++) { var c = cache.ServiceLocator.GetObject(d.get_VecItem(o.Hvo, f, i)); yield return $"{p}[{L(c.Hvo)}]"; foreach (var x in Of(c, p + "/" + Names.GetValueOrDefault(c.Guid, ""))) yield return x; }
                        break;
                }
            }
        }
    }
}
