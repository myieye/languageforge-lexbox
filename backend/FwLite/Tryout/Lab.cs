// Scenarios around merging words: two people's devices, a server with a FieldWorks project, real sync rounds.
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using FwDataMiniLcmBridge;
using FwDataMiniLcmBridge.Api;
using FwDataMiniLcmBridge.LcmUtils;
using FwLiteProjectSync;
using LcmCrdt;
using LcmCrdt.MediaServer;
using Microsoft.Extensions.DependencyInjection;
using MiniLcm;
using MiniLcm.Media;
using MiniLcm.Models;
using MiniLcm.SyncHelpers;
using SIL.Harmony;
using SIL.LCModel;
using SIL.LCModel.Core.Text;
using SIL.LCModel.Infrastructure;

public class World(string root, string name, Func<string, ServiceProvider> services)
{
    private FileStream? _lock;
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
    private readonly string _dir = Path.Combine(root, "worlds", name);
    private const string Code = "lab";
    private string FwDir => Path.Combine(_dir, "fw");
    public string FwFile => Path.Combine(FwDir, Code, Code + ".fwdata");
    private FwDataProject Project => new(Code, FwDir);
    private string Template => Path.Combine(root, "worlds", "_template");
    public static readonly string[] Devices = (Environment.GetEnvironmentVariable("TRYOUT_DEVICES") ?? "A,B").Split(',', StringSplitOptions.RemoveEmptyEntries);

