using System.Diagnostics;
using System.Text.Json;
using LcmCrdt;
using LcmCrdt.Changes;
using LcmCrdt.Changes.CustomJsonPatches;
using LcmCrdt.Changes.ExampleSentences;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using MiniLcm.Models;
using SIL.Harmony;
using SIL.Harmony.Changes;
using SIL.Harmony.Config;
using SIL.Harmony.Core;
using SystemTextJsonPatch;
using SystemTextJsonPatch.Operations;

sealed record Meta(long DayStart, long DayEnd, long OldStart, long OldEnd, Guid[][] Local);

sealed class Model
{
    public List<Guid> Entries = [], Senses = [], Examples = [];
    public Dictionary<Guid, Guid> Translation = [];
    public Guid[] Pos = [];
}

/// Same shape as loro-spike/Desktop/Gen.cs: base import through the real FW Lite import path, then a concurrent edit history fed in by sync.
static class Gen
{
    const long T0 = 1735689600; // 2025-01-01
    const string ClientVersion = "v2026-12-01-0123abcd";

    public static async Task Run(string dir, int entries, int edits)
    {
        var fullDir = Path.Combine(dir, "full");
        Directory.CreateDirectory(fullDir);
        Directory.CreateDirectory(Path.Combine(dir, "base"));
        var r = new Random(42); var w = new Words(r);
        await using var sp = Svc.Build(fullDir);
        var syncJson = Svc.SyncJson(sp);
        var modelVersion = sp.GetRequiredService<IOptions<HarmonyConfig>>().Value.CurrentModelVersion;

        Svc.Clock.Now = DateTimeOffset.FromUnixTimeSeconds(T0 - 86400);
        var project = await Mem.Time("create project from template (seh, en+pt)", () => sp.GetRequiredService<CrdtProjectsService>()
            .CreateProjectFromTemplate(new("Bench", Svc.Code, Role: UserProjectRole.Manager), "seh", "pt"));
        var db = project.DbPath;
        await using var scope = sp.CreateAsyncScope();
        var api = (CrdtMiniLcmApi)await scope.ServiceProvider.OpenCrdtProject(project);

        var m = new Model();
        var pos = new List<Guid>();
        for (var i = 0; i < 12; i++)
        {
            Svc.Clock.Now = Svc.Clock.Now.AddSeconds(1);
            pos.Add((await api.CreatePartOfSpeech(new PartOfSpeech { Id = NewId(r), Name = { ["en"] = w.Word() } })).Id);
        }
        m.Pos = [.. pos];
        var domains = (await api.GetSemanticDomains().ToArrayAsync()).OrderBy(d => d.Code).ToArray();
        Console.WriteLine($"template: {domains.Length} semantic domains; commits so far {Svc.Scalar(db, "select count(*) from Commits")}");

        var list = new List<Entry>(entries);
        var local = new List<Guid[]>();
        for (var e = 0; e < entries; e++)
        {
            var eid = NewId(r); m.Entries.Add(eid);
            var entry = new Entry { Id = eid, LexemeForm = { ["seh"] = w.Word() }, MorphType = MorphTypeKind.Stem };
            if (r.Next(4) == 0) entry.CitationForm["seh"] = w.Word();
            if (r.Next(5) == 0) entry.Note["en"] = new RichString(w.Phrase(3, 10), "en");
            for (var s = 0; s < 2; s++)
            {
                var sid = NewId(r); m.Senses.Add(sid);
                if (s == 0 && e % 7 == 0 && local.Count < 50) local.Add([eid, sid]);
                var sense = new Sense
                {
                    Id = sid, EntryId = eid,
                    Gloss = { ["en"] = w.Phrase(1, 3), ["pt"] = w.Phrase(1, 3) },
                    Definition = { ["en"] = new RichString(w.Phrase(5, 15), "en") },
                    PartOfSpeechId = pos[r.Next(pos.Count)],
                    SemanticDomains = [domains[r.Next(domains.Length)]],
                };
                var nx = s == 0 ? 2 : 1;
                for (var x = 0; x < nx; x++)
                {
                    var xid = NewId(r); m.Examples.Add(xid);
                    var tid = NewId(r); m.Translation[xid] = tid;
                    sense.ExampleSentences.Add(new ExampleSentence
                    {
                        Id = xid, SenseId = sid,
                        Sentence = { ["seh"] = new RichString(w.Phrase(5, 12), "seh") },
                        Translations = [new Translation { Id = tid, Text = { ["en"] = new RichString(w.Phrase(5, 12), "en") } }],
                        Reference = r.Next(3) == 0 ? new RichString(w.Word(), "seh") : null,
                    });
                }
                entry.Senses.Add(sense);
            }
            list.Add(entry);
        }

        Svc.Clock.Now = DateTimeOffset.FromUnixTimeSeconds(T0);
        var commitsBefore = Svc.Scalar(db, "select count(*) from Commits");
        var swBase = Stopwatch.StartNew();
        await api.BulkCreateEntries(list.ToAsyncEnumerable());
        swBase.Stop();
        var baseCommits = Svc.Scalar(db, "select count(*) from Commits") - commitsBefore;
        var baseChanges = Svc.Scalar(db, "select count(*) from ChangeEntities");
        Console.WriteLine($"base import (BulkCreateEntries): {entries} entries, {m.Entries.Count + m.Senses.Count + m.Examples.Count} objects, {baseCommits} commits in {swBase.ElapsedMilliseconds} ms = {baseCommits / swBase.Elapsed.TotalSeconds:F1} commits/s, {entries / swBase.Elapsed.TotalSeconds:F0} entries/s; total changes in db {baseChanges}; {Mem.Report()}");
        list = null;
        Backup(db, Path.Combine(dir, "base", Svc.Code + ".sqlite"));

        var baseModel = new Model { Entries = [.. m.Entries], Senses = [.. m.Senses], Examples = [.. m.Examples], Translation = m.Translation, Pos = m.Pos };
        ISyncable sync = scope.ServiceProvider.GetRequiredService<DataModel>();
        const int writers = 4, peersPerWriter = 5, perRound = 250;
        var rounds = edits / (writers * perRound);
        var clock = Enumerable.Repeat(T0 + 3600, writers).ToArray();
        var times = new List<long>(edits);
        var swEdits = Stopwatch.StartNew();
        var swSync = new Stopwatch();
        for (var round = 0; round < rounds; round++)
        {
            var newSenses = new List<Guid>(); var newEx = new List<Guid>();
            var batch = new List<Commit>(writers * perRound);
            for (var i = 0; i < writers; i++)
            {
                var peer = 100 + i * peersPerWriter + r.Next(peersPerWriter);
                for (var n = 0; n < perRound; n++)
                {
                    var change = Edit(r, w, m, newSenses, newEx, creates: true);
                    clock[i] += r.Next(20, 120);
                    times.Add(clock[i]);
                    batch.Add(Commits.New(NewId(r), Client(peer), clock[i], change, modelVersion, Metadata(peer)));
                }
            }
            swSync.Start();
            await sync.AddRangeFromSync(batch);
            swSync.Stop();
            m.Senses.AddRange(newSenses); m.Examples.AddRange(newEx);
            // Each writer syncs after the round, and Harmony's hybrid clock then stamps its next commit after everything it
            // received (TakeLatestTime). Without this an edit can predate the create it depends on, which Harmony rejects.
            Array.Fill(clock, clock.Max());
            if ((round + 1) % 10 == 0 || round == rounds - 1)
                Console.WriteLine($"  round {round + 1}/{rounds}: {(round + 1) * writers * perRound} edits, sync {swSync.ElapsedMilliseconds} ms total, {(round + 1) * writers * perRound / swSync.Elapsed.TotalSeconds:F0} commits/s, {Mem.Report()}");
        }
        Console.WriteLine($"edits: {rounds * writers * perRound} commits by {writers * peersPerWriter} client ids in {swEdits.ElapsedMilliseconds} ms wall ({swSync.ElapsedMilliseconds} ms in AddRangeFromSync) = {rounds * writers * perRound / swSync.Elapsed.TotalSeconds:F1} commits/s");

        // One more "day" from two other client ids, all newer than the history above.
        var dayStart = clock.Max() + 86400;
        var day = DayBatch(r, w, m, dayStart, [900, 901], modelVersion);
        await Write(Path.Combine(dir, "day.json"), day, syncJson);
        // The same kind of day, but timestamped inside the last 10,000 commits (a device that was offline). Only base objects, which exist by then.
        times.Sort();
        var oldStart = times.Count > 0 ? times[Math.Max(0, times.Count - 10000)] : dayStart;
        var dayOld = times.Count > 0 ? DayBatch(r, w, baseModel, oldStart, [910, 911], modelVersion) : day;
        if (times.Count > 0) await Write(Path.Combine(dir, "day-old.json"), dayOld, syncJson);
        var meta = new Meta(dayStart, day.Max(c => c.DateTime.ToUnixTimeSeconds()), oldStart, dayOld.Max(c => c.DateTime.ToUnixTimeSeconds()), [.. local]);
        await File.WriteAllTextAsync(Path.Combine(dir, "meta.json"), JsonSerializer.Serialize(meta));
        Console.WriteLine($"day.json {day.Length} commits from {DateTimeOffset.FromUnixTimeSeconds(dayStart):u}; day-old.json {dayOld.Length} commits from {DateTimeOffset.FromUnixTimeSeconds(oldStart):u}");
        Console.WriteLine($"final: commits={Svc.Scalar(db, "select count(*) from Commits")} changes={Svc.Scalar(db, "select count(*) from ChangeEntities")} snapshots={Svc.Scalar(db, "select count(*) from Snapshots")} {Mem.Report()}");
        await scope.DisposeAsync();
        SqliteConnection.ClearAllPools();
        using (var c = new SqliteConnection($"Data Source={db}")) { c.Open(); using var cmd = c.CreateCommand(); cmd.CommandText = "PRAGMA wal_checkpoint(TRUNCATE)"; cmd.ExecuteNonQuery(); }
        SqliteConnection.ClearAllPools();
    }

