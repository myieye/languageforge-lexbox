using System.Text;
using FwDataMiniLcmBridge.Api;
using FwDataMiniLcmBridge.LcmUtils;
using FwDataMiniLcmBridge.Tests.Fixtures;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using MiniLcm;
using MiniLcm.Models;
using MiniLcm.SyncHelpers;
using SIL.LCModel;
using SIL.LCModel.Core.Text;
using SIL.LCModel.Infrastructure;
using Xunit.Abstractions;

namespace FwDataMiniLcmBridge.Tests;

public class Attack243(ITestOutputHelper output) : IDisposable
{
    static int Env(string n, int d) => int.TryParse(Environment.GetEnvironmentVariable(n), out var v) ? v : d;
    static readonly bool Odd = Env("ODD", 1) == 1;

    ServiceProvider services = null!;
    FwDataMiniLcmApi api = null!;
    LcmCache Cache => api.Cache;
    T Get<T>() => Cache.ServiceLocator.GetInstance<T>();
    Random r = null!;
    void Edit(Action a) => UndoableUnitOfWorkHelper.DoUsingNewOrCurrentUOW("t", "u", Cache.ActionHandlerAccessor, a);
    public void Dispose() => services?.Dispose();

    readonly List<IPartOfSpeech> pos = [];
    readonly List<ICmPossibility> restricts = [];
    readonly List<IMoStratum> strata = [];
    readonly List<IFsClosedFeature> feats = [];
    IFsComplexFeature complex = null!;

