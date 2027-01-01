// Throwaway harness: the real sync service, without a server. Local only, never committed.
using System.Text.Json;
using FwDataMiniLcmBridge;
using FwDataMiniLcmBridge.Api;
using FwDataMiniLcmBridge.LcmUtils;
using FwDataMiniLcmBridge.Media;
using FwLiteProjectSync;
using LcmCrdt;
using LcmCrdt.MediaServer;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using MiniLcm;
using MiniLcm.Media;
using MiniLcm.Models;
using MiniLcm.Project;
using SIL.Harmony;
using SIL.LCModel;
using SIL.LCModel.Core.Cellar;
using SIL.LCModel.Core.KernelInterfaces;
using SIL.LCModel.Core.Text;
using SIL.LCModel.DomainServices;
using SIL.LCModel.Infrastructure;

var root = Environment.GetEnvironmentVariable("TRYOUT_ROOT")!;
string FwDir() => Environment.GetEnvironmentVariable("TRYOUT_FW") ?? Path.Combine(root, "fwsync");
ServiceProvider Services(string crdtDir)
{
    var s = new ServiceCollection();
    s.AddLogging(b => b.AddConsole().SetMinimumLevel(LogLevel.Error));
    s.AddMemoryCache();
    s.AddSingleton<Microsoft.Extensions.Configuration.IConfiguration>(new Microsoft.Extensions.Configuration.ConfigurationBuilder().Build());
    s.AddSingleton<IHostApplicationLifetime, NoLifetime>();
    s.AddFwDataBridge();
    s.AddLcmCrdtClient();
    s.AddFwLiteProjectSync();
    s.Configure<FwLiteProjectSyncConfig>(c => c.RepeatFieldWorksMergesInCrdt = Environment.GetEnvironmentVariable("TRYOUT_REPEAT_MERGES") == "1");
    s.AddScoped<IServerHttpClientProvider, NoServer>();
    s.AddSingleton<TableMedia>();
    s.AddSingleton<IMediaAdapter>(p => p.GetRequiredService<TableMedia>());
    s.Configure<FwDataBridgeConfig>(c => { c.ProjectsFolder = FwDir(); c.TemplatesFolder = Path.Combine(root, "templates"); });
    s.AddSingleton<TimeProvider>(new Huge.Clock());
    s.Configure<LcmCrdtConfig>(c => c.ProjectPath = crdtDir);
    return s.BuildServiceProvider();
}
var json = new JsonSerializerOptions { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
Directory.CreateDirectory(Path.Combine(root, "templates"));

switch (args[0])
{
    case "sync": await Sync(args[1], args[2], args[3]); break;            // crdtDir code fwName
    case "round": // crdtDir code fwName outDir: two syncs, both sides as json, and a full replay of a copy
        await Sync(args[1], args[2], args[3]); await Sync(args[1], args[2], args[3]);
        await DumpCrdt(args[1], args[2], Path.Combine(args[4], "crdt.json")); await DumpFw(args[3], Path.Combine(args[4], "fw.json"));
        await Replay(args[1], args[2], Path.Combine(args[4], "replay")); await DumpCrdt(Path.Combine(args[4], "replay"), args[2], Path.Combine(args[4], "replay.json"));
        break;
    case "replay": await Replay(args[1], args[2], args[3]); break;
    case "crdtsync": await CrdtSync(args[1], args[2], args[3], args[4]); break; // dirA codeA dirB codeB
    case "dump-crdt": await DumpCrdt(args[1], args[2], args[3]); break;
    case "dump-fw": await DumpFw(args[1], args[2]); break;
    case "seed": Seed(args[1]); break;
    case "seedhuge": WithCache(args[1], c => Seed29.Seed(c, root), create: true); WithCache(args[1], c => Huge.Seed(c, root, int.Parse(args[2]))); break;
    case "fwbulk": WithCache(args[1], c => Huge.FieldWorks(c, int.Parse(args[2]), int.Parse(args[3]))); break; // code seed count
    case "history": await History(args[1], args[2], args[3], int.Parse(args[4]), int.Parse(args[5]), double.Parse(args[6]), double.Parse(args[7])); break; // crdtDir code person seed count, from how many days ago, to

    case "seed29": WithCache(args[1], c => Seed29.Seed(c, root), create: true); break;
    case "hour-seed": WithCache(args[1], c => { Seed29.Seed(c, root); HourLab.Words(c, root, int.Parse(args[2])); }, create: true); break;
    case "hour": await HourLab.Run(args[1], args[2..], new World(root, args[1], Services)); break; // world step
    case "seed-links": Seed(args[1]); WithCache(args[1], World.LabSeed); break;
    case "http": await Http(args[1], args[2], args[3]); break;       // crdtDir code url
    case "join": await Join(args[1], args[2], args[3]); break;       // new dir, dir of the server, code
    case "serve": await LabServer.Serve(args[1], args[2]); break;    // url, Postgres
    case "seedempty": WithCache(args[1], _ => { }, create: true); break;
    case "seedbig": SeedBig(args[1], int.Parse(args[2])); break;
    case "bulk": await Bulk(args[1], args[2], int.Parse(args[3])); break;
    case "fwedit": FwEdit(args[1], args[2], args[3..]); break;
    case "lab": await Scenarios.Run(args[1..], root, Services, () => Seed("lab")); break;
    case "linguist": // linguist keep|all <first seed> <count>
        for (var i = 0; i < int.Parse(args[3]); i++) { var seed = int.Parse(args[2]) + i; await new LinguistLab(new World(root, "L" + seed, Services), seed, args[1] == "keep").Run(() => Seed("lab")); }
        break;
    case "world": await WorldCli.Run(args[1], args[2], args[3..], new World(root, args[1], Services), () => Seed("lab")); break;
    default: throw new ArgumentException(args[0]);
}

async Task Sync(string crdtDir, string code, string fwName)
{
    if (Environment.GetEnvironmentVariable("TRYOUT_DAYS_AGO") is { } ago) Huge.Clock.Now = DateTimeOffset.UtcNow.AddDays(-double.Parse(ago));
    await using var sp = Services(crdtDir);
    await using var scope = sp.CreateAsyncScope();
    var s = scope.ServiceProvider;
    var fwProject = new FwDataProject(fwName, FwDir());
    var factory = s.GetRequiredService<FwDataFactory>();
    var fw = factory.GetFwDataMiniLcmApi(fwProject, false);
    var projects = s.GetRequiredService<CrdtProjectsService>();
    var project = projects.GetProject(code) ?? await projects.CreateProject(new(code, code, FwProjectId: fw.ProjectId));
    var crdt = (CrdtMiniLcmApi)await s.OpenCrdtProject(project);
    var media = s.GetRequiredService<TableMedia>();
    media.Scan(fw.Cache);
    await media.WithHarmony(s.GetRequiredService<LcmMediaService>(), fw.Cache);
    var snaps = s.GetRequiredService<ProjectSnapshotService>();
    var snapshot = await snaps.GetProjectSnapshot(fwProject);
    var sync = s.GetRequiredService<CrdtFwdataProjectSyncService>();
    var result = snapshot is null ? await sync.Import(crdt, fw) : await sync.Sync(crdt, fw, snapshot);
    await snaps.RegenerateProjectSnapshot(crdt, fwProject, false);
    media.Save(fw.Cache);
    fw.Dispose();
    await factory.CloseSavedProjectAsync(fwProject);
    Console.WriteLine($"{(snapshot is null ? "IMPORT" : "SYNC")} crdt={result.CrdtChanges} fwdata={result.FwdataChanges}");
}

async Task Http(string dir, string code, string url)
{
    await using var sp = Services(dir); await using var scope = sp.CreateAsyncScope(); var s = scope.ServiceProvider;
    await s.OpenCrdtProject(sp.GetRequiredService<CrdtProjectsService>().GetProject(code)!);
    using var client = new HttpClient { BaseAddress = new Uri(url) };
    var remote = await s.GetRequiredService<LcmCrdt.RemoteSync.CrdtHttpSyncService>().CreateProjectSyncable(await s.GetRequiredService<CurrentProjectService>().GetProjectData(), client);
    var r = await s.GetRequiredService<DataModel>().SyncWith(remote);
    Console.WriteLine($"HTTP got={r.MissingFromLocal.Length} sent={r.MissingFromRemote.Length} synced={r.IsSynced}");
}
async Task Join(string dir, string from, string code)
{
    Guid id; 
    { await using var sp0 = Services(from); await using var sc = sp0.CreateAsyncScope(); await sc.ServiceProvider.OpenCrdtProject(sp0.GetRequiredService<CrdtProjectsService>().GetProject(code)!); var d = await sc.ServiceProvider.GetRequiredService<CurrentProjectService>().GetProjectData(); id = d.Id; }
    Directory.CreateDirectory(dir);
    await using var sp = Services(dir);
    await sp.GetRequiredService<CrdtProjectsService>().CreateProject(new(code, code, Id: id, Role: Enum.Parse<UserProjectRole>(Environment.GetEnvironmentVariable("JOIN_ROLE") ?? "Manager")));
    Console.WriteLine("joined " + id);
}

async Task CrdtSync(string dirA, string codeA, string dirB, string codeB)
{
    await using var spA = Services(dirA); await using var spB = Services(dirB);
    await using var a = spA.CreateAsyncScope(); await using var b = spB.CreateAsyncScope();
    await a.ServiceProvider.OpenCrdtProject(spA.GetRequiredService<CrdtProjectsService>().GetProject(codeA)!);
    await b.ServiceProvider.OpenCrdtProject(spB.GetRequiredService<CrdtProjectsService>().GetProject(codeB)!);
    var r = await a.ServiceProvider.GetRequiredService<DataModel>().SyncWith(b.ServiceProvider.GetRequiredService<DataModel>());
    Console.WriteLine($"CRDTSYNC toA={r.MissingFromLocal.Length} toB={r.MissingFromRemote.Length}");
}

async Task Replay(string dir, string code, string outDir)
{
    if (Directory.Exists(outDir)) Directory.Delete(outDir, true);
    Directory.CreateDirectory(outDir);
    using (var from = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={Path.Combine(dir, code + ".sqlite")}")) { from.Open(); using var to = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={Path.Combine(outDir, code + ".sqlite")}"); to.Open(); from.BackupDatabase(to); }
    Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
    await using var sp = Services(outDir); await using var scope = sp.CreateAsyncScope();
    await scope.ServiceProvider.OpenCrdtProject(sp.GetRequiredService<CrdtProjectsService>().GetProject(code)!);
    await scope.ServiceProvider.GetRequiredService<DataModel>().RegenerateSnapshots();
}

