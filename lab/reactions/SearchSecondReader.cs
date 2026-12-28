using System.Diagnostics;
using LcmCrdt; using MiniLcm.Project; using LcmCrdt.Changes; using LcmCrdt.Changes.ExampleSentences; using LcmCrdt.FullTextSearch;
using Microsoft.Data.Sqlite; using Microsoft.EntityFrameworkCore; using Microsoft.Extensions.DependencyInjection; using Microsoft.Extensions.Hosting; using Microsoft.Extensions.Logging;
using MiniLcm; using MiniLcm.Models; using MiniLcm.SyncHelpers; using SIL.Harmony; using SIL.Harmony.Changes; using SIL.Harmony.Db; using SystemTextJsonPatch;

var mode = args[0]; var dir = args[1];
switch (mode)
{
    case "random": { var bad = 0; for (var s = int.Parse(args[2]); s <= int.Parse(args[3]); s++) bad += await RandomRun(dir, s) ? 0 : 1; Console.WriteLine($"random done, {bad} bad"); return bad; }
    case "child": await Child(args[2], int.Parse(args[3])); return 0;
    case "kill": return await Kill(dir, int.Parse(args[2]), int.Parse(args[3]));
    case "two": return await Two(dir, int.Parse(args[2]));
}
return 9;

static async Task<bool> RandomRun(string dir, int seed)
{
    var r = new Random(seed); var pool = new Pool(r); var fails = 0; var bad = false;
    var devs = new List<Dev>();
    for (var i = 0; i < 3; i++) devs.Add(await Dev.Create(Path.Combine(dir, $"r{seed}-{i}.sqlite"), i == 0));
    devs[1].Threshold = 0;
    await devs[0].Model.AddChanges(devs[0].Client, pool.All()); var errors = 0; var steps = 0;
    foreach (var d in devs.Skip(1)) await d.Model.SyncWith(devs[0].Model);
    for (var step = 0; step < 90 && !bad; step++)
    {
        var d = devs[r.Next(3)]; var what = "";
        try
        {
            var k = r.Next(24);
            switch (k)
            {
                case 0 or 1: { var o = devs[r.Next(3)]; if (o == d) continue; what = "sync"; await d.Model.SyncWith(o.Model); await o.Check(seed, step, what); break; }
                case 2: what = "regenerate"; await d.Model.RegenerateSnapshots(); break;
                case 3 or 4: what = "failed save"; d.FailAt = r.Next(1, 3); try { await d.Model.AddChanges(d.Client, pool.Some()); } catch (Boom) { fails++; } finally { d.FailAt = 0; } break;
                case 5: what = "merge"; { // like merging: move every meaning, delete the word, in one save
                    var es = await d.Api.GetEntries(new QueryOptions(Count: 100)).ToListAsync(); if (es.Count < 2) continue;
                    var a = es[r.Next(es.Count)]; var b = es[r.Next(es.Count)]; if (a.Id == b.Id) continue;
                    List<IChange> c = [.. a.Senses.Select((s, i) => (IChange)new MoveSenseToEntryChange(s.Id, b.Id, 50 + i))];
                    c.Insert(r.Next(2) == 0 ? 0 : c.Count, new DeleteChange<Entry>(a.Id));
                    if (r.Next(2) == 0) c.Reverse();
                    if (r.Next(2) == 0) await d.Model.AddChanges(d.Client, c); else foreach (var x in c) await d.Model.AddChange(d.Client, x);
                    break; }
                case 6: what = "ws api"; await d.Ws(r); break;
                case 7: what = "import"; await d.Api.BulkCreateEntries(pool.Whole().ToAsyncEnumerable()); break;
                case 8 or 9 or 10: what = "api entry"; {
                    var es = await d.Api.GetEntries(new QueryOptions(Count: 100)).ToListAsync(); if (es.Count == 0) { await d.Api.CreateEntry(pool.Entry()); break; }
                    var e = es[r.Next(es.Count)]; var after = e.Copy();
                    if (r.Next(2) == 0) after.LexemeForm = pool.Plain(true); if (r.Next(3) == 0) after.CitationForm = pool.Plain(false);
                    if (r.Next(3) == 0) after.MorphType = pool.Morph();
                    if (after.Senses.Count > 0 && r.Next(2) == 0) after.Senses[r.Next(after.Senses.Count)].Gloss = pool.Plain(false);
                    if (after.Senses.Count > 1 && r.Next(3) == 0) after.Senses.RemoveAt(0);
                    if (r.Next(3) == 0) after.Senses.Add(new Sense { Id = Guid.NewGuid(), EntryId = e.Id, Gloss = pool.Plain(false), Definition = pool.Rich() });
                    if (after.Senses.Count > 1 && r.Next(3) == 0) after.Senses.Reverse();
                    await d.Api.UpdateEntry(e, after); break; }
                case 11: what = "api delete"; { var es = await d.Api.GetEntries(new QueryOptions(Count: 100)).ToListAsync(); if (es.Count == 0) continue; await d.Api.DeleteEntry(es[r.Next(es.Count)].Id); break; }
                case 12: what = "morph"; { var m = CanonicalMorphTypes.All[r.Next(2) == 0 ? MorphTypeKind.Stem : MorphTypeKind.Suffix]; var p = new JsonPatchDocument<MorphType>(); p.Replace(x => x.Prefix, r.Next(3) == 0 ? null : "=" + r.Next(3)); await d.Model.AddChange(d.Client, new JsonPatchChange<MorphType>(m.Id, p)); break; }
                case 13: what = "many commits"; await d.Model.AddManyChanges(d.Client, pool.Some(), () => new(), r.Next(1, 4)); break;
                case 14: what = "reopen"; devs[devs.IndexOf(d)] = d = await d.Reopen(); break;
                default: var ch = pool.Some(); what = string.Join(",", ch.Select(c => c.GetType().Name)); await d.Model.AddChanges(d.Client, ch); break;
            }
            if (!await d.Check(seed, step, what)) bad = true;
        }
        catch (Exception e) when (e is not Boom) { errors++; if (e is not NotSupportedException) Console.WriteLine($"seed {seed} step {step} {what}: {e.GetType().Name} {e.Message.Split('\n')[0]}"); d.FailAt = 0; if (!await d.Check(seed, step, what + " after error")) bad = true; }
    }
    foreach (var a in devs) foreach (var b in devs) if (a != b) await a.Model.SyncWith(b.Model);
    foreach (var a in devs) if (!await a.Check(seed, 999, "end")) bad = true;
    var texts = new HashSet<string>(); foreach (var a in devs) texts.Add(string.Join("\n", await a.Records()));
    if (texts.Count != 1) { Console.WriteLine($"seed {seed}: devices differ in index: {texts.Count}"); bad = true; }
    Console.WriteLine($"seed {seed} {(bad ? "BAD" : "ok")} fails={fails} errors={errors} words={(await devs[0].Records()).Length}");
    foreach (var a in devs) await a.DisposeAsync();
    SqliteConnection.ClearAllPools(); foreach (var f in Directory.GetFiles(dir, $"r{seed}-*")) File.Delete(f);
    return !bad;
}