    void SetupGrammar()
    {
        var md = Cache.LangProject.MorphologicalDataOA;
        for (var i = 0; i < 2; i++) { var s = Get<IMoStratumFactory>().Create(); md.StrataOS.Add(s); strata.Add(s); }
        if (md.ProdRestrictOA is null) md.ProdRestrictOA = Get<ICmPossibilityListFactory>().Create();
        for (var i = 0; i < 2; i++) { var s = Get<ICmPossibilityFactory>().Create(); md.ProdRestrictOA.PossibilitiesOS.Add(s); restricts.Add(s); }
        if (Cache.LangProject.MsFeatureSystemOA is null) Cache.LangProject.MsFeatureSystemOA = Get<IFsFeatureSystemFactory>().Create();
        var fs = Cache.LangProject.MsFeatureSystemOA;
        for (var i = 0; i < 2; i++)
        {
            var f = Get<IFsClosedFeatureFactory>().Create(); fs.FeaturesOC.Add(f); feats.Add(f);
            for (var j = 0; j < 2; j++) f.ValuesOC.Add(Get<IFsSymFeatValFactory>().Create());
        }
        complex = Get<IFsComplexFeatureFactory>().Create(); fs.FeaturesOC.Add(complex);
        for (var i = 0; i < 2; i++)
        {
            var p = Get<IPartOfSpeechFactory>().Create();
            Cache.LangProject.PartsOfSpeechOA.PossibilitiesOS.Add(p);
            p.Name.set_String(Cache.DefaultAnalWs, "pos" + i);
            foreach (var f in feats) p.InflectableFeatsRC.Add(f);
            p.InflectableFeatsRC.Add(complex);
            for (var j = 0; j < 2; j++)
            {
                p.InflectionClassesOC.Add(Get<IMoInflClassFactory>().Create());
                p.AffixSlotsOC.Add(Get<IMoInflAffixSlotFactory>().Create());
                p.StemNamesOC.Add(Get<IMoStemNameFactory>().Create());
            }
            pos.Add(p);
        }
    }
    T Pick<T>(IEnumerable<T> l) { var a = l.ToArray(); return a[r.Next(a.Length)]; }
    T? Maybe<T>(IEnumerable<T> l, int n = 3) where T : class => r.Next(n) == 0 ? Pick(l) : null;
    void Fill(IFsFeatStruc fs, bool nest = true)
    {
        foreach (var f in feats.Where(_ => r.Next(2) == 0))
        {
            var v = Get<IFsClosedValueFactory>().Create(); fs.FeatureSpecsOC.Add(v); v.FeatureRA = f; v.ValueRA = Pick(f.ValuesOC);
        }
        if (nest && r.Next(2) == 0)
        {
            var c = Get<IFsComplexValueFactory>().Create(); fs.FeatureSpecsOC.Add(c); c.FeatureRA = complex;
            var inner = Get<IFsFeatStrucFactory>().Create(); c.ValueOA = inner; Fill(inner, false);
        }
    }
    IMoMorphSynAnalysis NewMsa(ILexEntry e)
    {
        IMoMorphSynAnalysis m;
        var p = r.Next(5) == 0 ? null : Pick(pos);
        switch (r.Next(6))
        {
            case 0:
                var i = Get<IMoInflAffMsaFactory>().Create(); m = i; e.MorphoSyntaxAnalysesOC.Add(i); i.PartOfSpeechRA = p;
                if (p != null) foreach (var s in p.AffixSlotsOC.Where(_ => r.Next(2) == 0)) i.SlotsRC.Add(s);
                if (r.Next(3) == 0) { i.InflFeatsOA = Get<IFsFeatStrucFactory>().Create(); Fill(i.InflFeatsOA); }
                if (r.Next(3) == 0) i.FromProdRestrictRC.Add(Pick(restricts));
                break;
            case 1:
                var d = Get<IMoDerivAffMsaFactory>().Create(); m = d; e.MorphoSyntaxAnalysesOC.Add(d); d.FromPartOfSpeechRA = p; var q = Pick(pos); d.ToPartOfSpeechRA = q;
                if (p != null) { d.FromInflectionClassRA = Maybe(p.InflectionClassesOC); d.FromStemNameRA = Maybe(p.StemNamesOC); }
                d.ToInflectionClassRA = Maybe(q.InflectionClassesOC); d.StratumRA = Maybe(strata);
                if (r.Next(3) == 0) { d.FromMsFeaturesOA = Get<IFsFeatStrucFactory>().Create(); Fill(d.FromMsFeaturesOA); }
                if (r.Next(3) == 0) { d.ToMsFeaturesOA = Get<IFsFeatStrucFactory>().Create(); Fill(d.ToMsFeaturesOA); }
                if (r.Next(3) == 0) d.FromProdRestrictRC.Add(Pick(restricts));
                if (r.Next(3) == 0) d.ToProdRestrictRC.Add(Pick(restricts));
                break;
            case 2:
                var u = Get<IMoUnclassifiedAffixMsaFactory>().Create(); m = u; e.MorphoSyntaxAnalysesOC.Add(u); u.PartOfSpeechRA = p;
                break;
            default:
                var t = Get<IMoStemMsaFactory>().Create(); m = t; e.MorphoSyntaxAnalysesOC.Add(t); t.PartOfSpeechRA = p;
                if (p != null) t.InflectionClassRA = Maybe(p.InflectionClassesOC);
                t.StratumRA = Maybe(strata);
                if (r.Next(4) == 0) { t.MsFeaturesOA = Get<IFsFeatStrucFactory>().Create(); Fill(t.MsFeaturesOA); }
                if (r.Next(4) == 0) t.ProdRestrictRC.Add(Pick(restricts));
                if (r.Next(4) == 0) t.FromPartsOfSpeechRC.Add(Pick(pos));
                if (p != null && r.Next(4) == 0) t.SlotsRC.Add(Pick(p.AffixSlotsOC));
                break;
        }
        if (r.Next(6) == 0) m.LiftResidue = "<lift-residue>x</lift-residue>";
        return m;
    }