async Task History(string dir, string code, string person, int seed, int count, double from, double to)
{
    await using var sp = Services(dir); await using var scope = sp.CreateAsyncScope();
    var api = (CrdtMiniLcmApi)await scope.ServiceProvider.OpenCrdtProject(sp.GetRequiredService<CrdtProjectsService>().GetProject(code)!);
    await scope.ServiceProvider.GetRequiredService<CurrentProjectService>().UpdateLastUser("User " + person, person);
    var start = DateTimeOffset.UtcNow;
    await Huge.History(api, seed, count, i => Huge.Clock.Now = start.AddDays(-from + (from - to) * i / count));
}

async Task DumpCrdt(string dir, string code, string file)
{
    await using var sp = Services(dir); await using var scope = sp.CreateAsyncScope();
    var api = (CrdtMiniLcmApi)await scope.ServiceProvider.OpenCrdtProject(sp.GetRequiredService<CrdtProjectsService>().GetProject(code)!);
    await File.WriteAllTextAsync(file, JsonSerializer.Serialize(await api.TakeProjectSnapshot(), json));
}

async Task DumpFw(string name, string file)
{
    System.Diagnostics.Trace.Listeners.Clear(); // links from FieldWorks have no id, and asking for it asserts
    await using var sp = Services(Path.Combine(root, "none"));
    using var api = sp.GetRequiredService<FwDataFactory>().GetFwDataMiniLcmApi(new(name, FwDir()), false);
    sp.GetRequiredService<TableMedia>().Scan(api.Cache);
    await File.WriteAllTextAsync(file, JsonSerializer.Serialize(await api.TakeProjectSnapshot(), json));
}

