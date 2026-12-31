// About thirty words with everything FieldWorks can hold on them, also what FW Lite doesn't show, so that damage elsewhere can be seen.
using SIL.LCModel;
using SIL.LCModel.Core.Cellar;
using SIL.LCModel.Core.KernelInterfaces;
using SIL.LCModel.Core.Text;
using SIL.LCModel.Core.WritingSystems;
using SIL.LCModel.DomainServices;
using SIL.LCModel.Infrastructure;

/// <summary>Writing systems: TRYOUT_VERN=seh,ar,seh-Zxxx-x-audio</summary>
public static class Seed29
{
    static readonly string[] Words =
    [
        "nyumba:house:بيت", "mbuzi:goat:عنزة", "moto:fire:نار", "maji:water:ماء", "mwana:child:طفل", "nyama:meat:لحم", "dzuwa:sun:شمس", "mwezi:moon:قمر",
        "njira:path:طريق", "nkhuku:chicken:دجاجة", "samaki:fish:سمك", "mti:tree:شجرة", "jiwe:stone:حجر", "kisu:knife:سكين", "mvua:rain:مطر", "upepo:wind:ريح",
        "nyota:star:نجمة", "mlima:mountain:جبل", "mto:river:نهر", "mkono:hand:يد", "mguu:leg:ساق", "jicho:eye:عين", "sikio:ear:أذن", "chakula:food:طعام",
        "nyumbani:at home:", "mbuzimaji:sea cow:", "nyumbazi:house (variant):", "mbuzi:homonym goat:", "majimoto:hot spring:", "mto kubwa:big river:",
    ];