    static string G(ICmObject? o) => o is null ? "-" : o.Guid.ToString()[..8];
    static string GS(IEnumerable<ICmObject> l) => "[" + string.Join(",", l.Select(G).Order()) + "]";
    static string F(IFsFeatStruc? f) => f is null || f.FeatureSpecsOC.Count == 0 ? "-" : "{" + string.Join(",", f.FeatureSpecsOC.Select(s => G(s.FeatureRA) + "=" + (s is IFsClosedValue c ? G(c.ValueRA) : F(((IFsComplexValue)s).ValueOA as IFsFeatStruc))).Order()) + "}";
    static string C(IMoMorphSynAnalysis? m) => m switch
    {
        null => "null",
        IMoStemMsa s => $"stem {G(s.PartOfSpeechRA)} {G(s.InflectionClassRA)} {G(s.StratumRA)} {F(s.MsFeaturesOA)} {GS(s.ProdRestrictRC)} {GS(s.FromPartsOfSpeechRC)} {GS(s.SlotsRC)} {s.LiftResidue}",
        IMoInflAffMsa i => $"infl {G(i.PartOfSpeechRA)} {GS(i.SlotsRC)} {F(i.InflFeatsOA)} {GS(i.FromProdRestrictRC)} {i.LiftResidue}",
        IMoDerivAffMsa d => $"deriv {G(d.FromPartOfSpeechRA)} {G(d.ToPartOfSpeechRA)} {G(d.FromInflectionClassRA)} {G(d.ToInflectionClassRA)} {G(d.FromStemNameRA)} {G(d.StratumRA)} {F(d.FromMsFeaturesOA)} {F(d.ToMsFeaturesOA)} {GS(d.FromProdRestrictRC)} {GS(d.ToProdRestrictRC)} {d.LiftResidue}",
        IMoUnclassifiedAffixMsa u => $"uncl {G(u.PartOfSpeechRA)} {u.LiftResidue}",
        _ => "?"
    };

    record W(Guid? Sense, string? Form, Guid? FormId, Guid? FormEntry, string Msa, Guid? MsaId, Guid? MsaEntry);
    record S(Guid Entry, string Msa, Guid? MsaId, Guid? MsaEntry);
    Dictionary<Guid, W> Words() => Get<IWfiMorphBundleRepository>().AllInstances().ToDictionary(b => b.Guid, b => new W(b.SenseRA?.Guid, b.MorphRA?.Form.VernacularDefaultWritingSystem.Text, b.MorphRA?.Guid, b.MorphRA?.Owner.Guid, C(b.MsaRA), b.MsaRA?.Guid, b.MsaRA?.Owner.Guid));
    Dictionary<Guid, S> SensesNow() => Get<ILexSenseRepository>().AllInstances().ToDictionary(s => s.Guid, s => new S(s.Entry.Guid, C(s.MorphoSyntaxAnalysisRA), s.MorphoSyntaxAnalysisRA?.Guid, s.MorphoSyntaxAnalysisRA?.Owner.Guid));
    string Dump()
    {
        var sb = new StringBuilder();
        void Sense(ILexSense s, string ind) { sb.Append($"{ind}s{G(s)} msa {G(s.MorphoSyntaxAnalysisRA)}\n"); foreach (var x in s.SensesOS) Sense(x, ind + " "); }
        foreach (var e in Get<ILexEntryRepository>().AllInstances().OrderBy(e => e.Guid))
        {
            sb.Append($"E{G(e)} lex {G(e.LexemeFormOA)} alt {string.Join(",", e.AlternateFormsOS.Select(a => G(a) + a.Form.VernacularDefaultWritingSystem.Text))}\n");
            foreach (var m in e.MorphoSyntaxAnalysesOC.OrderBy(m => m.Guid)) sb.Append($" m{G(m)} {C(m)}\n");
            foreach (var s in e.SensesOS) Sense(s, " ");
        }
        foreach (var (k, w) in Words().OrderBy(w => w.Key)) sb.Append($"w{k.ToString()[..8]} {w}\n");
        return sb.ToString();
    }
    List<string> problems = [];
    readonly SortedDictionary<string, (int N, string First)> tally = [];
    void Tally(string k, string d) => tally[k] = tally.TryGetValue(k, out var c) ? (c.N + 1, c.First) : (1, k == "right" ? "" : d);
    void Bad(string kind, string detail) => problems.Add(kind + (detail.Contains("+delete") ? "+delete" : "") + ": " + detail);
    void Integrity(string at)
    {
        foreach (var e in Get<ILexEntryRepository>().AllInstances())
        {
            foreach (var m in e.MorphoSyntaxAnalysesOC)
            {
                if (!m.IsValidObject) { Bad("INVALID", $"{at} msa in {G(e)}"); continue; }
                if (m.Owner != e) Bad("OWNER", at);
            }
            foreach (var s in e.AllSenses) if (!s.IsValidObject || s.Entry != e) Bad("INVALIDSENSE", at);
        }
        foreach (var m in Get<IMoMorphSynAnalysisRepository>().AllInstances())
            if (!m.IsValidObject || m.Owner is not ILexEntry o || !o.MorphoSyntaxAnalysesOC.Contains(m)) Bad("ORPHAN", at);
        foreach (var b in Get<IWfiMorphBundleRepository>().AllInstances())
            if (b.MsaRA is { IsValidObject: false } || b.SenseRA is { IsValidObject: false } || b.MorphRA is { IsValidObject: false }) Bad("BADREF", at);
        foreach (var s in Get<ILexSenseRepository>().AllInstances()) if (s.MorphoSyntaxAnalysisRA is { IsValidObject: false }) Bad("BADREF", at);
    }
    HashSet<Guid> Unused() => Get<IMoMorphSynAnalysisRepository>().AllInstances().Where(m => !m.ReferringObjects.Any()).Select(m => m.Guid).ToHashSet();
    int Dups() => Get<ILexEntryRepository>().AllInstances().Sum(e => e.MorphoSyntaxAnalysesOC.GroupBy(C).Sum(g => g.Count() - 1));