void WithCache(string name, Action<LcmCache> act, bool create = false)
{
    using var sp = Services(Path.Combine(root, "none"));
    var loader = sp.GetRequiredService<IProjectLoader>();
    var p = new FwDataProject(name, FwDir());
    Directory.CreateDirectory(FwDir());
    using var cache = create ? loader.NewProject(p, ["en", "fr"], (Environment.GetEnvironmentVariable("TRYOUT_VERN") ?? "seh,seh-Zxxx-x-audio").Split(',')) : loader.LoadCache(p);
    NonUndoableUnitOfWorkHelper.Do(cache.ActionHandlerAccessor, () => act(cache));
    cache.ActionHandlerAccessor.Commit();
}

ILexEntry NewEntry(LcmCache c, string form, string gloss, string? def = null)
{
    var vern = c.DefaultVernWs; var en = c.DefaultAnalWs;
    var stem = c.ServiceLocator.GetInstance<IMoMorphTypeRepository>().GetObject(MoMorphTypeTags.kguidMorphStem);
    var e = c.ServiceLocator.GetInstance<ILexEntryFactory>().Create(stem, TsStringUtils.MakeString(form, vern), gloss, new SandboxGenericMSA { MsaType = MsaType.kStem });
    if (def is not null) e.SensesOS[0].Definition.set_String(en, TsStringUtils.MakeString(def, en));
    return e;
}

