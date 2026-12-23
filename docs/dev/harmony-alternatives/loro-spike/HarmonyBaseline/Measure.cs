using System.Diagnostics;
using System.Text.Json;
using LcmCrdt;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using MiniLcm;
using MiniLcm.Models;
using SIL.Harmony;
using SIL.Harmony.Core;

static class Measure
{
    
    /// Opens the project the way the app does: CrdtProjectsService.GetProject + OpenCrdtProject (migrate, reconcile model versions, FTS check).
    static async Task<(ServiceProvider sp, AsyncServiceScope scope, CrdtMiniLcmApi api)> Open(string db)
    {
        var sp = Svc.Build(Path.GetDirectoryName(Path.GetFullPath(db))!);
        var scope = sp.CreateAsyncScope();
        var sw = Stopwatch.StartNew();
        var project = sp.GetRequiredService<CrdtProjectsService>().GetProject(Path.GetFileNameWithoutExtension(db)) ?? throw new ArgumentException(db);
        var api = (CrdtMiniLcmApi)await scope.ServiceProvider.OpenCrdtProject(project);
        Console.WriteLine($"open {Path.GetFileName(db)} ({new FileInfo(db).Length / 1048576.0:F1} MB): {sw.ElapsedMilliseconds} ms (process start to open done {(DateTime.Now - Process.GetCurrentProcess().StartTime).TotalMilliseconds:F0} ms)");
        return (sp, scope, api);
    }

    public static async Task OpenAndPage(string db)
    {
        var (sp, scope, api) = await Open(db);
        Console.WriteLine($"  after open: {Mem.Report()}");
        var count = await Mem.Time("  CountEntries", () => api.CountEntries());
        var page = await Mem.Time("  first page GetEntries(offset 0, count 50, headword order)", () => api.GetEntries(new QueryOptions(Count: 50)).ToArrayAsync().AsTask());
        Console.WriteLine($"  entries={count} page={page.Length} first='{page.FirstOrDefault()?.LexemeForm["seh"]}' senses on page={page.Sum(e => e.Senses.Count)}");
        Console.WriteLine($"  after first page: {Mem.Report()}");
        await Mem.Time("  second page (offset 50, count 50)", () => api.GetEntries(new QueryOptions(Count: 50, Offset: 50)).ToArrayAsync().AsTask());
        await Mem.Time("  page at offset 25000 (count 50)", () => api.GetEntries(new QueryOptions(Count: 50, Offset: Math.Min(25000, count / 2))).ToArrayAsync().AsTask());
        await Mem.Time("  search 'ba' (count 50)", () => api.SearchEntries("ba", new QueryOptions(Count: 50)).ToArrayAsync().AsTask());
        Console.WriteLine($"  end: {Mem.Report()}");
        await scope.DisposeAsync(); await sp.DisposeAsync();
    }

