using System.Diagnostics;
using LoroCs;
using Microsoft.Data.Sqlite;

static class Measure
{
    static Project Load(string file)
    {
        var sw = Stopwatch.StartNew();
        var bytes = File.ReadAllBytes(file);
        var read = sw.ElapsedMilliseconds;
        var doc = new LoroDoc();
        doc.Import(bytes);
        Console.WriteLine($"open {Path.GetFileName(file)} ({bytes.Length / 1048576.0:F1} MB): read file {read} ms, import {sw.ElapsedMilliseconds - read} ms, total {sw.ElapsedMilliseconds} ms");
        return new Project(doc);
    }

    public static void Open(string file)
    {
        using var p = Load(file);
        Console.WriteLine($"  after open: {Mem.Report()}");
        var n = Mem.Time("  first state read (Entry count)", () => p.Root("Entry").Len());
        if (!Project.Flat) Mem.Time("  read one sense", () => { using var s = p.Root("Sense"); var k = s.Keys()[0]; using var v = s.Get(k); using var m = v.AsLoroMap(); return m.GetValue(); });
        Console.WriteLine($"  entries={n} ops={p.Doc.LenOps()} changes={p.Doc.LenChanges()} shallow={p.Doc.IsShallow()}");
        Console.WriteLine($"  end: {Mem.Report()}");
    }

    public static void Rebuild(string file, string mode)
    {
        using var p = Load(file);
        var db = Path.Combine(Path.GetTempPath(), $"loro-spike-{Guid.NewGuid():N}.sqlite");
        var total = Stopwatch.StartNew();
        using (var c = new SqliteConnection($"Data Source={db}"))
        {
            c.Open();
            Exec(c, """
                PRAGMA journal_mode=WAL; PRAGMA synchronous=NORMAL;
                CREATE TABLE Entry(Id TEXT PRIMARY KEY, LexemeForm TEXT, CitationForm TEXT, Note TEXT, MorphType TEXT, DeletedAt TEXT) WITHOUT ROWID;
                CREATE TABLE Sense(Id TEXT PRIMARY KEY, EntryId TEXT, "Order" REAL, GlossEn TEXT, GlossPt TEXT, Definition TEXT, PartOfSpeechId TEXT, SemanticDomains TEXT, DeletedAt TEXT) WITHOUT ROWID;
                CREATE TABLE Example(Id TEXT PRIMARY KEY, SenseId TEXT, "Order" REAL, Sentence TEXT, Translation TEXT, Reference TEXT, DeletedAt TEXT) WITHOUT ROWID;
                CREATE VIRTUAL TABLE Search USING fts5(EntryId UNINDEXED, Headword, Gloss, Definition);
                """);
            using var tx = c.BeginTransaction();
            var rows = 0;
            rows += Mem.Time("  project Entry", () => Fill(c, tx, p, mode, "Entry", "INSERT INTO Entry VALUES($id,$1,$2,$3,$4,$5)", "LexemeForm/seh", "CitationForm/seh", "Note/en", "MorphType", "DeletedAt"));
            rows += Mem.Time("  project Sense", () => Fill(c, tx, p, mode, "Sense", "INSERT INTO Sense VALUES($id,$1,$2,$3,$4,$5,$6,$7,$8)", "EntryId", "Order", "Gloss/en", "Gloss/pt", "Definition/en", "PartOfSpeechId", "SemanticDomains", "DeletedAt"));
            rows += Mem.Time("  project Example", () => Fill(c, tx, p, mode, "Example", "INSERT INTO Example VALUES($id,$1,$2,$3,$4,$5,$6)", "SenseId", "Order", "Sentence/seh", "Translation/en", "Reference", "DeletedAt"));
            Mem.Time("  indexes + FTS", () => Exec(c, """
                CREATE INDEX IX_Sense_Entry ON Sense(EntryId); CREATE INDEX IX_Example_Sense ON Example(SenseId); CREATE INDEX IX_Entry_Lexeme ON Entry(LexemeForm);
                INSERT INTO Search SELECT e.Id, coalesce(e.CitationForm, e.LexemeForm), group_concat(s.GlossEn, '; '), group_concat(s.Definition, '; ')
                  FROM Entry e LEFT JOIN Sense s ON s.EntryId = e.Id AND s.DeletedAt IS NULL WHERE e.DeletedAt IS NULL GROUP BY e.Id;
                """, tx));
            Mem.Time("  commit", tx.Commit);
            Exec(c, "PRAGMA wal_checkpoint(TRUNCATE)");
            Console.WriteLine($"rebuild ({mode}): {rows} rows in {total.ElapsedMilliseconds} ms, db {new FileInfo(db).Length / 1048576.0:F1} MB");
        }
        Console.WriteLine($"  end: {Mem.Report()}");
        SqliteConnection.ClearAllPools();
        foreach (var f in Directory.GetFiles(Path.GetTempPath(), Path.GetFileName(db) + "*")) File.Delete(f);
    }

    static int Fill(SqliteConnection c, SqliteTransaction tx, Project p, string mode, string type, string sql, params string[] keys)
    {
        using var cmd = c.CreateCommand(); cmd.Transaction = tx; cmd.CommandText = sql;
        var id = cmd.Parameters.Add("$id", SqliteType.Text);
        var ps = keys.Select((_, i) => cmd.Parameters.Add($"${i + 1}", SqliteType.Text)).ToArray();
        cmd.Prepare();
        var n = 0;
        void Row(string key, Dictionary<string, LoroValue> f)
        {
            id.Value = key;
            for (var i = 0; i < keys.Length; i++)
                ps[i].Value = f.TryGetValue(keys[i], out var v) ? v switch { LoroValue.String(var s) => s, LoroValue.Double(var d) => d, _ => DBNull.Value } : DBNull.Value;
            cmd.ExecuteNonQuery(); n++;
        }
        if (mode == "deep") foreach (var (k, f) in p.ReadAll(type)) Row(k, f);
        else
        {
            var root = p.Root(type);
            foreach (var k in root.Keys())
            {
                using var voc = root.Get(k); using var m = voc.AsLoroMap();
                if (m.GetValue() is LoroValue.Map(var f)) Row(k, f);
            }
        }
        return n;
    }