void Seed(string name) => WithCache(name, c =>
{
    var en = c.DefaultAnalWs; var fr = c.WritingSystemFactory.GetWsFromStr("fr"); var seh = c.DefaultVernWs; var aud = c.WritingSystemFactory.GetWsFromStr(Environment.GetEnvironmentVariable("TRYOUT_VERN")?.Split(',')[^1] ?? "seh-Zxxx-x-audio");
    ITsString T(string t, int ws) => TsStringUtils.MakeString(t, ws);
    var dir = c.LangProject.LinkedFilesRootDir;
    Directory.CreateDirectory(Path.Combine(dir, "Pictures")); Directory.CreateDirectory(Path.Combine(dir, "AudioVisual"));
    File.Copy(Path.Combine(root, "media", "photo.png"), Path.Combine(dir, "Pictures", "photo.png"), true);
    File.Copy(Path.Combine(root, "media", "tone.wav"), Path.Combine(dir, "AudioVisual", "nyumba.wav"), true);
    FieldDescription Field(int cls, string label, CellarPropertyType type, int ws)
    { var f = new FieldDescription(c) { Class = cls, Name = label, Userlabel = label, HelpString = "", Type = type, WsSelector = ws }; f.UpdateCustomField(); return f; }
    Field(LexEntryTags.kClassId, "Elder", CellarPropertyType.String, WritingSystemServices.kwsAnal);
    Field(LexSenseTags.kClassId, "Usage tips", CellarPropertyType.MultiUnicode, WritingSystemServices.kwsAnals);
    Field(LexExampleSentenceTags.kClassId, "Checked by", CellarPropertyType.String, WritingSystemServices.kwsAnal);
    Field(LexEntryTags.kClassId, "Count", CellarPropertyType.Integer, 0);
    var mdc = (IFwMetaDataCacheManaged)c.MetaDataCacheAccessor; var da = c.DomainDataByFlid;
    var words = new (string, string, string)[] { ("nyumba", "house", "a building to live in"), ("mbuzi", "goat", "a small farm animal"), ("moto", "fire", "what burns"), ("maji", "water", "what one drinks"), ("mwana", "child", "a young person"), ("nyama", "meat", "food from an animal"), ("dzuwa", "sun", "the star by day"), ("mwezi", "moon", "light by night"), ("njira", "path", "a way to walk"), ("nkhuku", "chicken", "a bird that is kept") };
    var entries = words.Select(w => NewEntry(c, w.Item1, w.Item2, w.Item3)).ToArray();
    var n = 0;
    foreach (var e in entries)
    {
        n++;
        var s = e.SensesOS[0];
        s.Gloss.set_String(fr, T($"{words[n - 1].Item2} (fr)", fr));
        e.Comment.set_String(en, T($"note {n}", en));
        da.SetString(e.Hvo, mdc.GetFieldId2(LexEntryTags.kClassId, "Elder", true), T($"elder {n}", en));
        da.SetInt(e.Hvo, mdc.GetFieldId2(LexEntryTags.kClassId, "Count", true), n);
        da.SetMultiStringAlt(s.Hvo, mdc.GetFieldId2(LexSenseTags.kClassId, "Usage tips", true), en, T($"tip {n}", en));
        s.GrammarNote.set_String(en, T($"grammar note {n}", en));
        var ex = c.ServiceLocator.GetInstance<ILexExampleSentenceFactory>().Create(Guid.NewGuid(), s);
        ex.Example.set_String(seh, T($"mfano {n}", seh));
        da.SetString(ex.Hvo, mdc.GetFieldId2(LexExampleSentenceTags.kClassId, "Checked by", true), T($"checker {n}", en));
        var tr = c.ServiceLocator.GetInstance<ICmTranslationFactory>().Create(ex, c.ServiceLocator.GetInstance<ICmPossibilityRepository>().GetObject(CmPossibilityTags.kguidTranFreeTranslation));
        tr.Translation.set_String(en, T($"example {n}", en));
        ex.Reference = T($"ref {n}", en);
    }
    entries[0].CitationForm.set_String(aud, T("nyumba.wav", aud));
    foreach (var i in new[] { 0, 1 })
    {
        var pic = c.ServiceLocator.GetInstance<ICmPictureFactory>().Create();
        entries[i].SensesOS[0].PicturesOS.Add(pic);
        pic.UpdatePicture(Path.Combine(dir, "Pictures", "photo.png"), T($"caption {i}", seh), "Local Pictures", seh);
        pic.ScaleFactor = 77;
        pic.Description.set_String(en, T($"picture description {i}", en));
    }
}, create: true);