    void Compare(Dictionary<Guid, W> w0, Dictionary<Guid, S> s0, HashSet<Guid> unused0, HashSet<Guid> moved, HashSet<Guid> deleted, string at)
    {
        Integrity(at);
        var (w1, s1) = (Words(), SensesNow());
        foreach (var (id, a) in s0)
        {
            if (deleted.Contains(id)) continue;
            var b = s1[id];
            if (a.Msa != b.Msa) Bad("SENSEMSA" + (moved.Contains(id) ? "" : "-OTHER"), $"{at} s{id.ToString()[..8]} {a} -> {b}");
            if (moved.Contains(id) && b.MsaEntry is { } x && x != b.Entry) Bad("SENSEMSAELSEWHERE", at);
        }
        foreach (var (id, a) in w0)
        {
            var b = w1[id];
            if (a.Sense is { } ds && deleted.Contains(ds)) continue;
            var mine = a.Sense is { } s && moved.Contains(s);
            if (a.Sense != b.Sense) Bad("WORDSENSE" + (mine ? "" : "-OTHER"), $"{at} w{id} {a} -> {b}");
            if (a.Form != b.Form) Bad("WORDFORM" + (mine ? "" : "-OTHER"), $"{at} {a} -> {b}");
            var e0 = a.Sense is { } q ? s0[q].Entry : (Guid?)null;
            if (mine && a.FormEntry == e0 && a.FormEntry is not null) { if (b.FormEntry != s1[a.Sense!.Value].Entry) Bad("FORMENTRY", $"{at} {a} -> {b}"); }
            else if (a.FormId != b.FormId && !mine) Bad("FORMID-OTHER", $"{at} {a} -> {b}");
            var want = mine && s0[a.Sense!.Value].Msa != "null" ? s0[a.Sense.Value].Msa : a.Msa;
            if (want != b.Msa) Bad((b.Msa == "null" ? "WORDMSALOST" : "WORDMSACHANGED") + (mine ? "" : "-OTHER") + (a.Sense is null ? "-nosense" : s0[a.Sense.Value].MsaId == a.MsaId ? "-same" : "-differs") + (s0.Values.Any(q => q.MsaId == a.MsaId && q.Entry == a.MsaEntry) ? "-used" : s0.Values.Any(q => q.MsaId == a.MsaId) ? "-usedelsewhere" : "-unused"), $"{at} w{id.ToString()[..8]} sensemsa={(a.Sense is { } z ? s0[z].Msa : "nosense")} {a} -> {b}");
        }
        if (Unused().Except(unused0).Any()) Bad("UNUSEDMSA", at);
    }

