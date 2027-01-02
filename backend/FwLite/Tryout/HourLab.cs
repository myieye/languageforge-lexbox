// A large made-up dictionary for an hour of work on two devices, and its contents as lines to compare
using System.Text.Encodings.Web;
using System.Text.Json;
using FwDataMiniLcmBridge;
using FwLiteProjectSync;
using LcmCrdt;
using LcmCrdt.Changes.Comments;
using Microsoft.Extensions.DependencyInjection;
using MiniLcm;
using MiniLcm.Models;
using SIL.Harmony;
using SIL.Harmony.Changes;
using SIL.Harmony.Core;
using SIL.LCModel;
using SIL.LCModel.Core.KernelInterfaces;
using SIL.LCModel.Core.Text;
using SIL.LCModel.DomainServices;
using SIL.LCModel.Infrastructure;

public static class HourLab
{
    static readonly string[] On = ["b", "ch", "d", "f", "g", "k", "kh", "l", "m", "mb", "n", "nd", "ng", "ny", "p", "s", "sh", "t", "ts", "w", "z", "mw", "é"], Vo = ["a", "e", "i", "o", "u"];
    static readonly string[] Adj = "small big old new red white black dry wet long short soft hard sweet bitter young wild tame broken empty full heavy light clean dirty warm cold deep flat round".Split(' ');
    static readonly string[] Nouns = "house river tree stone fire water road field goat bird fish snake basket pot knife rope song story child woman man elder hand foot eye ear cloud rain wind sun moon star hill cave leaf root seed fruit flour bread milk honey salt drum mat door wall roof bed stool boat net spear axe hoe cloth thread needle ring bead market village king war peace dream fear joy anger hunger thirst sleep illness wound medicine poison shadow smoke ash mud sand dust dew frost egg feather horn tail bone skin blood heart belly back neck tooth tongue lip hair nail".Split(' ');
    static readonly string[] Verbs = "cut carry wash cook plant dig sell buy give take throw catch tie open close break mend sing dance walk run jump swim climb fall wait call answer ask teach learn count".Split(' ');
    static Random _r = new(41);
    static string Pick(string[] a) => a[_r.Next(a.Length)];
    static string Word() => string.Concat(Enumerable.Range(0, _r.Next(2, 5)).Select(_ => Pick(On) + Pick(Vo)));
    static string Gloss() => _r.Next(4) switch { 0 => Pick(Verbs), 1 => Pick(Adj) + " " + Pick(Nouns), 2 => Pick(Verbs) + " the " + Pick(Nouns), _ => Pick(Nouns) };