void SeedBig(string name, int count) => WithCache(name, c =>
{
    var en = c.DefaultAnalWs; var fr = c.WritingSystemFactory.GetWsFromStr("fr"); var ar = c.DefaultVernWs;
    int W(string id) => c.WritingSystemFactory.GetWsFromStr(id); var sw = W("sw"); var hi = W("hi"); var am = W("am");
    ITsString T(string t, int ws) => TsStringUtils.MakeString(t, ws);
    var r = new Random(7);
    string Pick(string[] a, int n) => string.Concat(Enumerable.Range(0, n).Select(_ => a[r.Next(a.Length)]));
    string[] arL = ["ب","ت","ج","ح","د","ر","س","ش","ع","ف","ق","ك","ل","م","ن","ه","و","ي","ا","\u0628\u064e"], hiL = ["क","खा","गि","ची","जु","टे","डो","ता","नी","पु","मे","रो","ला","सि","\u0915\u094d\u0937"], amL = ["ሀ","ለ","ሐ","መ","ሰ","ረ","ቀ","በ","ተ","ነ","አ","ከ","ወ","ደ"], swL = ["ba","chi","da","fu","ga","ki","la","mbu","ng'o","nya","pi","tsa","wé","zẽ"];
    var stem = c.ServiceLocator.GetInstance<IMoMorphTypeRepository>().GetObject(MoMorphTypeTags.kguidMorphStem);
    var pos = c.LangProject.PartsOfSpeechOA.PossibilitiesOS.OfType<IPartOfSpeech>().ToArray(); var doms = c.LangProject.SemanticDomainListOA.ReallyReallyAllPossibilities.OfType<ICmSemanticDomain>().ToArray();
    for (var i = 0; i < count; i++)
    {
        var form = i % 100 == 99 ? null : Pick(arL, 3 + r.Next(5));
        var e = c.ServiceLocator.GetInstance<ILexEntryFactory>().Create(stem, form is null ? T("", ar) : T(form, ar), $"gloss {i}", new SandboxGenericMSA { MsaType = MsaType.kStem, MainPOS = pos.Length > 0 && i % 4 != 0 ? pos[r.Next(pos.Length)] : null });
        if (i % 200 != 199) { e.LexemeFormOA.Form.set_String(sw, T(Pick(swL, 2 + r.Next(3)), sw)); }
        if (i % 3 == 0) e.LexemeFormOA.Form.set_String(hi, T(Pick(hiL, 2 + r.Next(4)), hi));
        if (i % 5 == 0) e.LexemeFormOA.Form.set_String(am, T(Pick(amL, 2 + r.Next(4)), am));
        if (i % 13 == 0 && form != null) e.CitationForm.set_String(ar, T("ال" + form, ar));
        var s = e.SensesOS[0]; s.Gloss.set_String(fr, T($"glose {i}", fr));
        if (i % 2 == 0) s.Definition.set_String(en, T($"Definition {i} with العربية inside, 12:30 (a/b).", en));
        if (i % 50 == 7) { var lng = string.Join("\u2028", Enumerable.Range(0, 40).Select(k => $"Paragraph {k} of {i}: " + string.Concat(Enumerable.Repeat("a long text about how the word is used ", 6)) + form)); s.Definition.set_String(en, T(lng, en)); e.Comment.set_String(en, T(lng, en)); }
        if (i % 3 == 0 && doms.Length > 0) s.SemanticDomainsRC.Add(doms[r.Next(doms.Length)]);
        if (i % 6 == 0) { var ex = c.ServiceLocator.GetInstance<ILexExampleSentenceFactory>().Create(Guid.NewGuid(), s); ex.Example.set_String(ar, T(string.Join(" ", Enumerable.Range(0, 8).Select(_ => Pick(arL, 4))) + ".", ar)); var tr = c.ServiceLocator.GetInstance<ICmTranslationFactory>().Create(ex, c.ServiceLocator.GetInstance<ICmPossibilityRepository>().GetObject(CmPossibilityTags.kguidTranFreeTranslation)); tr.Translation.set_String(en, T($"example {i}", en)); }
        if (i % 10 == 0) { var s2 = c.ServiceLocator.GetInstance<ILexSenseFactory>().Create(); e.SensesOS.Add(s2); s2.Gloss.set_String(en, T($"second gloss {i}", en)); }
    }
}, create: true);