    static Commit[] DayBatch(Random r, Words w, Model m, long start, int[] peers, int modelVersion)
    {
        var res = new List<Commit>();
        foreach (var peer in peers)
        {
            var clock = start;
            for (var n = 0; n < 400; n++)
            {
                var change = Edit(r, w, m, [], [], creates: true);
                clock += r.Next(20, 120);
                res.Add(Commits.New(NewId(r), Client(peer), clock, change, modelVersion, Metadata(peer)));
            }
        }
        return [.. res];
    }

    static async Task Write(string path, Commit[] commits, JsonSerializerOptions o)
    {
        await using var f = File.Create(path);
        await JsonSerializer.SerializeAsync(f, commits, o);
    }

    static void Backup(string from, string to)
    {
        if (File.Exists(to)) File.Delete(to);
        using var src = new SqliteConnection($"Data Source={from}"); src.Open();
        using var dst = new SqliteConnection($"Data Source={to}"); dst.Open();
        src.BackupDatabase(dst);
        SqliteConnection.ClearPool(dst);
    }

    public static Guid Client(int peer) => new(peer, 0, 0, [0, 0, 0, 0, 0, 0, 0, 1]);
    static CommitMetadata Metadata(int peer) => new() { AuthorName = $"Writer {peer}", AuthorId = $"user-{peer}", ClientVersion = ClientVersion };
    public static Guid NewId(Random r) { var b = new byte[16]; r.NextBytes(b); return new Guid(b); }
    static Guid Pick(Random r, List<Guid> l) => l[r.Next(l.Count)];