    public static void Size(string db)
    {
        using var c = new SqliteConnection($"Data Source={db}");
        c.Open();
        Exec(c, "PRAGMA wal_checkpoint(TRUNCATE)");
        Console.WriteLine($"file {Path.GetFileName(db)}: {new FileInfo(db).Length / 1048576.0:F1} MB (wal {(File.Exists(db + "-wal") ? new FileInfo(db + "-wal").Length : 0)} bytes)");
        Console.WriteLine($"  page_size={Q(c, "PRAGMA page_size")} page_count={Q(c, "PRAGMA page_count")} freelist={Q(c, "PRAGMA freelist_count")}");
        try
        {
            using var cmd = c.CreateCommand();
            cmd.CommandText = "SELECT d.name, m.type, m.tbl_name, SUM(d.pgsize) FROM dbstat d LEFT JOIN sqlite_master m ON m.name = d.name GROUP BY d.name ORDER BY 4 DESC";
            using var rd = cmd.ExecuteReader();
            Console.WriteLine("  name | type | table | MB");
            while (rd.Read())
            {
                var mb = rd.GetInt64(3) / 1048576.0;
                if (mb >= 0.05) Console.WriteLine($"  {rd.GetString(0)} | {(rd.IsDBNull(1) ? "?" : rd.GetString(1))} | {(rd.IsDBNull(2) ? "" : rd.GetString(2))} | {mb:F1}");
            }
        }
        catch (SqliteException e) { Console.WriteLine($"  dbstat not available in this SQLite build ({e.Message}); use the sqlite3 CLI"); }
        using (var cmd = c.CreateCommand())
        {
            cmd.CommandText = "SELECT name FROM sqlite_master WHERE type='table' AND name NOT LIKE 'sqlite_%' AND sql NOT LIKE 'CREATE VIRTUAL%' ORDER BY name";
            var tables = new List<string>();
            using (var rd = cmd.ExecuteReader()) while (rd.Read()) tables.Add(rd.GetString(0));
            Console.WriteLine("  rows: " + string.Join(", ", tables.Select(t => $"{t}={Q(c, $"SELECT count(*) FROM \"{t}\"")}").Where(s => !s.EndsWith("=0"))));
        }
        Console.WriteLine($"  checkpoint commits={Q(c, "SELECT count(*) FROM Commits WHERE IsSnapshotCheckpoint")}, root snapshots={Q(c, "SELECT count(*) FROM Snapshots WHERE IsRoot")}");
    }

    static object? Q(SqliteConnection c, string sql) { using var cmd = c.CreateCommand(); cmd.CommandText = sql; return cmd.ExecuteScalar(); }
    static void Exec(SqliteConnection c, string sql) { using var cmd = c.CreateCommand(); cmd.CommandText = sql; cmd.ExecuteNonQuery(); }

    static async Task<Commit[]> ReadCommits(string file, IServiceProvider sp)
    {
        var sw = Stopwatch.StartNew();
        await using var f = File.OpenRead(file);
        var commits = await JsonSerializer.DeserializeAsync<Commit[]>(f, Svc.SyncJson(sp)) ?? throw new InvalidDataException(file);
        Console.WriteLine($"  read {Path.GetFileName(file)} ({new FileInfo(file).Length / 1048576.0:F1} MB, {commits.Length} commits): {sw.ElapsedMilliseconds} ms");
        return commits;
    }

    /// local: none | before (50 local edits older than the batch) | after (50 local edits newer than the batch, so a rewind)
    public static async Task Import(string db, string batchFile, string local)
    {
        var meta = JsonSerializer.Deserialize<Meta>(await File.ReadAllTextAsync(Path.Combine(Path.GetDirectoryName(Path.GetFullPath(batchFile))!, "meta.json")))!;
        var (sp, scope, api) = await Open(db);
        await api.CountEntries(); await api.GetEntries(new QueryOptions(Count: 50)).ToArrayAsync();
        var isOld = Path.GetFileName(batchFile).Contains("old");
        if (local != "none")
        {
            var batchEnd = isOld ? meta.OldEnd : meta.DayEnd;
            var batchStart = isOld ? meta.OldStart : meta.DayStart;
            Svc.Clock.Now = DateTimeOffset.FromUnixTimeSeconds(local == "after" ? batchEnd + 3600 : batchStart - 3600);
            var sw = Stopwatch.StartNew();
            var targets = (await api.GetEntries(new QueryOptions(Count: 400, Offset: 100)).ToArrayAsync()).SelectMany(e => e.Senses.Take(1)).Take(50).ToArray();
            for (var i = 0; i < targets.Length; i++)
            {
                Svc.Clock.Now = Svc.Clock.Now.AddSeconds(30);
                await api.UpdateSense(targets[i].EntryId, targets[i].Id, new UpdateObjectInput<Sense>().Set(s => s.Gloss["pt"], $"local {i}"));
            }
            Console.WriteLine($"  {targets.Length} local edits through UpdateSense ({local} the batch): {sw.ElapsedMilliseconds} ms");
        }
        var commits = await ReadCommits(batchFile, sp);
        // NODELETES=1: drop the delete commits, to show what deletes cost
        if (Environment.GetEnvironmentVariable("NODELETES") == "1")
        {
            commits = [.. commits.Where(c => !c.ChangeEntities.Any(ce => ce.Change.GetType().Name.StartsWith("DeleteChange")))];
            Console.WriteLine($"  NODELETES: {commits.Length} commits left");
        }
        var oldest = commits.MinBy(c => c.CompareKey)!;
        var dbPath = Path.GetFullPath(db);
        // what AddCommits will replay: everything after the newest checkpoint before the oldest incoming commit
        var iso = oldest.DateTime.UtcDateTime.ToString("yyyy-MM-dd HH:mm:ss");
        var resumeTime = QueryString(dbPath, $"SELECT max(DateTime) FROM Commits WHERE IsSnapshotCheckpoint AND DateTime < '{iso}'");
        var existingToReplay = resumeTime is null ? Svc.Scalar(dbPath, "select count(*) from Commits") : Svc.Scalar(dbPath, $"SELECT count(*) FROM Commits WHERE DateTime > '{resumeTime}'");
        var snapsBefore = Svc.Scalar(dbPath, "select count(*) from Snapshots");
        Console.WriteLine($"  oldest incoming {iso}, resume checkpoint {resumeTime ?? "none"}, existing commits after it ~{existingToReplay} (approximate: compares to the second)");
        Console.WriteLine($"  before import: {Mem.Report()}");
        ISyncable sync = scope.ServiceProvider.GetRequiredService<DataModel>();
        // SPLIT=n: sync the first n commits (by time) first, to separate first-call warm-up from the steady cost
        if (int.TryParse(Environment.GetEnvironmentVariable("SPLIT"), out var split))
        {
            var ordered = commits.OrderBy(c => c.CompareKey).ToArray();
            await Mem.Time($"  warm-up AddRangeFromSync of the first {split} commits", () => sync.AddRangeFromSync(ordered[..split]));
            commits = ordered[split..];
        }
        var added = await Mem.Time($"  AddRangeFromSync {commits.Length} commits", () => sync.AddRangeFromSync(commits));
        Console.WriteLine($"  added={added.Length} snapshots {snapsBefore} -> {Svc.Scalar(dbPath, "select count(*) from Snapshots")}");
        Console.WriteLine($"  after import: {Mem.Report()}");
        var count = await Mem.Time("  CountEntries after", () => api.CountEntries());
        Console.WriteLine($"  entries={count} end: {Mem.Report()}");
        await scope.DisposeAsync(); await sp.DisposeAsync();
    }

    static string? QueryString(string db, string sql)
    {
        using var c = new SqliteConnection($"Data Source={db}"); c.Open();
        using var cmd = c.CreateCommand(); cmd.CommandText = sql;
        var v = cmd.ExecuteScalar();
        return v is DBNull or null ? null : Convert.ToString(v);
    }

    public static async Task Rebuild(string db)
    {
        var (sp, scope, api) = await Open(db);
        Console.WriteLine($"  after open: {Mem.Report()}");
        var projects = sp.GetRequiredService<CrdtProjectsService>();
        var code = Path.GetFileNameWithoutExtension(db);
        await Mem.Time("  RegenerateHarmonySnapshotsAsync (DataModel.RegenerateSnapshots, includes VACUUM)", () => projects.RegenerateHarmonySnapshotsAsync(code));
        Console.WriteLine($"  after snapshots: {Mem.Report()}");
        await Mem.Time("  RegenerateEntrySearchTableAsync", () => projects.RegenerateEntrySearchTableAsync(code));
        Console.WriteLine($"  after search table: {Mem.Report()}");
        Console.WriteLine($"  entries={await api.CountEntries()} snapshots={Svc.Scalar(Path.GetFullPath(db), "select count(*) from Snapshots")} file {new FileInfo(db).Length / 1048576.0:F1} MB");
        await scope.DisposeAsync(); await sp.DisposeAsync();
    }

    public static async Task Compact(string db)
    {
        var (sp, scope, _) = await Open(db);
        await Mem.Time("  DataModel.CompactDatabase (optimize + VACUUM)", () => scope.ServiceProvider.GetRequiredService<DataModel>().CompactDatabase());
        Console.WriteLine($"  end: {Mem.Report()} file {new FileInfo(db).Length / 1048576.0:F1} MB");
        await scope.DisposeAsync(); await sp.DisposeAsync();
    }

    /// What the server hands a client with no commits: DataModel.GetChanges against an empty sync state.
    public static async Task ExportAll(string db, string outFile)
    {
        var (sp, scope, _) = await Open(db);
        var changes = await Mem.Time("  GetChanges(empty sync state)", () => scope.ServiceProvider.GetRequiredService<DataModel>().GetChanges(new SyncState(new Dictionary<Guid, long>())));
        await using (var f = File.Create(outFile)) await JsonSerializer.SerializeAsync(f, changes.MissingFromClient, Svc.SyncJson(sp));
        Console.WriteLine($"  wrote {changes.MissingFromClient.Length} commits, {new FileInfo(outFile).Length / 1048576.0:F1} MB; {Mem.Report()}");
        await scope.DisposeAsync(); await sp.DisposeAsync();
    }

    /// A new device: empty project, then one AddRangeFromSync with every commit, as SyncService does for a download.
    public static async Task Fresh(string dir, string allFile)
    {
        Directory.CreateDirectory(dir);
        await using var sp = Svc.Build(dir);
        var sw = Stopwatch.StartNew();
        var project = await sp.GetRequiredService<CrdtProjectsService>().CreateProject(new("Fresh", Svc.Code));
        await using var scope = sp.CreateAsyncScope();
        await scope.ServiceProvider.OpenCrdtProject(project);
        Console.WriteLine($"  empty project created: {sw.ElapsedMilliseconds} ms; {Mem.Report()}");
        var commits = await ReadCommits(allFile, sp);
        Console.WriteLine($"  before AddRangeFromSync: {Mem.Report()}");
        ISyncable sync = scope.ServiceProvider.GetRequiredService<DataModel>();
        await Mem.Time($"  AddRangeFromSync {commits.Length} commits (includes the VACUUM after a first sync)", () => sync.AddRangeFromSync(commits));
        Console.WriteLine($"  after: {Mem.Report()}");
        commits = null;
        Console.WriteLine($"  entries={await scope.ServiceProvider.GetRequiredService<IMiniLcmApi>().CountEntries()} file {new FileInfo(project.DbPath).Length / 1048576.0:F1} MB");
    }

    /// Honest public path: one edit per commit through CrdtMiniLcmApi, single client id.
    public static async Task ApiSample(string db, int n)
    {
        var (sp, scope, api) = await Open(db);
        var entries = await api.GetEntries(new QueryOptions(Count: 2000)).ToArrayAsync();
        var pos = await api.GetPartsOfSpeech().Select(p => p.Id).ToArrayAsync();
        var r = new Random(7); var w = new Words(r);
        Svc.Clock.Now = DateTimeOffset.FromUnixTimeSeconds(1900000000);
        var senses = entries.SelectMany(e => e.Senses).ToList();
        var counts = new Dictionary<string, (int n, long ms)>();
        var sw = Stopwatch.StartNew();
        for (var i = 0; i < n; i++)
        {
            Svc.Clock.Now = Svc.Clock.Now.AddSeconds(r.Next(20, 120));
            var s = senses[r.Next(senses.Count)];
            var ex = s.ExampleSentences.Count > 0 ? s.ExampleSentences[r.Next(s.ExampleSentences.Count)] : null;
            var op = Stopwatch.StartNew();
            string kind;
            switch (r.Next(100))
            {
                case < 30: kind = "gloss"; await api.UpdateSense(s.EntryId, s.Id, new UpdateObjectInput<Sense>().Set(x => x.Gloss["en"], w.Phrase(1, 3))); break;
                case < 50: kind = "definition"; await api.UpdateSense(s.EntryId, s.Id, new UpdateObjectInput<Sense>().Set(x => x.Definition["en"], new RichString(w.Phrase(5, 15), "en"))); break;
                case < 60: kind = "lexeme"; await api.UpdateEntry(s.EntryId, new UpdateObjectInput<Entry>().Set(x => x.LexemeForm["seh"], w.Phrase(1, 4))); break;
                case < 75 when ex is not null: kind = "example"; await api.UpdateExampleSentence(s.EntryId, s.Id, ex.Id, new UpdateObjectInput<ExampleSentence>().Set(x => x.Sentence["seh"], new RichString(w.Phrase(5, 12), "seh"))); break;
                case < 80: kind = "pos"; await api.SetSensePartOfSpeech(s.Id, pos[r.Next(pos.Length)]); break;
                case < 88: kind = "new sense"; await api.CreateSense(s.EntryId, new Sense { Id = Guid.NewGuid(), Gloss = { ["en"] = w.Phrase(1, 3) } }); break;
                case < 93: kind = "new example"; await api.CreateExampleSentence(s.EntryId, s.Id, new ExampleSentence { Id = Guid.NewGuid(), Sentence = { ["seh"] = new RichString(w.Phrase(5, 12), "seh") } }); break;
                case < 99: kind = "gloss pt"; await api.UpdateSense(s.EntryId, s.Id, new UpdateObjectInput<Sense>().Set(x => x.Gloss["pt"], w.Phrase(1, 3))); break;
                default: kind = "delete example"; if (ex is not null) { await api.DeleteExampleSentence(s.EntryId, s.Id, ex.Id); s.ExampleSentences.Remove(ex); } break;
            }
            var c = counts.GetValueOrDefault(kind); counts[kind] = (c.n + 1, c.ms + op.ElapsedMilliseconds);
            if ((i + 1) % 500 == 0) Console.WriteLine($"  {i + 1} edits, {(i + 1) / sw.Elapsed.TotalSeconds:F1} commits/s, {Mem.Report()}");
        }
        Console.WriteLine($"api sample: {n} edits in {sw.ElapsedMilliseconds} ms = {n / sw.Elapsed.TotalSeconds:F1} commits/s");
        foreach (var (k, (cn, ms)) in counts.OrderByDescending(kv => kv.Value.n)) Console.WriteLine($"  {k}: {cn} x, avg {(double)ms / cn:F1} ms");
        await scope.DisposeAsync(); await sp.DisposeAsync();
    }
}