void FwEdit(string name, string word, string[] ops) => WithCache(name, c =>
{
    var e = c.ServiceLocator.GetInstance<ILexEntryRepository>().AllInstances().First(x => x.LexemeFormOA?.Form.VernacularDefaultWritingSystem.Text?.Normalize() == word.Normalize());
    var en = c.DefaultAnalWs; var seh = c.DefaultVernWs; var s = e.SensesOS.FirstOrDefault();
    foreach (var op in ops)
    {
        var (k, v) = (op.Split('=', 2)[0], op.Split('=', 2).ElementAtOrDefault(1) ?? "");
        switch (k)
        {
            case "gloss": s!.Gloss.set_String(en, TsStringUtils.MakeString(v, en)); break;
            case "def": s!.Definition.set_String(en, TsStringUtils.MakeString(v, en)); break;
            case "caption": s!.PicturesOS[0].Caption.set_String(seh, TsStringUtils.MakeString(v, seh)); break;
            case "delpic": s!.PicturesOS.RemoveAt(0); break;
            case "swappic": s!.PicturesOS.MoveTo(0, 0, s.PicturesOS, s.PicturesOS.Count); break;
            case "delete": e.Delete(); break;
            case "addpic":
                var pic = c.ServiceLocator.GetInstance<ICmPictureFactory>().Create(); s!.PicturesOS.Add(pic);
                pic.UpdatePicture(v, TsStringUtils.MakeString("fw caption", seh), "Local Pictures", seh); break;
            case "note": e.Comment.set_String(en, TsStringUtils.MakeString(v, en)); break;
            case "rich":
                var bl = TsStringUtils.MakeStrBldr(); var fr = c.WritingSystemFactory.GetWsFromStr("fr");
                void Add(string t, int ws, Action<ITsPropsBldr>? f = null) { var pb = TsStringUtils.MakePropsBldr(); pb.SetIntPropValues((int)FwTextPropType.ktptWs, 0, ws); f?.Invoke(pb); bl.Replace(bl.Length, bl.Length, t, pb.GetTextProps()); }
                Add("Plain start, ", en); Add("bold", en, b => b.SetIntPropValues((int)FwTextPropType.ktptBold, 0, 1)); Add(" et français ", fr);
                Add("emphasized", en, b => b.SetStrPropValue((int)FwTextPropType.ktptNamedStyle, "Emphasized Text"));
                Add("\u2028second line  two spaces ", en); Add("link", en, b => b.SetStrPropValue((int)FwTextPropType.ktptObjData, (char)(int)FwObjDataTypes.kodtExternalPathName + "https://example.org/a")); Add(" end", en);
                s!.Definition.set_String(en, bl.GetString()); e.Comment.set_String(en, bl.GetString()); s.ExamplesOS[0].Example.set_String(seh, bl.GetString()); break;
            case "delex": s!.ExamplesOS.RemoveAt(0); break;
            case "delsense": e.SensesOS.RemoveAt(int.Parse(v)); break;
            case "movesense": e.SensesOS.MoveTo(0, 0, e.SensesOS, e.SensesOS.Count); break;
            case "audio": File.Copy(v, Path.Combine(c.LangProject.LinkedFilesRootDir, "AudioVisual", Path.GetFileName(v)), true); e.LexemeFormOA.Form.set_String(c.WritingSystemFactory.GetWsFromStr("seh-Zxxx-x-audio"), TsStringUtils.MakeString(Path.GetFileName(v), c.WritingSystemFactory.GetWsFromStr("seh-Zxxx-x-audio"))); break;
            case "newentry": NewEntry(c, v, v + " gloss"); break;
            default: throw new ArgumentException(k);
        }
    }
});