    static JsonPatchDocument<T> Patch<T>(string path, object value) where T : class
    {
        var p = new JsonPatchDocument<T>();
        p.Operations.Add(new Operation<T>("replace", path, null, value));
        return p;
    }

    public static IChange Edit(Random r, Words w, Model m, List<Guid> newSenses, List<Guid> newEx, bool creates)
    {
        switch (r.Next(100))
        {
            case < 30: { var s = Pick(r, m.Senses); return new JsonPatchChange<Sense>(s, Patch<Sense>(r.Next(2) == 0 ? "/Gloss/en" : "/Gloss/pt", w.Phrase(1, 3))); }
            case < 50: { var s = Pick(r, m.Senses); return new JsonPatchChange<Sense>(s, Patch<Sense>("/Definition/en", new RichString(w.Phrase(5, 15), "en"))); }
            case < 60:
            {
                var e = Pick(r, m.Entries);
                return r.Next(2) == 0
                    ? new JsonPatchChange<Entry>(e, Patch<Entry>("/LexemeForm/seh", w.Phrase(1, 4)))
                    : new JsonPatchChange<Entry>(e, Patch<Entry>("/Note/en", new RichString(w.Phrase(1, 4), "en")));
            }
            case < 75:
            {
                var x = Pick(r, m.Examples);
                return r.Next(2) == 0
                    ? new JsonPatchExampleSentenceChange(x, Patch<ExampleSentence>("/Sentence/seh", new RichString(w.Phrase(5, 12), "seh")))
                    : new UpdateTranslationChange(x, m.Translation[x], Patch<Translation>("/Text/en", new RichString(w.Phrase(5, 12), "en")));
            }
            case < 80: { var s = Pick(r, m.Senses); return new SetPartOfSpeechChange(s, m.Pos[r.Next(m.Pos.Length)]); }
            case < 88:
            {
                var id = NewId(r); newSenses.Add(id);
                var e = Pick(r, m.Entries);
                var sense = new Sense { Id = id, Order = 3 + r.NextDouble(), Gloss = { ["en"] = w.Phrase(1, 3) }, Definition = { ["en"] = new RichString(w.Phrase(5, 15), "en") }, PartOfSpeechId = m.Pos[r.Next(m.Pos.Length)] };
                return new CreateSenseChange(sense, e);
            }
            case < 93:
            {
                var id = NewId(r); newEx.Add(id);
                var s = Pick(r, m.Senses);
                var tid = NewId(r); m.Translation[id] = tid;
                var ex = new ExampleSentence { Id = id, Order = 3 + r.NextDouble(), Sentence = { ["seh"] = new RichString(w.Phrase(5, 12), "seh") }, Translations = [new Translation { Id = tid, Text = { ["en"] = new RichString(w.Phrase(5, 12), "en") } }] };
                return new CreateExampleSentenceChange(ex, s);
            }
            case < 96: { var s = Pick(r, m.Senses); return new MoveSenseToEntryChange(s, Pick(r, m.Entries), 5 * r.NextDouble()); }
            case < 98: { var s = Pick(r, m.Senses); return new LcmCrdt.Changes.SetOrderChange<Sense>(s, 5 * r.NextDouble()); }
            case < 99: return new DeleteChange<Sense>(Pick(r, m.Senses));
            default: return new DeleteChange<ExampleSentence>(Pick(r, m.Examples));
        }
    }
}