    async Task Build()
    {
        Edit(SetupGrammar);
        var forms = new[] { "a", "b", "b", "c" };
        var entries = new List<ILexEntry>();
        foreach (var f in forms)
        {
            var e = await api.CreateEntry(new Entry { LexemeForm = { { "en", f } }, Senses = [.. Enumerable.Range(0, 1 + r.Next(5)).Select(i => new Sense { Id = Guid.NewGuid(), Gloss = { { "en", f + i } } })] });
            entries.Add(Get<ILexEntryRepository>().GetObject(e.Id));
        }
        Edit(() =>
        {
            foreach (var e in entries)
            {
                if (r.Next(2) == 0) { var a = Get<IMoStemAllomorphFactory>().Create(); e.AlternateFormsOS.Add(a); a.Form.VernacularDefaultWritingSystem = TsStringUtils.MakeString(Pick(["x", "y", "a"]), Cache.DefaultVernWs); }
                foreach (var s in e.SensesOS.ToArray())
                {
                    var o = e.AllSenses.Where(t => t != s && !s.AllSenses.Contains(t)).ToArray();
                    if (o.Length > 0 && r.Next(2) == 0) Pick(o).SensesOS.Add(s);
                }
            }
            foreach (var e in entries) foreach (var s in e.AllSenses)
            {
                switch (r.Next(4))
                {
                    case 0: break;
                    case 1 when e.MorphoSyntaxAnalysesOC.Count > 0: s.MorphoSyntaxAnalysisRA = Pick(e.MorphoSyntaxAnalysesOC); break;
                    case 2 when r.Next(2) == 0 && entries.Any(x => x.MorphoSyntaxAnalysesOC.Count > 0): s.MorphoSyntaxAnalysisRA = Pick(entries.SelectMany(x => x.MorphoSyntaxAnalysesOC)); break;
                    default: s.MorphoSyntaxAnalysisRA = NewMsa(e); break;
                }
            }
            if (Odd) foreach (var e in entries.Where(_ => r.Next(3) == 0)) NewMsa(e);
            foreach (var e in entries) foreach (var s in e.AllSenses) for (var n = r.Next(3); n >= 0; n--)
            {
                var form = r.Next(4) == 0 ? Pick(entries.SelectMany(x => x.AllAllomorphs)) : Pick(e.AllAllomorphs);
                var odd = Odd && r.Next(4) == 0;
                var msa = odd && e.MorphoSyntaxAnalysesOC.Count > 0 ? Pick(e.MorphoSyntaxAnalysesOC) : s.MorphoSyntaxAnalysisRA;
                Word(form, odd && r.Next(2) == 0 ? null : s, msa);
            }
        });
    }
    void Word(IMoForm? form, ILexSense? sense, IMoMorphSynAnalysis? msa)
    {
        var w = Get<IWfiWordformFactory>().Create(TsStringUtils.MakeString("w" + r.Next(), Cache.DefaultVernWs));
        var a = Get<IWfiAnalysisFactory>().Create(); w.AnalysesOC.Add(a);
        var b = Get<IWfiMorphBundleFactory>().Create(); a.MorphBundlesOS.Add(b);
        b.MorphRA = form; b.SenseRA = sense; b.MsaRA = msa;
    }

    FwDataMiniLcmApi Open(bool disk, int seed)
    {
        services = new ServiceCollection().AddTestFwDataBridge(!disk).BuildServiceProvider();
        var cfg = services.GetRequiredService<IOptions<FwDataBridgeConfig>>().Value;
        project = new FwDataProject($"attack_{seed}_{Guid.NewGuid()}", cfg.ProjectsFolder);
        Directory.CreateDirectory(cfg.ProjectsFolder);
        var c = services.GetRequiredService<IProjectLoader>().NewProject(project, "en", "en");
        if (disk) c.Dispose();
        return services.GetRequiredService<FwDataFactory>().GetFwDataMiniLcmApi(project, false);
    }
    FwDataProject project = null!;