async Task Bulk(string dir, string code, int count)
{
    await using var sp = Services(dir); await using var scope = sp.CreateAsyncScope();
    var projects = sp.GetRequiredService<CrdtProjectsService>();
    var project = projects.GetProject(code) ?? await projects.CreateProjectFromTemplate(new(code, code, Role: UserProjectRole.Manager), "seh", "en");
    var api = (CrdtMiniLcmApi)await scope.ServiceProvider.OpenCrdtProject(project);
    var pos = await api.GetPartsOfSpeech().ToArrayAsync();
    var dom = await api.GetSemanticDomains().ToArrayAsync();
    var rnd = new Random(42);
    string[] on = ["b","ch","d","dz","f","g","k","kh","l","m","mb","n","ng","ny","p","s","t","ts","w","z","ŋ","é"], vo = ["a","e","i","o","u","á","ẽ"];
    string Word() => string.Concat(Enumerable.Range(0, rnd.Next(2, 5)).Select(_ => on[rnd.Next(on.Length)] + vo[rnd.Next(vo.Length)]));
    IEnumerable<Entry> Make()
    {
        for (var i = 0; i < count; i++)
        {
            var id = Guid.NewGuid();
            var w = i % 500 == 0 ? "" : i % 37 == 0 ? char.ToUpper(Word()[0]) + Word() : Word();
            var e = new Entry { Id = id, Note = i % 5 == 0 ? new() { ["en"] = new RichString($"note {i}", "en") } : new() };
            if (w != "") e.LexemeForm["seh"] = w;
            if (i % 11 == 0) e.CitationForm["seh"] = "ci" + w;
            for (var k = 0; k < 1 + i % 3; k++)
            {
                var p = i % 7 == 0 ? null : pos[rnd.Next(pos.Length)];
                var sense = new Sense { Id = Guid.NewGuid(), EntryId = id, PartOfSpeechId = p?.Id, PartOfSpeech = p, Order = k + 1 };
                if (i % 9 != 0) sense.Gloss["en"] = $"gloss {i}-{k}";
                if (i % 4 == 0) sense.Definition["en"] = new RichString($"definition {i} {k}", "en");
                if (i % 3 == 0) sense.SemanticDomains = [dom[rnd.Next(dom.Length)]];
                e.Senses.Add(sense);
            }
            yield return e;
        }
    }
    await api.BulkCreateEntries(Make().ToAsyncEnumerable());
    Console.WriteLine($"entries: {await api.CountEntries()}");
}