    static void Exec(SqliteConnection c, string sql, SqliteTransaction? tx = null) { using var cmd = c.CreateCommand(); cmd.Transaction = tx; cmd.CommandText = sql; cmd.ExecuteNonQuery(); }

    sealed class Counter : Subscriber { public int Events, Containers; public void OnDiff(DiffEvent e) { Events++; var (_, _, _, d) = e; Containers += d.Length; } }

    public static void ImportDay(string file, string dayFile)
    {
        using var p = Load(file);
        p.Root("Entry").Len();
        Console.WriteLine($"  before import: {Mem.Report()}");
        var counter = new Counter();
        using var sub = p.Doc.SubscribeRoot(counter);
        var day = File.ReadAllBytes(dayFile);
        var changesBefore = p.Doc.LenChanges();
        Mem.Time($"  import day.bin ({day.Length / 1024} KB)", () => p.Doc.Import(day));
        Console.WriteLine($"  changes added={p.Doc.LenChanges() - changesBefore} events={counter.Events} changedContainers={counter.Containers}");
        Console.WriteLine($"  after import: {Mem.Report()}");
    }

    /// Shallow snapshot taken after one device has merged everything and committed once more (single-head frontier).
    public static void Shallow2(string file, string dayFile, string outFile)
    {
        using var p = Load(file);
        p.Doc.SetPeerId(999);
        p.Set("Entry", "00000000-0000-0000-0000-000000000000", ("Note/en", "merge point")); p.Commit(1800000000);
        using var f = p.Doc.OplogFrontiers();
        var bytes = Mem.Time("  export shallow at single head", () => p.Doc.ExportShallowSnapshot(f));
        File.WriteAllBytes(outFile, bytes);
        Console.WriteLine($"  {Path.GetFileName(outFile)}: {bytes.Length / 1048576.0:F1} MB");
        using var q = Load(outFile);
        Console.WriteLine($"  ops={q.Doc.LenOps()} changes={q.Doc.LenChanges()} shallow={q.Doc.IsShallow()}");
        try { var (ok, pending) = q.Doc.Import(File.ReadAllBytes(dayFile)); Console.WriteLine($"  import of older concurrent edits (day.bin): applied peers={ok.Count} pending peers={pending?.Count ?? 0}"); }
        catch (Exception e) { Console.WriteLine($"  import of older concurrent edits (day.bin): {e.GetType().Name}: {e.Message.Split('\n')[0]}"); }
    }

    /// A second device edits on top of the same snapshot; measure importing its edits.
    public static void ImportFresh(string file, int edits, int localEdits)
    {
        var mode = Environment.GetEnvironmentVariable("REMOTE") ?? "one"; // one | two (concurrent devices) | creates
        var blobs = new List<byte[]>();
        for (var dev = 0; dev < (mode == "two" ? 2 : 1); dev++)
        {
            using var other = Load(file);
            other.Doc.SetPeerId((ulong)(777 + dev * 10));
            var before = other.Doc.OplogVv();
            var ids = other.Root("Sense").Keys(); var r = new Random(5 + dev); var w = new Words(r);
            for (var i = 0; i < edits; i++)
            {
                if (mode == "creates" && i % 5 == 0) other.Set("Sense", Guid.NewGuid().ToString(), ("EntryId", "x"), ("Gloss/en", w.Phrase(1, 3)));
                else other.Set("Sense", ids[r.Next(ids.Length)], ("Gloss/en", w.Phrase(1, 3)));
                other.Commit(1800000100 + i * 60);
            }
            blobs.Add(other.Doc.ExportUpdates(before));
        }
        var blob = blobs[0];
        GC.Collect();
        using var p = Load(file);
        p.Doc.SetPeerId(778);
        var mine = p.Root("Sense").Keys();
        for (var i = 0; i < localEdits; i++) { p.Set("Sense", mine[i * 7], ("Gloss/pt", "local")); p.Commit(1800000100 + i * 60); }
        Console.WriteLine($"  before import ({localEdits} unsynced local edits): {Mem.Report()}");
        var counter = new Counter();
        using var sub = p.Doc.SubscribeRoot(counter);
        Mem.Time($"  import {edits} fresh edits ({blob.Length / 1024} KB)", () => p.Doc.Import(blob));
        if (blobs.Count > 1) Mem.Time("  import second device's edits", () => p.Doc.Import(blobs[1]));
        Console.WriteLine($"  events={counter.Events} changedContainers={counter.Containers}");
        Console.WriteLine($"  after import: {Mem.Report()}");
    }

    public static void Checkout(string file, string frontiersFile)
    {
        using var p = Load(file);
        p.Root("Entry").Len();
        Console.WriteLine($"  before checkout: {Mem.Report()}");
        using var f = Frontiers.Decode(File.ReadAllBytes(frontiersFile));
        Mem.Time("  checkout mid-history", () => p.Doc.Checkout(f));
        Console.WriteLine($"  after checkout: {Mem.Report()}");
        Mem.Time("  checkout to latest", p.Doc.CheckoutToLatest);
        Console.WriteLine($"  end: {Mem.Report()}");
    }
}