    [Fact]
    public async Task Moves()
    {
        var disk = Env("DISK", 0) == 1;
        var counts = new SortedDictionary<string, (int N, string First)>();
        for (var seed = Env("FROM", 1); seed < Env("FROM", 1) + Env("SEEDS", 20); seed++)
        {
            r = new Random(seed); problems = []; pos.Clear(); restricts.Clear(); strata.Clear(); feats.Clear();
            string log = "";
            try
            {
                api = Open(disk, seed);
                await Build();
                var d0 = Dups();
                for (var i = 0; i < Env("STEPS", 25) && problems.Count == 0; i++)
                {
                    var (w0, s0, u0) = (Words(), SensesNow(), Unused());
                    var before = Dump();
                    var ents = Get<ILexEntryRepository>().AllInstances().OrderBy(e => e.LexemeFormOA.Form.VernacularDefaultWritingSystem.Text).ThenBy(e => e.Guid).ToArray();
                    var at = $"seed {seed} step {i}";
                    if (r.Next(3) > 0)
                    {
                        var s = Pick(ents.SelectMany(e => e.AllSenses)); var t = Pick(ents.Where(e => e != s.Entry));
                        var to = t.AllSenses; var k = r.Next(to.Count + 1);
                        log = $"{at} move s{G(s)} to E{G(t)} at {k}";
                        await api.MoveSense(t.Guid, s.Guid, new BetweenPosition(k > 0 ? to[k - 1].Guid : null, k < to.Count ? to[k].Guid : null), MoveKind.Reparent);
                        if (t.AllSenses.IndexOf(s) != k) Bad("ORDER", at);
                        Compare(w0, s0, u0, [s.Guid], [], at);
                        if (Env("UNDO", 0) == 1 && r.Next(3) == 0)
                        {
                            var ah = Cache.ActionHandlerAccessor;
                            var after = Dump();
                            if (!ah.CanUndo()) Bad("CANTUNDO", at);
                            else
                            {
                                try { ah.Undo(); } catch (KeyNotFoundException e) { var g = System.Text.RegularExpressions.Regex.Match(e.Message, "[0-9a-f]{8}").Value; Bad("UNDOTHROW-" + (after.Contains(" m" + g) ? "MSA" : "FORM"), $"{at} key {g} in before {before.Contains(g)} after {after.Contains(g)}\n{log}\n{before}AFTER\n{after}"); break; }
                                if (Dump() != before) Bad("UNDO", at + "\n" + Dump());
                                Integrity(at + " undo");
                                ah.Redo(); if (Dump() != after) Bad("REDO", at + "\n" + Dump());
                                Integrity(at + " redo");
                            }
                        }
                    }
                    else
                    {
                        var b4 = new List<Entry>(); foreach (var e in ents) b4.Add((await api.GetEntry(e.Guid))!);
                        var af = b4.Select(e => e.Copy()).ToList();
                        var moved = new HashSet<Guid>(); var deleted = new HashSet<Guid>();
                        for (var n = 1 + r.Next(4); n > 0; n--)
                        {
                            var src = af.Where(e => e.Senses.Count > 0).ToArray(); if (src.Length == 0) break;
                            var f = Pick(src); var s = Pick(f.Senses); var t = Pick(af.Where(e => e != f));
                            f.Senses.Remove(s); t.Senses.Insert(r.Next(t.Senses.Count + 1), s); s.EntryId = t.Id;
                            if (b4.First(e => e.Senses.Any(x => x.Id == s.Id)).Id != t.Id) moved.Add(s.Id); else moved.Remove(s.Id);
                        }
                        if (af.Count > 3 && r.Next(4) == 0)
                        {
                            var x = Pick(af.Where(e => e.Senses.Count == af.Min(y => y.Senses.Count))); af.Remove(x);
                            if (r.Next(2) == 0) foreach (var s in x.Senses.ToArray()) { af[0].Senses.Add(s); s.EntryId = af[0].Id; if (b4.First(e => e.Senses.Any(y => y.Id == s.Id)).Id != af[0].Id) moved.Add(s.Id); else moved.Remove(s.Id); }
                            else foreach (var s in x.Senses) deleted.Add(s.Id);
                            at += " +delete E" + x.Id.ToString()[..8];
                        }
                        log = $"{at} sync moved {string.Join(",", moved.Select(m => m.ToString()[..8]))} deleted {deleted.Count}";
                        var below = Get<ILexSenseRepository>().AllInstances().ToDictionary(q => q.Guid, q => q.AllSenses.Select(x => x.Guid).ToHashSet());
                        await EntrySync.SyncFull([.. b4], [.. af], api);
                        var gone = b4.Select(e => e.Id).Except(af.Select(e => e.Id)).ToHashSet();
                        // words that use something of a deleted entry: LibLCM must clear that
                        foreach (var (id, w) in w0.ToArray()) if (gone.Count > 0 && (w.FormEntry is { } fe && gone.Contains(fe) || w.MsaEntry is { } me && gone.Contains(me)) && !(w.Sense is { } ws && moved.Contains(ws) && s0[ws].Msa != "null" && w.FormEntry == s0[ws].Entry)) w0.Remove(id);
                        foreach (var id in w0.Where(w => w.Value.Sense is { } q && deleted.Contains(q)).Select(w => w.Key).ToArray()) w0.Remove(id);
                        Compare(w0, s0, u0, moved, deleted, at);
                        var now = new List<Entry>(); foreach (var e in af) now.Add((await api.GetEntry(e.Id))!);
                        for (var j = 0; j < af.Count; j++) if (!now[j].Senses.Select(s => s.Id).SequenceEqual(af[j].Senses.Select(s => s.Id))) if (moved.Count > 0) Bad("SYNCORDER", at + "\nwant " + string.Join(",", af[j].Senses.Select(s => s.Id.ToString()[..8])) + "\n got " + string.Join(",", now[j].Senses.Select(s => s.Id.ToString()[..8])));
                        if (Env("CLASSIFY", 0) == 1)
                        {
                            // why is the order not the wanted one?
                            for (var j = 0; j < af.Count; j++)
                            {
                                var want = af[j].Senses.Select(s => s.Id).ToList();
                                if (now[j].Senses.Select(s => s.Id).SequenceEqual(want)) { Tally("right", at); continue; }
                                var torn = Get<ILexEntryRepository>().GetObject(af[j].Id).AllSenses
                                    .Where(s => { var l = s.AllSenses.Select(x => x.Guid).ToHashSet(); return want.Skip(want.IndexOf(s.Guid)).Take(l.Count).Count(l.Contains) != l.Count; }).ToArray();
                                var keptNesting = torn.All(s => s.AllSenses.Any(x => x != s && below[s.Guid].Contains(x.Guid)));
                                var reordered = !b4.First(e => e.Id == af[j].Id).Senses.Select(q => q.Id).Where(want.Contains).SequenceEqual(want.Where(q => b4.First(e => e.Id == af[j].Id).Senses.Any(z => z.Id == q)));
                                Tally(torn.Length == 0 ? "WRONG, tree allows it" : (keptNesting ? "wrong, tree kept" : "WRONG, tree new") + (reordered ? ", reordered within entry" : ", NOT REORDERED") + (torn.Any(s => s.AllSenses.Any(x => want.IndexOf(x.Guid) < want.IndexOf(s.Guid))) ? ", above parent" : ", others between"), at + "\n" + log + "\nwant " + string.Join(",", want.Select(q => q.ToString()[..8])) + "\nBEFORE\n" + before + "AFTER\n" + Dump());
                            }
                            problems.Clear();
                            continue;
                        }
                        var stable = Dump();
                        // not possible in LibLCM: a sense listed before the parent it stays under
                        if (Get<ILexSenseRepository>().AllInstances().Any(x => x.Owner is ILexSense y && af.Any(e => e.Senses.FindIndex(q => q.Id == x.Guid) is var ix && ix >= 0 && e.Senses.FindIndex(q => q.Id == y.Guid) > ix))) { problems.RemoveAll(q => q.StartsWith("SYNCORDER")); continue; }
                        foreach (var e in af) e.HomographNumber = now.First(n => n.Id == e.Id).HomographNumber;
                        if (await EntrySync.SyncFull([.. now], [.. af], api) is var ch && ch != 0 || Dump() != stable) if (moved.Count > 0) Bad("SECONDSYNC", at + " changes " + ch + " samedump " + (Dump() == stable));
                    }
                    if (problems.Count > 0) log += "\nBEFORE\n" + before + "AFTER\n" + Dump();
                }
                if (problems.Count == 0 && Dups() > d0 + 2) Bad("DUPS", $"seed {seed} {d0} -> {Dups()}\n{Dump()}");
                if (disk)
                {
                    var want = Dump(); api.Save();
                    await services.GetRequiredService<FwDataFactory>().CloseProjectAsync(project);
                    api = services.GetRequiredService<FwDataFactory>().GetFwDataMiniLcmApi(project, false);
                    if (Dump() != want) Bad("REOPEN", $"seed {seed}"); Integrity("reopen");
                }
            }
            catch (Exception e) { Bad("THROW " + e.GetType().Name, log + "\n" + e); }
            foreach (var g in problems.GroupBy(p => p.Split(':')[0]))
                counts[g.Key] = counts.TryGetValue(g.Key, out var c) ? (c.N + 1, c.First) : (1, g.First() + "\n" + log);
            services.Dispose();
            if (disk && Directory.Exists(project.ProjectFolder)) Directory.Delete(project.ProjectFolder, true);
        }
        foreach (var (k, v) in counts) output.WriteLine($"## {k} in {v.N} seeds. First: {v.First}\n");
        foreach (var (k, v) in tally) output.WriteLine($"@@ {k}: {v.N}. First: {v.First}\n");
        counts.Keys.Should().BeEmpty();
    }