    public async Task Create(Action seed)
    {
        if (!Directory.Exists(Template) && name != "_template")
        {
            var t = new World(root, "_template", services);
            await t.CreateTemplate(seed);
        }
        // A second process in this folder leaves its snapshot here, and the sync then deletes what this world never had
        if (name != "_template") _lock ??= new FileStream(_dir + ".lock", FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        // Or a pooled connection reads the deleted database of the world before this one
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        if (Directory.Exists(_dir)) Directory.Delete(_dir, true);
        foreach (var file in Directory.EnumerateFiles(Template, "*", SearchOption.AllDirectories))
        {
            var to = Path.Combine(_dir, Path.GetRelativePath(Template, file));
            Directory.CreateDirectory(Path.GetDirectoryName(to)!);
            File.Copy(file, to);
        }
        Use();
    }

    public void Delete() { Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools(); Directory.Delete(_dir, true); }

    private void Use() => Environment.SetEnvironmentVariable("TRYOUT_FW", FwDir);

    private async Task CreateTemplate(Action seed)
    {
        Use();
        foreach (var d in Devices.Append("srv")) Directory.CreateDirectory(Path.Combine(_dir, d));
        seed();
        Fw(LabSeed);
        await SyncServer();
        var id = await Lite("srv", (api, _) => Task.FromResult(api.ProjectData.Id));
        foreach (var device in Devices)
        {
            await using var sp = services(Path.Combine(_dir, device));
            await sp.GetRequiredService<CrdtProjectsService>().CreateProject(new(Code, Code, Id: id, Role: UserProjectRole.Manager));
        }
        await Exchange();
    }

    public static void LabSeed(LcmCache c)
    {
        var en = c.DefaultAnalWs;
        var aud = c.WritingSystemFactory.GetWsFromStr(Environment.GetEnvironmentVariable("TRYOUT_VERN")?.Split(',')[^1] ?? "seh-Zxxx-x-audio");
        var dir = Path.Combine(c.LangProject.LinkedFilesRootDir, "AudioVisual");
        File.Copy(Path.Combine(dir, "nyumba.wav"), Path.Combine(dir, "mbuzi.wav"));
        Word(c, "mbuzi").CitationForm.set_String(aud, TsStringUtils.MakeString("mbuzi.wav", aud));
        var index = c.ServiceLocator.GetInstance<IReversalIndexRepository>().FindOrCreateIndexForWs(en);
        foreach (var w in new[] { "nyumba", "mbuzi", "moto" })
            index.FindOrCreateReversalEntry("rev " + w).SensesRS.Add(Word(c, w).SensesOS[0]);
        var refs = c.ServiceLocator.GetInstance<ILexEntryRefFactory>();
        var variant = refs.Create();
        Word(c, "nyama").EntryRefsOS.Add(variant);
        variant.RefType = LexEntryRefTags.krtVariant;
        variant.ComponentLexemesRS.Add(Word(c, "nyumba"));
        variant.Summary.set_String(en, TsStringUtils.MakeString("variant comment", en));
        var complex = refs.Create();
        Word(c, "mwana").EntryRefsOS.Add(complex);
        complex.RefType = LexEntryRefTags.krtComplexForm;
        complex.ComponentLexemesRS.Add(Word(c, "nyumba").SensesOS[0]);
        complex.ComponentLexemesRS.Add(Word(c, "maji"));
    }

    public static ILexEntry Word(LcmCache c, string form) =>
        c.ServiceLocator.GetInstance<ILexEntryRepository>().AllInstances().First(e => e.LexemeFormOA?.Form.VernacularDefaultWritingSystem.Text == form);

    public async Task<T> Lite<T>(string device, Func<CrdtMiniLcmApi, IServiceProvider, Task<T>> act)
    {
        Use();
        await using var sp = services(Path.Combine(_dir, device));
        await using var scope = sp.CreateAsyncScope();
        var api = (CrdtMiniLcmApi)await scope.ServiceProvider.OpenCrdtProject(sp.GetRequiredService<CrdtProjectsService>().GetProject(Code)!);
        if (device is not ("srv" or "replay")) await scope.ServiceProvider.GetRequiredService<CurrentProjectService>().UpdateLastUser(device, device);
        return await act(api, scope.ServiceProvider);
    }

    public async Task<string> Replayed(string device)
    {
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        var dir = Path.Combine(_dir, "replay"); if (Directory.Exists(dir)) Directory.Delete(dir, true); Directory.CreateDirectory(dir);
        foreach (var f in Directory.GetFiles(Path.Combine(_dir, device))) File.Copy(f, Path.Combine(dir, Path.GetFileName(f)));
        await Lite("replay", async (_, sp) => { await sp.GetRequiredService<DataModel>().RegenerateSnapshots(); return 0; });
        return await Crdt("replay");
    }

    public async Task Replayed(string device, Func<int, Task> then) { _ = await Replay(device); await then(0); }
    private async Task<int> Replay(string device)
    {
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        var dir = Path.Combine(_dir, "replay"); if (Directory.Exists(dir)) Directory.Delete(dir, true); Directory.CreateDirectory(dir);
        foreach (var f in Directory.GetFiles(Path.Combine(_dir, device))) File.Copy(f, Path.Combine(dir, Path.GetFileName(f)));
        return await Lite("replay", async (_, sp) => { await sp.GetRequiredService<DataModel>().RegenerateSnapshots(); return 0; });
    }
    /// <summary>The FieldWorks project as it is, without changing it</summary>
    public async Task Read(Func<IMiniLcmApi, Task> act)
    {
        Use(); System.Diagnostics.Trace.Listeners.Clear(); using var sp = services(Path.Combine(root, "none"));
        using var api = sp.GetRequiredService<FwDataFactory>().GetFwDataMiniLcmApi(Project, false); sp.GetRequiredService<TableMedia>().Scan(api.Cache); await act(api);
    }

    public Task Lite(string device, Func<CrdtMiniLcmApi, Task> act) => Lite(device, async (api, _) => { await act(api); return 0; });

    public void Fw(Action<LcmCache> act)
    {
        Use();
        var before = File.ReadAllText(FwFile);
        object? ui;
        using (var sp = services(Path.Combine(root, "none")))
        {
            using var cache = sp.GetRequiredService<IProjectLoader>().LoadCache(Project);
            ui = cache.ServiceLocator.GetInstance(typeof(SIL.LCModel.ILcmUI));
            NonUndoableUnitOfWorkHelper.Do(cache.ActionHandlerAccessor, () => act(cache));
            cache.ActionHandlerAccessor.Commit();
        }
        if (File.ReadAllText(FwFile) == before && ui?.GetType().GetProperty("SaveError")?.GetValue(ui) is { } error) Console.WriteLine("  <<<<< not saved: " + error);
    }

    /// <summary>In the FieldWorks project itself, as FW Lite opens it on the desktop</summary>
    public void Classic(Func<IMiniLcmApi, Task> act)
    {
        Use();
        using var sp = services(Path.Combine(root, "none"));
        using var api = sp.GetRequiredService<FwDataFactory>().GetFwDataMiniLcmApi(Project, true);
        sp.GetRequiredService<TableMedia>().Scan(api.Cache);
        act(api).GetAwaiter().GetResult();
    }

    public async Task<SyncResultText> SyncServer()
    {
        Use();
        await using var sp = services(Path.Combine(_dir, "srv"));
        await using var scope = sp.CreateAsyncScope();
        var s = scope.ServiceProvider;
        var factory = s.GetRequiredService<FwDataFactory>();
        var fw = factory.GetFwDataMiniLcmApi(Project, false);
        var projects = s.GetRequiredService<CrdtProjectsService>();
        var project = projects.GetProject(Code) ?? await projects.CreateProject(new(Code, Code, FwProjectId: fw.ProjectId));
        var crdt = (CrdtMiniLcmApi)await s.OpenCrdtProject(project);
        var media = s.GetRequiredService<TableMedia>();
        media.Scan(fw.Cache);
        await media.WithHarmony(s.GetRequiredService<LcmMediaService>(), fw.Cache);
        var snaps = s.GetRequiredService<ProjectSnapshotService>();
        var snapshot = await snaps.GetProjectSnapshot(Project);
        var sync = s.GetRequiredService<CrdtFwdataProjectSyncService>();
        var lexemeForms = new LexemeFormRecord(fw.GetLexemeFormIds(), fw.GetAllomorphIds(), []);
        var result = snapshot is null ? await sync.Import(crdt, fw) : await sync.Sync(crdt, fw, snapshot, beforeSave: r => { lexemeForms = r; return Task.CompletedTask; });
        // like SyncProcessor
        var newSnapshot = ProjectSnapshotService.SnapshotPath(Project) + ".new";
        await snaps.WriteProjectSnapshot(crdt, newSnapshot, fw, lexemeForms);
        snaps.ReplaceProjectSnapshot(Project, newSnapshot);
        media.Save(fw.Cache);
        fw.Dispose();
        await factory.CloseSavedProjectAsync(Project);
        return new(result.CrdtChanges, result.FwdataChanges);
    }
    public record SyncResultText(int Crdt, int FwData);

    public async Task Exchange(params string[] devices)
    {
        if (devices.Length == 0) devices = Devices;
        foreach (var device in devices.Concat(devices))
        {
            await using var spA = services(Path.Combine(_dir, "srv")); await using var spB = services(Path.Combine(_dir, device));
            await using var a = spA.CreateAsyncScope(); await using var b = spB.CreateAsyncScope();
            await a.ServiceProvider.OpenCrdtProject(spA.GetRequiredService<CrdtProjectsService>().GetProject(Code)!);
            await b.ServiceProvider.OpenCrdtProject(spB.GetRequiredService<CrdtProjectsService>().GetProject(Code)!);
            await a.ServiceProvider.GetRequiredService<DataModel>().SyncWith(b.ServiceProvider.GetRequiredService<DataModel>());
        }
    }

    public async Task<string> Crdt(string device) => await Lite(device, async (api, _) =>
        JsonSerializer.Serialize(new
        {
            (await api.TakeProjectSnapshot()).Entries,
            Threads = (await api.Threads()).OrderBy(t => t.Id),
            Reversal = (await api.GetReversalEntries().ToArrayAsync()).OrderBy(t => t.Id),
        }, Json));

    /// <summary>Keeps the files to look into</summary>
    public string Commits(string text)
    {
        foreach (var file in Directory.EnumerateFiles(_dir, "*", SearchOption.AllDirectories))
        {
            var to = Path.Combine(root, "failed-" + text, Path.GetRelativePath(_dir, file));
            Directory.CreateDirectory(Path.GetDirectoryName(to)!);
            File.Copy(file, to, true);
        }
        return "";
    }

    public async Task<Entry[]> FwEntries()
    {
        Use();
        await using var sp = services(Path.Combine(root, "none"));
        using var api = sp.GetRequiredService<FwDataFactory>().GetFwDataMiniLcmApi(Project, false);
        sp.GetRequiredService<TableMedia>().Scan(api.Cache);
        return (await api.TakeProjectSnapshot()).Entries;
    }

    private Dictionary<string, int> _before = [];
    private HashSet<string> _crdtBefore = [];
    public async Task Remember()
    {
        _before = FwTexts();
        _crdtBefore = Texts(await Crdt("srv"));
        foreach (var d in Devices) _crdtBefore.UnionWith(Texts(await Crdt(d)));
        File.Copy(FwFile, Path.Combine(_dir, "before.fwdata"), true);
    }

    private Dictionary<string, int> FwTexts() => XDocument.Load(FwFile).Descendants().Where(e => e.Name.LocalName is "Uni" or "Run")
        .Select(e => e.Value).Where(v => v.Length > 1).GroupBy(v => v).ToDictionary(g => g.Key, g => g.Count());

    private static HashSet<string> Texts(string json)
    {
        HashSet<string> texts = [];
        void Walk(JsonNode? n)
        {
            if (n is JsonObject o) foreach (var (k, v) in o) { if (k is not ("DeletedAt" or "UpdatedAt" or "CreatedAt")) Walk(v); }
            else if (n is JsonArray a) foreach (var v in a) Walk(v);
            else if (n is JsonValue v && v.TryGetValue<string>(out var s) && s.Length > 1 && !Guid.TryParse(s, out _)) texts.Add(s);
        }
        Walk(JsonNode.Parse(json));
        return texts;
    }

    /// <summary>Exchange, sync, exchange. Then: what is gone, do all agree, is there anything left to do</summary>
    public async Task Round(string label = "round")
    {
        await Exchange();
        foreach (var d in Devices) _crdtBefore.UnionWith(Texts(await Crdt(d)));
        var r = await SyncServer();
        var again = await SyncServer();
        await Exchange();
        Console.WriteLine($"  [{label}] sync {r.Crdt}/{r.FwData}, again {again.Crdt}/{again.FwData}{(again is { Crdt: 0, FwData: 0 } ? "" : "  <<<<< NOT DONE")}");
        await Check();
    }

    public async Task Check()
    {
        var srv = await Crdt("srv");
        foreach (var d in Devices) if (await Crdt(d) != srv) Console.WriteLine($"  <<<<< {d} differs from the server");
        var fw = (await FwEntries()).ToDictionary(e => e.Id);
        var lite = await Lite("srv", async (api, _) => (await api.TakeProjectSnapshot()).Entries);
        foreach (var e in lite)
        {
            if (!fw.Remove(e.Id, out var f)) { Console.WriteLine($"  <<<<< only in Lite: {e.LexemeForm}"); continue; }
            string Parts(Entry x) => string.Join(",", x.Senses.Select(s => s.Id + ":" + string.Join("+", s.ExampleSentences.Select(e => e.Id).Concat(s.Pictures.Select(p => p.Id))))) + "|" + x.Components.Count + "|" + x.ComplexForms.Count + "|" + x.VariantOf.Count + "|" + x.Variants.Count;
            if (Parts(e) != Parts(f)) Console.WriteLine($"  <<<<< {e.LexemeForm.Values.Values.FirstOrDefault()} differs: lite {Parts(e)} fw {Parts(f)}");
        }
        foreach (var f in fw.Values) Console.WriteLine($"  <<<<< only in FieldWorks: {f.LexemeForm}");
        var after = FwTexts();
        var gone = _before.Keys.Where(k => !after.Keys.Any(a => a.Contains(k))).ToArray();
        if (gone.Length > 0) Console.WriteLine("  gone from .fwdata: " + string.Join(" | ", gone));
        var crdt = Texts(srv);
        var goneCrdt = _crdtBefore.Where(k => !crdt.Any(a => a.Contains(k))).ToArray();
        if (goneCrdt.Length > 0) Console.WriteLine("  gone from Lite: " + string.Join(" | ", goneCrdt));
        var more = after.Where(a => _before.TryGetValue(a.Key, out var n) && n < a.Value && a.Key.Length > 3 && a.Key != "photo.png").Select(a => a.Key).ToArray();
        if (more.Length > 0) Console.WriteLine("  more often in .fwdata: " + string.Join(" | ", more.Take(12)));
    }

    public async Task Show(string device, params string[] words)
    {
        await Lite(device, async api =>
        {
            var threads = await api.Threads();
            var reversal = await api.GetReversalEntries().ToArrayAsync();
            await foreach (var e in api.GetAllEntries())
            {
                if (words.Length > 0 && !words.Contains(e.LexemeForm["seh"])) continue;
                Console.WriteLine($"   {device}> {M(e.LexemeForm)} cit{M(e.CitationForm)} note:{R(e.Note)} cf:{C(e.CustomFields)} comments:{threads.Count(t => t.SubjectId == e.Id)} variantOf:{string.Join(",", e.VariantOf.Select(v => v.MainHeadword + "/" + R(v.Comment)))} variants:{string.Join(",", e.Variants.Select(v => v.VariantHeadword))} comp:{string.Join(",", e.Components.Select(v => v.ComponentHeadword))} cplx:{string.Join(",", e.ComplexForms.Select(v => v.ComplexFormHeadword))}");
                foreach (var s in e.Senses)
                    Console.WriteLine($"      - {M(s.Gloss)} def:{R(s.Definition)} cf:{C(s.CustomFields)} pics:{string.Join(",", s.Pictures.Select(p => R(p.Caption) + p.MediaUri.FileId.ToString()[..4]))} ex:{string.Join(",", s.ExampleSentences.Select(x => R(x.Sentence) + C(x.CustomFields)))} dom:{s.SemanticDomains.Count} comments:{threads.Count(t => t.SubjectId == s.Id)} rev:{string.Join(",", reversal.Where(v => v.SenseIds.Contains(s.Id)).Select(v => M(v.Form)))}");
            }
        });
    }
    private static string M(MultiString m) => "{" + string.Join(", ", m.Values.Select(v => v.Key.Code + ":" + v.Value)) + "}";
    private static string R(RichMultiString m) => "{" + string.Join(", ", m.Select(v => v.Key.Code + ":" + v.Value.GetPlainText())) + "}";
    private static string C(CustomFieldValues? c) => c is null ? "null" : string.Join("+", c.Texts.Values.Select(R));
}

public static class LabApi
{
    /// <summary>Those that a user can see</summary>
    public static async Task<List<CommentThread>> Threads(this IMiniLcmApi api)
    {
        List<CommentThread> threads = [];
        await foreach (var e in api.GetAllEntries())
        {
            threads.AddRange(await api.GetCommentThreads(SubjectType.Entry, e.Id, true).ToArrayAsync());
            foreach (var s in e.Senses) threads.AddRange(await api.GetCommentThreads(SubjectType.Sense, s.Id, true).ToArrayAsync());
        }
        return threads;
    }