    public static void Words(LcmCache c, string root, int count)
    {
        var sl = c.ServiceLocator; T F<T>() where T : class => sl.GetInstance<T>();
        var (en, seh) = (c.DefaultAnalWs, c.DefaultVernWs); int Ws(string t) => c.WritingSystemFactory.GetWsFromStr(t); var (fr, aud) = (Ws("fr"), Ws("seh-Zxxx-x-audio"));
        ITsString S(string t, int ws) => TsStringUtils.MakeString(t, ws);
        var dir = c.LangProject.LinkedFilesRootDir; var mdc = (IFwMetaDataCacheManaged)c.MetaDataCacheAccessor; var da = c.DomainDataByFlid;
        var elder = mdc.GetFieldId2(LexEntryTags.kClassId, "Elder", true); var tips = mdc.GetFieldId2(LexSenseTags.kClassId, "Usage tips", true);
        var photos = Directory.GetFiles(Path.Combine(root, "media", "photos"));
        for (var i = 0; i < 60; i++) File.Copy(photos[i % photos.Length], Path.Combine(dir, "Pictures", $"p{i}.jpg"));
        for (var i = 0; i < 200; i++) File.Copy(Path.Combine(root, "media", "tone.wav"), Path.Combine(dir, "AudioVisual", $"w{i}.wav"));
        var stem = F<IMoMorphTypeRepository>().GetObject(MoMorphTypeTags.kguidMorphStem);
        var pos = c.LangProject.PartsOfSpeechOA.ReallyReallyAllPossibilities.OfType<IPartOfSpeech>().ToArray(); var doms = c.LangProject.SemanticDomainListOA.ReallyReallyAllPossibilities.OfType<ICmSemanticDomain>().ToArray();
        var index = F<IReversalIndexRepository>().FindOrCreateIndexForWs(en); var reversals = new Dictionary<string, IReversalIndexEntry>();
        var all = new List<ILexEntry>();
        for (var i = 0; i < count; i++)
        {
            var w = Word(); var g = Gloss(); var kind = pos[_r.Next(pos.Length)];
            var e = F<ILexEntryFactory>().Create(stem, S(w, seh), g, new SandboxGenericMSA { MsaType = MsaType.kStem, MainPOS = _r.Next(4) == 0 ? null : kind }); all.Add(e);
            if (_r.Next(8) == 0) e.CitationForm.set_String(seh, S(w + "ka", seh));
            if (_r.Next(5) == 0) e.Comment.set_String(en, S($"heard near the {Pick(Nouns)}, ask about {Gloss()}", en));
            if (_r.Next(3) == 0) da.SetString(e.Hvo, elder, S("elder " + Word(), en));
            if (i % 15 == 0) e.LexemeFormOA.Form.set_String(aud, S($"w{i / 15 % 200}.wav", aud));
            for (var k = 0; k < (_r.Next(10) switch { < 6 => 1, < 9 => 2, _ => 4 }); k++)
            {
                var s = k == 0 ? e.SensesOS[0] : F<ILexSenseFactory>().Create(); if (k > 0) { e.SensesOS.Add(s); s.Gloss.set_String(en, S(Gloss(), en)); }
                if (_r.Next(12) == 0) s.Gloss.set_String(en, S("", en));
                if (_r.Next(2) == 0) s.Gloss.set_String(fr, S(s.Gloss.get_String(en).Text + " (fr)", fr));
                if (_r.Next(3) == 0) s.Definition.set_String(en, S($"a {Pick(Adj)} {Pick(Nouns)} that people {Pick(Verbs)} with a {Pick(Nouns)}", en));
                if (_r.Next(3) == 0) da.SetMultiStringAlt(s.Hvo, tips, en, S($"only said to a {Pick(Nouns)}", en));
                if (_r.Next(2) == 0) s.SemanticDomainsRC.Add(doms[_r.Next(doms.Length)]);
                for (var x = _r.Next(3); x > 0; x--)
                {
                    var ex = F<ILexExampleSentenceFactory>().Create(Guid.NewGuid(), s); ex.Example.set_String(seh, S($"{w} {Word()} {Word()} {Word()}.", seh));
                    var tr = F<ICmTranslationFactory>().Create(ex, F<ICmPossibilityRepository>().GetObject(CmPossibilityTags.kguidTranFreeTranslation)); tr.Translation.set_String(en, S($"They {Pick(Verbs)} the {Pick(Adj)} {Pick(Nouns)}.", en));
                }
                if (_r.Next(5) == 0 && s.Gloss.get_String(en).Text is { Length: > 0 } t) { if (!reversals.TryGetValue(t, out var rev)) reversals[t] = rev = index.FindOrCreateReversalEntry(t); rev.SensesRS.Add(s); }
                if (i % 100 == 0 && k == 0) { var p = F<ICmPictureFactory>().Create(); s.PicturesOS.Add(p); p.UpdatePicture(Path.Combine(dir, "Pictures", $"p{i / 100 % 60}.jpg"), S("picha " + w, seh), "Local Pictures", seh); }
            }
            if (i > 100 && i % 12 == 0)
            {
                var r = F<ILexEntryRefFactory>().Create(); e.EntryRefsOS.Add(r); var to = all[_r.Next(i - 1)]; var variant = i % 24 == 0;
                r.RefType = variant ? LexEntryRefTags.krtVariant : LexEntryRefTags.krtComplexForm; r.ComponentLexemesRS.Add(to);
                if (variant) r.VariantEntryTypesRS.Add((ILexEntryType)c.LangProject.LexDbOA.VariantEntryTypesOA.PossibilitiesOS[0]);
                else { r.ComplexEntryTypesRS.Add((ILexEntryType)c.LangProject.LexDbOA.ComplexEntryTypesOA.PossibilitiesOS[0]); r.PrimaryLexemesRS.Add(to); r.ShowComplexFormsInRS.Add(to); }
            }
        }
        Console.WriteLine($"{count} more entries, {reversals.Count} reversal entries");
    }