/// Stands in for Lexbox's Files table, by the same rules as MediaFileService
class TableMedia : IMediaAdapter
{
    public static bool Unresolved, NoUpload;
    record Row(Guid Id, string Path, int Revision);
    private List<Row>? _rows;
    private static string Table(LcmCache c) => Path.Combine(c.ProjectId.ProjectFolder, "files-table.json");
    private List<Row> Rows(LcmCache c) => _rows ??= File.Exists(Table(c)) ? JsonSerializer.Deserialize<List<Row>>(File.ReadAllText(Table(c)))! : [];
    public void Save(LcmCache c) => File.WriteAllText(Table(c), JsonSerializer.Serialize(_rows));
    public void Scan(LcmCache c)
    {
        var dir = c.LangProject.LinkedFilesRootDir; if (!Directory.Exists(dir)) { Rows(c); return; }
        var files = Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories).Select(f => Path.GetRelativePath(c.ProjectId.ProjectFolder, f).Replace('\\', '/')).ToHashSet();
        Rows(c).RemoveAll(r => r.Revision > 0 && !files.Contains(r.Path));
        foreach (var f in files.Where(f => Rows(c).All(r => r.Path != f))) Rows(c).Add(new(Guid.NewGuid(), f, 1));
    }
    public async Task WithHarmony(LcmMediaService media, LcmCache c)
    {
        var res = (await media.AllResources()).ToDictionary(r => r.Id);
        foreach (var row in Rows(c).ToArray())
        {
            if (res.Remove(row.Id)) continue;
            if (row.Revision == 0) { Rows(c).Remove(row); continue; }
            var full = Path.Join(c.ProjectId.ProjectFolder, row.Path);
            await media.AddExistingRemoteResource(row.Id, full, new LcmFileMetadata(row.Path, row.Path.EndsWith(".png") ? "image/png" : "audio/wav"));
        }
        foreach (var r in res.Values)
        {
            if (r.Remote) { await media.DeleteResource(r.Id); continue; }
            var name = r.Metadata?.Filename; if (string.IsNullOrEmpty(name)) continue;
            if (Unresolved && !r.Remote) continue; // as when the name of the file isn't known
            var sub = r.Metadata!.MimeType.StartsWith("image") ? "Pictures" : r.Metadata.MimeType.StartsWith("audio") || r.Metadata.MimeType.StartsWith("video") ? "AudioVisual" : "";
            var path = $"LinkedFiles/{sub}/{r.Id}/{name}";
            // "uploaded": the file is put where Lexbox would put it
            var full = Path.Join(c.ProjectId.ProjectFolder, path); Directory.CreateDirectory(Path.GetDirectoryName(full)!);
            if (!NoUpload && r.LocalPath is not null && File.Exists(r.LocalPath)) File.Copy(r.LocalPath, full, true);
            Rows(c).Add(new(r.Id, path, File.Exists(full) ? 1 : 0));
        }
    }
    public MediaUri MediaUriFromPath(string path, LcmCache c)
    {
        var rel = Path.GetRelativePath(c.ProjectId.ProjectFolder, path).Replace('\\', '/');
        string[] forms = [rel, rel.Normalize(), rel.Normalize(System.Text.NormalizationForm.FormD)];
        return Rows(c).FirstOrDefault(r => forms.Contains(r.Path)) is { } row ? new MediaUri(row.Id, "lexbox.org") : MediaUri.NotFound;
    }
    public string? PathFromMediaUri(MediaUri uri, LcmCache c) => Rows(c).FirstOrDefault(r => r.Id == uri.FileId) is { } row ? Path.Join(c.ProjectId.ProjectFolder, row.Path) : null;
}
class NoServer : IServerHttpClientProvider
{
    public ValueTask<HttpClient> GetHttpClient() => throw new InvalidOperationException("no server");
    public ValueTask<ConnectionStatus> ConnectionStatus(bool forceRefresh = false) => new(MiniLcm.Project.ConnectionStatus.NoServer);
}
class NoLifetime : IHostApplicationLifetime
{
    public CancellationToken ApplicationStarted => default; public CancellationToken ApplicationStopping => default; public CancellationToken ApplicationStopped => default;
    public void StopApplication() { }
}