    [Fact]
    public async Task DiskDelete()
    {
        api = Open(true, 0);
        var a = await api.CreateEntry(new Entry { LexemeForm = { { "en", "a" } }, Senses = [new Sense { Id = Guid.NewGuid() }] });
        var b = await api.CreateEntry(new Entry { LexemeForm = { { "en", "b" } }, Senses = [new Sense { Id = Guid.NewGuid() }] });
        var ea = api.EntriesRepository.GetObject(a.Id); var eb = api.EntriesRepository.GetObject(b.Id);
        Edit(() => { var m = Get<IMoStemMsaFactory>().Create(); ea.MorphoSyntaxAnalysesOC.Add(m); eb.SensesOS[0].MorphoSyntaxAnalysisRA = m; });
        await api.DeleteSense(b.Id, b.Senses[0].Id);
        try { api.Save(); output.WriteLine("SAVED"); } catch (Exception e) { output.WriteLine("SAVE " + e.GetType().Name + " " + e.Message); }
        try { await services.GetRequiredService<FwDataFactory>().CloseProjectAsync(project); } catch (Exception e) { output.WriteLine("CLOSE " + e.GetType().Name + " " + e.Message); }
        var x = File.ReadAllText(project.FilePath); var k = x.IndexOf("class=\"LexEntry\" guid=\"" + a.Id); output.WriteLine(k < 0 ? "entry not in file" : x.Substring(k, x.IndexOf("</rt>", k) - k)); output.WriteLine("msa objects in file: " + (x.Contains("class=\"MoStemMsa\"")));
        try { api = services.GetRequiredService<FwDataFactory>().GetFwDataMiniLcmApi(project, false); output.WriteLine("reopened msas " + api.EntriesRepository.GetObject(a.Id).MorphoSyntaxAnalysesOC.Count); } catch (Exception e) { output.WriteLine("REOPEN " + e); }
    }
}