    private static readonly JsonSerializerOptions Json = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
    private static string Line(string kind, object id, object o) => $"{kind}\t{id}\t{JsonSerializer.Serialize(o, Json)}";

    private static async Task Write(string file, IMiniLcmApi api, CrdtMiniLcmApi? crdt)
    {
        await using var w = new StreamWriter(file + ".new");
        await foreach (var e in api.GetAllEntries()) await w.WriteLineAsync(Line("entry", e.Id, e));
        await foreach (var r in api.GetReversalEntries()) await w.WriteLineAsync(Line("reversal", r.Id, r));
        await foreach (var p in api.GetPartsOfSpeech()) await w.WriteLineAsync(Line("pos", p.Id, p));
        await foreach (var p in api.GetSemanticDomains()) await w.WriteLineAsync(Line("domain", p.Id, p));
        await foreach (var p in api.GetCustomFieldDefinitions()) await w.WriteLineAsync(Line("field", p.Id, p));
        if (crdt is not null) foreach (var t in await crdt.Threads()) await w.WriteLineAsync(Line("thread", t.Id, t));
        w.Close(); File.Move(file + ".new", file, true);
    }

    public static async Task Run(string name, string[] a, World w)
    {
        var watch = System.Diagnostics.Stopwatch.StartNew();
        switch (a[0])
        {
            case "sync": { var r = await w.SyncServer(); Console.WriteLine($"sync {r.Crdt}/{r.FwData}"); break; }
            case "lines": await w.Lite(a[1], api => Write(a[2], api, api)); break; // device file
            case "fwlines": await w.Read(api => Write(a[1], api, null)); break; // file
            case "replaylines": await w.Replayed(a[1], f => w.Lite("replay", api => Write(a[2], api, api))); break; // device file
            case "history": await w.Lite("srv", History); break;
            default: throw new ArgumentException(a[0]);
        }
        Console.WriteLine($"{a[0]} {watch.ElapsedMilliseconds} ms, peak {File.ReadLines("/proc/self/status").First(l => l.StartsWith("VmHWM"))[6..].Trim()}");
    }

    private static async Task<int> History(CrdtMiniLcmApi api, IServiceProvider s)
    {
        var model = s.GetRequiredService<DataModel>(); var all = await api.GetAllEntries().ToListAsync(); var now = DateTimeOffset.UtcNow.AddDays(-20);
        var people = Enumerable.Range(1, 5).Select(i => (Id: new Guid(i, 0, 0, new byte[8]), Name: new[] { "Asha", "Baraka", "Chausiku", "Daudi", "Eshe" }[i - 1])).ToArray();
        for (var i = 0; i < 3000; i++)
        {
            var p = people[_r.Next(5)]; var e = all[_r.Next(all.Count)]; var meta = new CommitMetadata { AuthorName = p.Name, AuthorId = p.Id.ToString() };
            await s.GetRequiredService<CurrentProjectService>().UpdateLastUser(p.Name, p.Id.ToString());
            if (i % 3 == 0 || e.Senses.Count == 0) { var t = new CommentThread { Id = Guid.NewGuid(), SubjectType = SubjectType.Entry, SubjectId = e.Id, AuthorName = p.Name, AuthorId = p.Id.ToString(), Status = i % 2 == 0 ? ThreadStatus.Open : ThreadStatus.Closed }; await api.CreateCommentThread(t, new UserComment { Id = Guid.NewGuid(), Text = $"Is this the same as {Word()}? I heard it for {Gloss()}." }); }
            else { var x = e.Senses[0]; await api.UpdateSense(e.Id, x.Id, new UpdateObjectInput<Sense>().Set(y => y.Gloss["en"], Gloss())); }
        }
        return 0;
    }
}