    public static void Seed(LcmCache c, string root)
    {
        var sl = c.ServiceLocator;
        T F<T>() where T : class => sl.GetInstance<T>();
        var (en, seh) = (c.DefaultAnalWs, c.DefaultVernWs);
        int Ws(string t) => c.WritingSystemFactory.GetWsFromStr(t);
        var (fr, ar, aud) = (Ws("fr"), Ws("ar"), Ws("seh-Zxxx-x-audio"));
        ITsString S(string t, int ws) => TsStringUtils.MakeString(t, ws);
        var dir = c.LangProject.LinkedFilesRootDir;
        foreach (var d in new[] { "Pictures", "AudioVisual" }) Directory.CreateDirectory(Path.Combine(dir, d));
        void Media(string from, string to) => File.Copy(Path.Combine(root, "media", from), Path.Combine(dir, to), true);
        Media("photo.png", "Pictures/photo.png"); Media("photo.png", "Pictures/unused.png");
        foreach (var w in new[] { "nyumba", "moto", "pron", "mfano" }) Media("tone.wav", $"AudioVisual/{w}.wav");

        ICmPossibilityList List(string name)
        {
            var l = F<ICmPossibilityListFactory>().CreateUnowned(name, en); l.IsSorted = true;
            foreach (var x in new[] { "one", "two", "three" }) { var p = F<ICmPossibilityFactory>().Create(); l.PossibilitiesOS.Add(p); p.Name.set_String(en, S($"{name} {x}", en)); }
            return l;
        }
        var list = List("Certainty");
        void Field(int cls, string label, CellarPropertyType type, int ws, Guid? root = null)
        { var f = new FieldDescription(c) { Class = cls, Name = label, Userlabel = label, HelpString = "", Type = type, WsSelector = ws }; if (root is { } r) { f.ListRootId = r; f.DstCls = CmPossibilityTags.kClassId; } f.UpdateCustomField(); }
        Field(LexEntryTags.kClassId, "Elder", CellarPropertyType.String, WritingSystemServices.kwsAnal);
        Field(LexEntryTags.kClassId, "Spoken by", CellarPropertyType.MultiUnicode, WritingSystemServices.kwsVerns);
        Field(LexEntryTags.kClassId, "Count", CellarPropertyType.Integer, 0);
        Field(LexEntryTags.kClassId, "Collected", CellarPropertyType.GenDate, 0);
        Field(LexEntryTags.kClassId, "Sure", CellarPropertyType.ReferenceAtomic, 0, list.Guid);
        Field(LexSenseTags.kClassId, "Usage tips", CellarPropertyType.MultiUnicode, WritingSystemServices.kwsAnals);
        Field(LexSenseTags.kClassId, "Doubts", CellarPropertyType.ReferenceCollection, 0, list.Guid);
        Field(LexExampleSentenceTags.kClassId, "Checked by", CellarPropertyType.String, WritingSystemServices.kwsAnal);
        Field(MoFormTags.kClassId, "Heard in", CellarPropertyType.String, WritingSystemServices.kwsAnal);
        var mdc = (IFwMetaDataCacheManaged)c.MetaDataCacheAccessor; var da = c.DomainDataByFlid;
        int Flid(int cls, string n) => mdc.GetFieldId2(cls, n, true);

        ITsString Rich(string t, int ws)
        {
            var b = TsStringUtils.MakeStrBldr();
            void Add(string x, int w, Action<ITsPropsBldr>? f = null) { var p = TsStringUtils.MakePropsBldr(); p.SetIntPropValues((int)FwTextPropType.ktptWs, 0, w); f?.Invoke(p); b.Replace(b.Length, b.Length, x, p.GetTextProps()); }
            Add(t + ", ", ws); Add("bold", ws, p => p.SetIntPropValues((int)FwTextPropType.ktptBold, 0, 1)); Add(" et français ", fr);
            Add("بيت", ar); Add(" emphasized", ws, p => p.SetStrPropValue((int)FwTextPropType.ktptNamedStyle, "Emphasized Text")); Add("\u2028second line", ws);
            return b.GetString();
        }
        var stem = F<IMoMorphTypeRepository>().GetObject(MoMorphTypeTags.kguidMorphStem);
        var suffix = F<IMoMorphTypeRepository>().GetObject(MoMorphTypeTags.kguidMorphSuffix);
        var pos = c.LangProject.PartsOfSpeechOA.PossibilitiesOS.OfType<IPartOfSpeech>().ToList();
        foreach (var x in new[] { "Kin term", "Place word" }) { var p = F<IPartOfSpeechFactory>().Create(); c.LangProject.PartsOfSpeechOA.PossibilitiesOS.Add(p); p.Name.set_String(en, S(x, en)); p.Abbreviation.set_String(en, S(x[..2], en)); pos.Add(p); }
        var doms = c.LangProject.SemanticDomainListOA.PossibilitiesOS.OfType<ICmSemanticDomain>().ToList();
        var env = F<IPhEnvironmentFactory>().Create(); c.LangProject.PhonologicalDataOA.EnvironmentsOS.Add(env); env.StringRepresentation = S("/ _ a", en); env.Name.set_String(en, S("before a", en));
        var index = F<IReversalIndexRepository>().FindOrCreateIndexForWs(en);

        var entries = new List<ILexEntry>();
        for (var i = 0; i < Words.Length; i++)
        {
            var w = Words[i].Split(':');
            var e = F<ILexEntryFactory>().Create(stem, S(w[0], seh), w[1], new SandboxGenericMSA { MsaType = MsaType.kStem, MainPOS = pos.Count > 0 && i % 4 != 3 ? pos[i % pos.Count] : null });
            entries.Add(e);
            if (w[2] != "") e.LexemeFormOA.Form.set_String(ar, S(w[2], ar));
            var s = e.SensesOS[0];
            s.Gloss.set_String(fr, S(w[1] + " (fr)", fr));
            s.Definition.set_String(en, i % 5 == 0 ? Rich("definition " + w[1], en) : S("definition " + w[1], en));
            if (i % 2 == 0) { e.Comment.set_String(en, i % 4 == 0 ? Rich("note " + i, en) : S("note " + i, en)); da.SetString(e.Hvo, Flid(LexEntryTags.kClassId, "Elder"), S("elder " + i, en)); }
            if (i % 3 == 0) { da.SetInt(e.Hvo, Flid(LexEntryTags.kClassId, "Count"), i + 1); da.SetObjProp(e.Hvo, Flid(LexEntryTags.kClassId, "Sure"), list.PossibilitiesOS[i / 3 % 3].Hvo); }
            if (i % 6 == 0) { da.SetMultiStringAlt(e.Hvo, Flid(LexEntryTags.kClassId, "Spoken by"), ar, S("قال " + i, ar)); e.LiteralMeaning.set_String(en, S("literally " + i, en)); e.Restrictions.set_String(en, S("restricted " + i, en)); e.Bibliography.set_String(en, S("bib " + i, en)); }
            if (i % 7 == 0) { e.CitationForm.set_String(seh, S(w[0] + "!", seh)); if (w[2] != "") e.CitationForm.set_String(ar, S(w[2] + "!", ar)); }
            da.SetMultiStringAlt(s.Hvo, Flid(LexSenseTags.kClassId, "Usage tips"), en, S("tip " + i, en));
            if (i % 4 == 1) da.Replace(s.Hvo, Flid(LexSenseTags.kClassId, "Doubts"), 0, 0, [list.PossibilitiesOS[0].Hvo, list.PossibilitiesOS[2].Hvo], 2);
            s.GrammarNote.set_String(en, S("grammar " + i, en)); s.AnthroNote.set_String(en, S("anthro " + i, en)); s.ScientificName = S("Latinus " + i, en);
            if (doms.Count > 0) { s.SemanticDomainsRC.Add(doms[i % doms.Count]); var d = doms[i % doms.Count]; if (d.SubPossibilitiesOS.Count > 0) s.SemanticDomainsRC.Add((ICmSemanticDomain)d.SubPossibilitiesOS[0]); }
            for (var k = 0; k < i % 3; k++)
            {
                var ex = F<ILexExampleSentenceFactory>().Create(Guid.NewGuid(), s);
                ex.Example.set_String(seh, k == 0 ? S($"mfano {i}.{k}", seh) : Rich($"mfano {i}.{k}", seh)); ex.Example.set_String(ar, S($"مثال {i}.", ar));
                if (k == 1) ex.Example.set_String(aud, S("mfano.wav", aud));
                ex.Reference = S($"ref {i}.{k}", en); da.SetString(ex.Hvo, Flid(LexExampleSentenceTags.kClassId, "Checked by"), S("checker " + i, en));
                foreach (var kind in new[] { CmPossibilityTags.kguidTranFreeTranslation, CmPossibilityTags.kguidTranLiteralTranslation })
                { var tr = F<ICmTranslationFactory>().Create(ex, F<ICmPossibilityRepository>().GetObject(kind)); tr.Translation.set_String(en, S($"translation {i}.{k}", en)); tr.Translation.set_String(fr, S($"traduction {i}.{k}", fr)); }
            }
            index.FindOrCreateReversalEntry(w[1] + ":rev").SensesRS.Add(s);
            if (i < 4)
            {
                var pr = F<ILexPronunciationFactory>().Create(); e.PronunciationsOS.Add(pr); pr.Form.set_String(seh, S("pron " + w[0], seh));
                var m = F<ICmMediaFactory>().Create(); pr.MediaFilesOS.Add(m); m.MediaFileRA = DomainObjectServices.FindOrCreateFile(DomainObjectServices.FindOrCreateFolder(c, LangProjectTags.kflidMedia, CmFolderTags.LocalMedia), Path.Combine(dir, "AudioVisual", "pron.wav"));
                var et = F<ILexEtymologyFactory>().Create(); e.EtymologyOS.Add(et); et.Form.set_String(seh, S("*" + w[0], seh)); et.Gloss.set_String(en, S("old " + w[1], en));
            }
        }
        ILexEntry E(string f, int n = 0) => entries.Where(x => x.LexemeFormOA.Form.get_String(seh).Text == f).ElementAt(n);
        E("nyumba").CitationForm.set_String(aud, S("nyumba.wav", aud)); E("moto").LexemeFormOA.Form.set_String(aud, S("moto.wav", aud));

        ILexSense Sense(ICmObject owner, string gloss)
        {
            var s = F<ILexSenseFactory>().Create(); if (owner is ILexEntry e) e.SensesOS.Add(s); else ((ILexSense)owner).SensesOS.Add(s);
            s.Gloss.set_String(en, S(gloss, en)); s.Definition.set_String(en, S("def " + gloss, en));
            var x = F<ILexExampleSentenceFactory>().Create(Guid.NewGuid(), s); x.Example.set_String(seh, S("mfano wa " + gloss, seh)); return s;
        }
        foreach (var w in new[] { "nyumba", "mwana", "mto", "mkono", "chakula" })
        {
            var e = E(w); var second = Sense(e, w + " second"); Sense(e, w + " third");
            var a = Sense(e.SensesOS[0], w + " 1.1"); Sense(e.SensesOS[0], w + " 1.2"); Sense(a, w + " 1.1.1"); Sense(second, w + " 2.1");
        }
        foreach (var w in new[] { "nyumba", "mbuzi", "mti", "mkono" })
        for (var k = 0; k < 2; k++)
        {
            var p = F<ICmPictureFactory>().Create(); E(w).SensesOS[0].PicturesOS.Add(p);
            p.UpdatePicture(Path.Combine(dir, "Pictures", "photo.png"), S($"caption {w} {k}", seh), "Local Pictures", seh); p.Caption.set_String(ar, S("صورة", ar)); p.ScaleFactor = 77; p.Description.set_String(en, S("description " + w, en));
        }
        foreach (var w in new[] { "nyumba", "mbuzi", "mto", "jiwe" })
        for (var k = 0; k < 3; k++)
        {
            IMoForm a = k < 2 ? F<IMoStemAllomorphFactory>().Create() : F<IMoAffixAllomorphFactory>().Create();
            E(w).AlternateFormsOS.Add(a); a.Form.set_String(seh, S($"{w}{k}", seh)); a.MorphTypeRA = k < 2 ? stem : suffix; a.IsAbstract = k == 1;
            if (a is IMoStemAllomorph sa) sa.PhoneEnvRC.Add(env); da.SetString(a.Hvo, Flid(MoFormTags.kClassId, "Heard in"), S("heard " + k, en));
        }
        var db = c.LangProject.LexDbOA;
        ILexEntryRef Ref(ILexEntry e, int kind, params ICmObject[] to)
        {
            var r = F<ILexEntryRefFactory>().Create(); e.EntryRefsOS.Add(r); r.RefType = kind; foreach (var t in to) r.ComponentLexemesRS.Add(t);
            if (kind == LexEntryRefTags.krtVariant) r.VariantEntryTypesRS.Add((ILexEntryType)db.VariantEntryTypesOA.PossibilitiesOS[0]);
            else { r.ComplexEntryTypesRS.Add((ILexEntryType)db.ComplexEntryTypesOA.PossibilitiesOS[0]); r.PrimaryLexemesRS.Add(to[0]); r.ShowComplexFormsInRS.Add(to[0]); }
            r.Summary.set_String(en, S("comment on the link", en)); return r;
        }
        Ref(E("nyumbazi"), LexEntryRefTags.krtVariant, E("nyumba")); Ref(E("nkhuku"), LexEntryRefTags.krtVariant, E("samaki").SensesOS[0]);
        Ref(E("nyumbani"), LexEntryRefTags.krtComplexForm, E("nyumba").SensesOS[0]); Ref(E("mbuzimaji"), LexEntryRefTags.krtComplexForm, E("mbuzi"), E("maji"));
        Ref(E("majimoto"), LexEntryRefTags.krtComplexForm, E("maji"), E("moto")); Ref(E("mto kubwa"), LexEntryRefTags.krtComplexForm, E("mto").SensesOS[1], E("mto"));
        if (db.ReferencesOA is null) db.ReferencesOA = F<ICmPossibilityListFactory>().Create();
        ILexRefType RefType(string n, LexRefTypeTags.MappingTypes m, params ICmObject[] to)
        { var t = F<ILexRefTypeFactory>().Create(); db.ReferencesOA.PossibilitiesOS.Add(t); t.Name.set_String(en, S(n, en)); t.MappingType = (int)m; var r = F<ILexReferenceFactory>().Create(); t.MembersOC.Add(r); foreach (var x in to) r.TargetsRS.Add(x); return t; }
        RefType("Synonyms 29", LexRefTypeTags.MappingTypes.kmtSenseCollection, E("mto").SensesOS[0], E("maji").SensesOS[0], E("mvua").SensesOS[0]);
        RefType("Antonym 29", LexRefTypeTags.MappingTypes.kmtEntryOrSensePair, E("dzuwa"), E("mwezi").SensesOS[0]);
        db.PublicationTypesOA.PossibilitiesOS.Add(F<ICmPossibilityFactory>().Create()); var pub = db.PublicationTypesOA.PossibilitiesOS.Last(); pub.Name.set_String(en, S("School dictionary", en));
        foreach (var w in new[] { "moto", "kisu", "nyama" }) E(w).DoNotPublishInRC.Add(pub);
        // A text that uses three words, one of them by an allomorph
        var text = F<ITextFactory>().Create(); text.Name.set_String(en, S("Story", en)); var st = F<IStTextFactory>().Create(); text.ContentsOA = st;
        var para = st.AddNewTextPara(null); para.Contents = S("nyumba mto0 maji.", seh);
        var seg = para.SegmentsOS.FirstOrDefault();
        if (seg is null) { seg = F<ISegmentFactory>().Create(); para.SegmentsOS.Add(seg); }
        foreach (var (w, form, sense) in new[] { ("nyumba", (IMoForm)E("nyumba").LexemeFormOA, E("nyumba").SensesOS[0].SensesOS[0]), ("mto0", E("mto").AlternateFormsOS[0], E("mto").SensesOS[1]), ("maji", E("maji").LexemeFormOA, E("maji").SensesOS[0]) })
        {
            var wf = F<IWfiWordformFactory>().Create(S(w, seh)); var an = F<IWfiAnalysisFactory>().Create(); wf.AnalysesOC.Add(an);
            var mb = F<IWfiMorphBundleFactory>().Create(); an.MorphBundlesOS.Add(mb); mb.MorphRA = form; mb.SenseRA = sense; mb.MsaRA = sense.MorphoSyntaxAnalysisRA;
            var gl = F<IWfiGlossFactory>().Create(); an.MeaningsOC.Add(gl); gl.Form.set_String(en, S("gloss of " + w, en)); c.LangProject.DefaultUserAgent.SetEvaluation(an, Opinions.approves);
        }
        Console.WriteLine($"{entries.Count} entries, {pos.Count} parts of speech, {doms.Count} domains");
    }