    public static async Task<Entry> Word(this IMiniLcmApi api, string form) =>
        await api.GetAllEntries().FirstOrDefaultAsync(e => e.LexemeForm["seh"] == form) ?? throw new InvalidOperationException(form + " is gone");

    /// <param name="fill">as a screen would: what only the source has goes along</param>
    public static async Task Merge(this IMiniLcmApi api, string source, string into, bool combine = true, bool fill = true)
    {
        var (s, t) = (await api.Word(source), await api.Word(into));
        var result = t.Copy();
        if (fill)
        {
            Fill(result.LexemeForm, s.LexemeForm); Fill(result.CitationForm, s.CitationForm); Join(result.Note, s.Note); Join(result.LiteralMeaning, s.LiteralMeaning);
            if (combine) { Fill(result.Senses[0].Gloss, s.Senses[0].Gloss, true); Join(result.Senses[0].Definition, s.Senses[0].Definition); }
        }
        await api.MergeEntries(s, t, result, combine ? new Dictionary<Guid, Guid> { [s.Senses[0].Id] = t.Senses[0].Id } : null);
    }
    private static void Fill(MultiString own, MultiString other, bool join = false)
    {
        foreach (var (ws, text) in other.Values)
            if (!own.Values.TryGetValue(ws, out var o) || o == "") own[ws] = text; else if (join && !ws.IsAudio && o != text) own[ws] = o + "; " + text;
    }
    private static void Join(RichMultiString own, RichMultiString other)
    {
        foreach (var (ws, text) in other)
            if (!own.TryGetValue(ws, out var o)) own[ws] = text; else if (!ws.IsAudio && !o.Equals(text)) own[ws] = new RichString(o.GetPlainText() + "; " + text.GetPlainText(), ws);
    }