static async Task Child(string db, int seed)
{
    var r = new Random(seed); var d = await Dev.Open(db); d.Threshold = 40;
    var ids = Enumerable.Range(0, 150).Select(i => new Guid(i + 1, 7, 7, new byte[8])).ToArray(); var pool = new Pool(r, ids); await d.Model.AddChanges(d.Client, pool.All());
    Console.WriteLine("ready");
    for (var i = 0; ; i++)
    {
        if (seed < 0 && i == 40) break;
        Console.Write(i + " ");
        switch (r.Next(6))
        {
            case 0: await d.Model.AddChanges(d.Client, ids.Select(x => (IChange)new CreateEntryChange(new Entry { Id = x, LexemeForm = pool.Plain(true), CitationForm = pool.Plain(false) })).ToArray()); break;
            case 1: await d.Model.AddChanges(d.Client, ids.Take(60).Select(x => (IChange)new DeleteChange<Entry>(x)).ToArray()); break;
            case 2: { var p = new JsonPatchDocument<MorphType>(); p.Replace(x => x.Prefix, "=" + r.Next(9)); await d.Model.AddChange(d.Client, new JsonPatchChange<MorphType>(CanonicalMorphTypes.All[MorphTypeKind.Stem].Id, p)); break; }
            case 3: await d.Ws(r); break;
            default: await d.Model.AddChanges(d.Client, Enumerable.Range(0, r.Next(1, 200)).SelectMany(_ => pool.Some()).ToArray()); break;
        }
    }
    await d.DisposeAsync();
}
static Process Start(string db, int seed, string dir)
{
    var p = Process.Start(new ProcessStartInfo("dotnet", [typeof(Dev).Assembly.Location, "child", dir, db, seed.ToString()]) { RedirectStandardOutput = true, RedirectStandardError = true })!;
    return p;
}
static async Task<int> Kill(string dir, int from, int to)
{
    var bad = 0; var midSave = 0; var db = Path.Combine(dir, "kill.sqlite"); foreach (var f in Directory.GetFiles(dir, "kill.sqlite*")) File.Delete(f);
    await (await Dev.Create(db, true)).DisposeAsync(); SqliteConnection.ClearAllPools();
    for (var s = from; s <= to; s++)
    {
        var p = Start(db, s, dir); while (await p.StandardOutput.ReadLineAsync() is { } l && l != "ready") { }
        await Task.Delay(new Random(s).Next(100, 2500)); var alive = !p.HasExited; p.Kill(); await p.WaitForExitAsync();
        if (!alive) Console.WriteLine("child died by itself: " + (await p.StandardError.ReadToEndAsync()).Split('\n')[0]);
        var journal = new FileInfo(db + "-wal"); if (journal.Exists && journal.Length > 0) midSave++;
        var d = await Dev.Open(db, check: false); if (!await d.Check(s, 0, "after kill")) bad++;
        var rows = (await d.Records()).Length; var commits = await d.Db.Set<Commit>().CountAsync(); await d.DisposeAsync(); SqliteConnection.ClearAllPools();
        Console.WriteLine($"kill {s}: rows {rows} commits {commits} steps {(await p.StandardOutput.ReadToEndAsync()).Trim().Split(' ').Last()}");
    }
    Console.WriteLine($"kill done bad={bad} wal left={midSave}"); return bad;
}
static async Task<int> Two(string dir, int n)
{
    var bad = 0;
    for (var s = 1; s <= n; s++)
    {
        var db = Path.Combine(dir, $"two{s}.sqlite"); await (await Dev.Create(db, true)).DisposeAsync(); SqliteConnection.ClearAllPools();
        var ps = new[] { Start(db, -s, dir), Start(db, -s - 1000, dir) }; var outs = ps.Select(p => p.StandardOutput.ReadToEndAsync()).ToArray(); var errs = ps.Select(p => p.StandardError.ReadToEndAsync()).ToArray();
        if (s % 2 == 0) { await Task.Delay(4500); ps[0].Kill(); }
        foreach (var p in ps) await p.WaitForExitAsync();
        foreach (var e in errs) { var t = await e; if (t.Length > 0) Console.WriteLine("child error: " + t[..Math.Min(6000, t.Length)]); }
        var d = await Dev.Open(db, check: false); if (!await d.Check(s, 0, "two processes")) bad++;
        Console.WriteLine($"two {s}: rows {(await d.Records()).Length} commits {await d.Db.Set<Commit>().CountAsync()} exits {ps[0].ExitCode},{ps[1].ExitCode}"); await d.DisposeAsync(); SqliteConnection.ClearAllPools(); File.Delete(db);
    }
    Console.WriteLine($"two done bad={bad}"); return bad;
}