    /// <summary>What a FieldWorks user does to lists, fields and writing systems</summary>
    public static void Op(LcmCache c, string[] a)
    {
        var (en, seh) = (c.DefaultAnalWs, c.DefaultVernWs); var sl = c.ServiceLocator;
        ILexEntry E(string f) => sl.GetInstance<ILexEntryRepository>().AllInstances().First(e => e.LexemeFormOA?.Form.get_String(seh).Text == f);
        FieldDescription Field(string n) => FieldDescription.FieldDescriptors(c).First(f => f.IsCustomField && f.Userlabel == n);
        ICmPossibility In(ICmPossibilityList l, string n) => l.ReallyReallyAllPossibilities.First(p => p.Name.get_String(en).Text == n);
        var ws = sl.WritingSystems; var pos = c.LangProject.PartsOfSpeechOA;
        switch (a[0])
        {
            case "delfield": { var f = Field(a[1]); f.MarkForDeletion = true; f.UpdateCustomField(); break; }
            case "renamefield": { var f = Field(a[1]); f.Userlabel = a[2]; f.UpdateCustomField(); break; }
            case "addfield": { var f = new FieldDescription(c) { Class = LexSenseTags.kClassId, Name = a[1], Userlabel = a[1], HelpString = "", Type = CellarPropertyType.MultiUnicode, WsSelector = WritingSystemServices.kwsAnals }; f.UpdateCustomField(); break; }
            case "delpos": { pos.PossibilitiesOS.Remove(In(pos, a[1])); break; }
            case "mergepos": { var t = (IPartOfSpeech)In(pos, a[2]); t.MergeObject((IPartOfSpeech)In(pos, a[1])); break; }
            case "renamepos": In(pos, a[1]).Name.set_String(en, TsStringUtils.MakeString(a[2], en)); break;
            case "deldomain": { var l = c.LangProject.SemanticDomainListOA; var d = l.ReallyReallyAllPossibilities.Cast<ICmSemanticDomain>().First(x => x.Abbreviation.get_String(en).Text == a[1]); d.Delete(); break; }
            case "delpub": c.LangProject.LexDbOA.PublicationTypesOA.PossibilitiesOS.Remove(In(c.LangProject.LexDbOA.PublicationTypesOA, a[1])); break;
            case "hidews": { var w = ws.AllWritingSystems.First(x => x.Id == a[1]); ws.CurrentVernacularWritingSystems.Remove(w); ws.CurrentAnalysisWritingSystems.Remove(w); break; }
            case "showws": { var w = ws.AllWritingSystems.First(x => x.Id == a[1]); if (ws.VernacularWritingSystems.Contains(w)) ws.CurrentVernacularWritingSystems.Add(w); else ws.CurrentAnalysisWritingSystems.Add(w); break; }
            case "addws": { sl.WritingSystemManager.GetOrSet(a[1], out var w); ws.AddToCurrentAnalysisWritingSystems(w); break; }
            case "delws": { var w = ws.AllWritingSystems.First(x => x.Id == a[1]); WritingSystemServices.DeleteWritingSystem(c, w); break; }
            case "firstws": { var w = ws.AllWritingSystems.First(x => x.Id == a[1]); var l = ws.VernacularWritingSystems.Contains(w) ? ws.CurrentVernacularWritingSystems : ws.CurrentAnalysisWritingSystems; l.Remove(w); l.Insert(0, w); break; }
            case "swapform": { var e = E(a[1]); var old = e.LexemeFormOA; var n = e.AlternateFormsOS[0]; e.LexemeFormOA = n; e.AlternateFormsOS.Add(old); break; }
            case "delallo": E(a[1]).AlternateFormsOS.RemoveAt(0); break;
            case "gloss": E(a[1]).SensesOS[0].Gloss.set_String(c.WritingSystemFactory.GetWsFromStr(a[2]), TsStringUtils.MakeString(a[3], c.WritingSystemFactory.GetWsFromStr(a[2]))); break;
            case "dump": foreach (var e in sl.GetInstance<ILexEntryRepository>().AllInstances()) Console.WriteLine(e.LexemeFormOA?.Form.get_String(seh).Text + " " + string.Join(",", e.SensesOS.Select(s => s.MorphoSyntaxAnalysisRA?.InterlinearName))); break;
            default: throw new ArgumentException(a[0]);
        }
    }
}