    public static async Task Edit(this IMiniLcmApi api, string form, Action<Entry> edit)
    {
        var before = await api.Word(form); var after = before.Copy(); edit(after); await api.UpdateEntry(before, after);
    }

    public static async Task<MediaUri> File(this IMiniLcmApi api, string name, string mime)
    {
        var bytes = System.Text.Encoding.UTF8.GetBytes("bytes of " + name + Guid.NewGuid());
        var r = await api.SaveFile(new MemoryStream(bytes), new LcmFileMetadata(name, mime));
        return r.MediaUri ?? throw new InvalidOperationException(r.ErrorMessage);
    }
    public static async Task Record(this IMiniLcmApi api, string form, string name)
    {
        var uri = await api.File(name, "audio/wav");
        await api.Edit(form, e => e.CitationForm["seh-Zxxx-x-audio"] = uri.ToString());
    }
    public static async Task AddPicture(this IMiniLcmApi api, string form, string name)
    {
        var uri = await api.File(name, "image/png"); var e = await api.Word(form);
        await api.CreatePicture(e.Id, e.Senses[0].Id, new Picture { Id = Guid.NewGuid(), MediaUri = uri, Caption = new() { ["seh"] = new RichString("cap " + name, "seh") } });
    }
    public static async Task Comment(this IMiniLcmApi api, string form, string text, bool sense = false)
    {
        var e = await api.Word(form);
        await api.CreateCommentThread(new() { Id = Guid.NewGuid(), SubjectId = sense ? e.Senses[0].Id : e.Id, SubjectType = sense ? SubjectType.Sense : SubjectType.Entry }, new() { Id = Guid.NewGuid(), Text = text });
    }
}