class Boom : Exception;
class Fail(Func<Dev> d, int at) : IProjectedEntityInterceptor
{
    public ValueTask OnProjectedEntitiesChanged(ProjectedEntityBatch b) => d().FailAt == at ? throw new Boom() : ValueTask.CompletedTask;
}
class Dev : IAsyncDisposable
{
    public required string DbFile; public IHost Host = null!; public AsyncServiceScope Scope; public CrdtMiniLcmApi Api = null!; public DataModel Model = null!; public LcmCrdtDbContext Db = null!;
    public Guid Client = Guid.NewGuid(); public int FailAt;
    public int Threshold { set => Host.Services.GetRequiredService<UpdateEntrySearchTableInterceptor>().RebuildThreshold = value; }
    static Dev New(string db)
    {
        var d = new Dev { DbFile = db }; var b = Microsoft.Extensions.Hosting.Host.CreateEmptyApplicationBuilder(null);
        b.Services.AddSingleton<IProjectedEntityInterceptor>(new Fail(() => d, 1));
        b.Services.AddSingleton<Microsoft.Extensions.Configuration.IConfiguration>(new Microsoft.Extensions.Configuration.ConfigurationRoot([])); b.Services.AddSingleton<IServerHttpClientProvider, NoHttp>(); b.Services.Configure<LcmCrdtConfig>(c => c.EnableProjectDataFileCache = false);
        b.Services.AddLcmCrdtClient(); b.Services.AddSingleton<IProjectedEntityInterceptor>(new Fail(() => d, 2));
        b.Services.Configure<LcmCrdtConfig>(c => c.ProjectPath = Path.GetDirectoryName(db)!);
        d.Host = b.Build(); d.Scope = d.Host.Services.CreateAsyncScope(); return d;
    }
    public static async Task<Dev> Create(string db, bool seed)
    {
        var d = New(db); var sp = d.Scope.ServiceProvider;
        var project = await sp.GetRequiredService<CrdtProjectsService>().CreateProject(new("P", "p", null, DbPath: db));
        await d.Load(project);
        if (seed)
        {
            await d.Model.AddChanges(d.Client, CanonicalMorphTypes.All.Values.Select(m => new CreateMorphTypeChange(m)));
            foreach (var t in new[] { WritingSystemType.Vernacular, WritingSystemType.Analysis }) await d.Api.CreateWritingSystem(NewWs("en", t));
        }
        return d;
    }
    public static async Task<Dev> Open(string db, bool check = true)
    {
        var d = New(db); var p = new CrdtProject("p", db);
        if (check) await d.Load(p); else { d.Scope.ServiceProvider.GetRequiredService<CurrentProjectService>().SetupProjectContextForNewDb(p); await d.Rest(); }
        return d;
    }
    public async Task<Dev> Reopen() { await DisposeAsync(); SqliteConnection.ClearAllPools(); return await Open(DbFile, false).ContinueWith(async t => { await t.Result.DisposeAsync(); return await Open(DbFile); }).Unwrap(); }
    async Task Load(CrdtProject p) { await Scope.ServiceProvider.GetRequiredService<CurrentProjectService>().SetupProjectContext(p); await Rest(); }
    async Task Rest() { var sp = Scope.ServiceProvider; Model = sp.GetRequiredService<DataModel>(); Db = await sp.GetRequiredService<IDbContextFactory<LcmCrdtDbContext>>().CreateDbContextAsync(); try { Api = (CrdtMiniLcmApi)sp.GetRequiredService<IMiniLcmApi>(); } catch (Exception e) { Console.WriteLine(e.Message); throw; } }
    public static WritingSystem NewWs(string id, WritingSystemType t) => new() { Id = Guid.NewGuid(), WsId = id, Name = id, Abbreviation = id, Font = "Arial", Type = t };
    public async Task Ws(Random r)
    {
        string[] ids = ["en", "fr", "de", "en-Zxxx-x-audio", "seh-fonipa"]; var type = r.Next(2) == 0 ? WritingSystemType.Vernacular : WritingSystemType.Analysis; string id = ids[r.Next(ids.Length)];
        var now = await Db.WritingSystems.AsNoTracking().Where(w => w.Type == type).ToListAsync(); var have = now.FirstOrDefault(w => w.WsId.Code.Equals(id, StringComparison.OrdinalIgnoreCase));
        if (have is null) await Model.AddChange(Client, new CreateWritingSystemChange(NewWs(r.Next(3) == 0 && id != "en-Zxxx-x-audio" ? id.ToUpperInvariant() : id, type), Guid.NewGuid(), r.Next(9)));
        else if (r.Next(3) == 0) await Model.AddChange(Client, new DeleteChange<WritingSystem>(have.Id));
        else if (r.Next(2) == 0) await Model.AddChange(Client, new LcmCrdt.Changes.SetOrderChange<WritingSystem>(have.Id, r.Next(9)));
        else { var p = new JsonPatchDocument<WritingSystem>(); p.Replace(w => w.Name, "n" + r.Next(9)); await Model.AddChange(Client, new JsonPatchChange<WritingSystem>(have.Id, p)); }
    }
    static string Norm(EntrySearchRecord x) => x.Id + " " + string.Join("|", new[] { x.Headword, x.LexemeForm, x.CitationForm, x.Gloss, x.Definition }.Select(c => string.Join(' ', c.Split(' ', StringSplitOptions.RemoveEmptyEntries).Order(StringComparer.Ordinal))));
    public async Task<string[]> Records() => [.. (await Db.Set<EntrySearchRecord>().AsNoTracking().ToArrayAsync()).Select(Norm).Order(StringComparer.Ordinal)];
    public async Task<bool> Check(int seed, int step, string what)
    {
        var had = await Records(); string[] fresh; string integrity;
        await using (var tx = await Db.Database.BeginTransactionAsync()) { await EntrySearchService.RegenerateEntrySearchTable(Db); fresh = await Records(); await tx.RollbackAsync(); }
        Db.ChangeTracker.Clear();
        // the full-text index itself against its own content, and the file
        await Db.Database.ExecuteSqlRawAsync("INSERT INTO EntrySearchRecord(EntrySearchRecord) VALUES('integrity-check')");
        integrity = (await Db.Database.SqlQueryRaw<string>("SELECT integrity_check AS Value FROM pragma_integrity_check").ToListAsync())[0];
        var live = (await Db.Entries.AsNoTracking().Select(e => e.Id).ToListAsync()).Count;
        if (had.SequenceEqual(fresh) && integrity == "ok" && live == had.Length) return true;
        Console.WriteLine($"WRONG seed {seed} step {step} {what} ({integrity}, words {live}, rows {had.Length})\n  only in table: {string.Join("\n    ", had.Except(fresh).Take(3))}\n  only in rebuilt: {string.Join("\n    ", fresh.Except(had).Take(3))}"); return false;
    }
    public async ValueTask DisposeAsync() { await Db.DisposeAsync(); await Scope.DisposeAsync(); Host.Dispose(); }
}
class Pool(Random r, Guid[]? ids = null)
{
    static readonly string[] Wss = ["en", "fr", "de", "en-Zxxx-x-audio", "seh-fonipa"];
    readonly Guid[] _e = ids ?? Ids(5), _s = Ids(ids is null ? 9 : 200), _x = Ids(6), _w = Ids(5);
    static Guid[] Ids(int n) => [.. Enumerable.Range(0, n).Select(_ => Guid.NewGuid())];
    Guid O(Guid[] a) => a[r.Next(a.Length)];
    string T() => new[] { "", "a", "ab", "Straße", "é", "e\u0301", "a b", "0", "\"en\"", "%_", "ŋ", "words" }[r.Next(12)] + (r.Next(3) == 0 ? "" : r.Next(4).ToString());
    public MultiString Plain(bool en) { var m = new MultiString(); foreach (var w in Wss.Where(w => en && w == "en" || r.Next(2) == 0)) m[w] = T(); return m; }
    public RichMultiString Rich() { var m = new RichMultiString(); foreach (var w in Wss.Where(_ => r.Next(2) == 0)) m[w] = new RichString(r.Next(4) == 0 ? [new RichSpan { Text = T() + "x", Ws = w }, new RichSpan { Text = "y" + T(), Ws = "en", Bold = RichTextToggle.On }] : [new RichSpan { Text = T() + "z", Ws = w }]); return m; }
    public MorphTypeKind Morph() => new[] { MorphTypeKind.Stem, MorphTypeKind.Prefix, MorphTypeKind.Suffix, MorphTypeKind.Unknown, MorphTypeKind.Clitic }[r.Next(4 + r.Next(2))];
    public Entry Entry(Guid? id = null) => new() { Id = id ?? Guid.NewGuid(), LexemeForm = Plain(true), CitationForm = Plain(false), MorphType = Morph(), Senses = [.. Enumerable.Range(0, r.Next(3)).Select(_ => new Sense { Id = Guid.NewGuid(), Gloss = Plain(false), Definition = Rich() })] };
    public Entry[] Whole() => [.. Enumerable.Range(0, r.Next(1, 6)).Select(_ => Entry(r.Next(2) == 0 ? O(_e) : null)).DistinctBy(e => e.Id)];
    public IChange[] All() => [.. _e.Select(id => (IChange)new CreateEntryChange(new Entry { Id = id, LexemeForm = Plain(true) })), .. _s.Select(id => new CreateSenseChange(new Sense { Id = id, Gloss = Plain(false) }, O(_e)))];
    public IChange[] Some() => [.. Enumerable.Range(0, r.Next(3) == 0 ? r.Next(2, 9) : 1).Select(_ => One())];
    IChange P<X>(Guid id, Action<JsonPatchDocument<X>> a) where X : class { var p = new JsonPatchDocument<X>(); a(p); return new JsonPatchChange<X>(id, p); }
    IChange One() => r.Next(18) switch
    {
        0 or 1 or 2 => new CreateEntryChange(new Entry { Id = O(_e), LexemeForm = Plain(true), CitationForm = Plain(false), MorphType = Morph() }),
        3 or 4 or 5 => new CreateSenseChange(new Sense { Id = O(_s), Gloss = Plain(false), Definition = Rich() }, O(_e)),
        6 => new DeleteChange<Entry>(O(_e)), 7 => new DeleteChange<Sense>(O(_s)), 8 or 9 => new MoveSenseToEntryChange(O(_s), O(_e), r.Next(6)),
        10 => P<Entry>(O(_e), p => p.Replace(e => e.LexemeForm, Plain(true))), 11 => P<Entry>(O(_e), p => p.Replace(e => e.MorphType, Morph())),
        12 => P<Sense>(O(_s), p => p.Replace(e => e.Gloss, Plain(false))), 13 => P<Sense>(O(_s), p => p.Replace(e => e.Definition, Rich())),
        14 => new SetPartOfSpeechChange(O(_s), null), 15 => new LcmCrdt.Changes.SetOrderChange<Sense>(O(_s), r.Next(5)),
        16 => new CreateWritingSystemChange(Dev.NewWs(Wss[r.Next(5)], r.Next(2) == 0 ? WritingSystemType.Vernacular : WritingSystemType.Analysis), O(_w), r.Next(5)),
        _ => P<Entry>(O(_e), p => p.Replace(e => e.Note, Rich()))
    };
}
class NoHttp : IServerHttpClientProvider { public ValueTask<HttpClient> GetHttpClient() => throw new NotSupportedException(); public ValueTask<ConnectionStatus> ConnectionStatus(bool forceRefresh = false) => throw new NotSupportedException(); }
