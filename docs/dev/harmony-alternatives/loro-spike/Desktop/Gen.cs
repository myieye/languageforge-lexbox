using LoroCs;

/// Synthetic project: entries with 2 senses and 3 examples each, then a concurrent edit history.
static class Gen
{
    const long T0 = 1735689600; // 2025-01-01
    public static void Run(string dir, int entries, int edits)
    {
        Directory.CreateDirectory(dir);
        var r = new Random(42); var w = new Words(r);
        var entryIds = new List<string>(); var senseIds = new List<string>(); var exIds = new List<string>();
        var pos = Enumerable.Range(0, 12).Select(_ => Guid.NewGuid().ToString()).ToArray();

        var baseP = new Project(new LoroDoc()); baseP.Doc.SetPeerId(1);
        Mem.Time($"create {entries} entries", () =>
        {
            for (var e = 0; e < entries; e++)
            {
                var eid = NewId(r); entryIds.Add(eid);
                baseP.Set("Entry", eid, ("LexemeForm/seh", w.Word()), ("CitationForm/seh", r.Next(4) == 0 ? w.Word() : null), ("Note/en", r.Next(5) == 0 ? w.Phrase(3, 10) : null), ("MorphType", "stem"));
                for (var s = 0; s < 2; s++)
                {
                    var sid = NewId(r); senseIds.Add(sid);
                    baseP.Set("Sense", sid, ("EntryId", eid), ("Order", (double)(s + 1)), ("Gloss/en", w.Phrase(1, 3)), ("Gloss/pt", w.Phrase(1, 3)), ("Definition/en", w.Phrase(5, 15)), ("PartOfSpeechId", pos[r.Next(pos.Length)]), ("SemanticDomains", $"{r.Next(1, 10)}.{r.Next(1, 10)}.{r.Next(1, 10)}"));
                    var nx = s == 0 ? 2 : 1;
                    for (var x = 0; x < nx; x++)
                    {
                        var xid = NewId(r); exIds.Add(xid);
                        baseP.Set("Example", xid, ("SenseId", sid), ("Order", (double)(x + 1)), ("Sentence/seh", w.Phrase(5, 12)), ("Translation/en", w.Phrase(5, 12)), ("Reference", r.Next(3) == 0 ? w.Word() : null));
                    }
                }
            }
            baseP.Commit(T0);
        });
        Console.WriteLine($"objects={entryIds.Count + senseIds.Count + exIds.Count} ops={baseP.Doc.LenOps()} changes={baseP.Doc.LenChanges()} {Mem.Report()}");
        Save(dir, "base.loro", Mem.Time("export base snapshot", baseP.Doc.ExportSnapshot));
        if (edits == 0) return;

        const int writers = 4, peersPerWriter = 5, perRound = 250;
        var rounds = edits / (writers * perRound);
        var ws = new Project[writers]; var sent = new VersionVector[writers]; var clock = new long[writers];
        for (var i = 0; i < writers; i++) { ws[i] = i == 0 ? baseP : new Project(baseP.Doc.Fork()); sent[i] = ws[i].Doc.OplogVv(); clock[i] = T0 + 3600; }
        long day = 0; byte[]? midFrontiers = null;
        Mem.Time($"{rounds * writers * perRound} edits by {writers * peersPerWriter} peers", () =>
        {
            for (var round = 0; round < rounds; round++)
            {
                var newSenses = new List<string>(); var newEx = new List<string>();
                for (var i = 0; i < writers; i++)
                {
                    var p = ws[i];
                    p.Doc.SetPeerId((ulong)(100 + i * peersPerWriter + r.Next(peersPerWriter)));
                    for (var n = 0; n < perRound; n++) { Edit(p, r, w, entryIds, senseIds, exIds, newSenses, newEx, pos); clock[i] += r.Next(20, 120); p.Commit(clock[i]); }
                }
                var blobs = new byte[writers][];
                for (var i = 0; i < writers; i++) { blobs[i] = ws[i].Doc.ExportUpdates(sent[i]); }
                for (var i = 0; i < writers; i++) for (var j = 0; j < writers; j++) if (i != j) ws[j].Doc.Import(blobs[i]);
                for (var i = 0; i < writers; i++) { sent[i].Dispose(); sent[i] = ws[i].Doc.OplogVv(); }
                senseIds.AddRange(newSenses); exIds.AddRange(newEx);
                if (round == rounds / 2) midFrontiers = ws[0].Doc.OplogFrontiers().Encode();
            }
        });
        var d0 = ws[0].Doc;
        Console.WriteLine($"ops={d0.LenOps()} changes={d0.LenChanges()} peers={d0.OplogVv().ToHashmap().Count} converged={Enumerable.Range(1, writers - 1).All(i => ws[i].Doc.OplogVv().Eq(d0.OplogVv()))} {Mem.Report()}");
        Save(dir, "full.loro", Mem.Time("export full snapshot", d0.ExportSnapshot));
        Save(dir, "shallow.loro", Mem.Time("export shallow snapshot", () => d0.ExportShallowSnapshot(d0.OplogFrontiers())));
        Save(dir, "updates.bin", Mem.Time("export all updates", () => d0.ExportUpdates(new VersionVector())));
        File.WriteAllBytes(Path.Combine(dir, "mid.frontiers"), midFrontiers!);

        // One more "day" from two other devices, for the import test.
        var before = ws[1].Doc.OplogVv();
        for (var i = 1; i <= 2; i++)
        {
            ws[i].Doc.SetPeerId((ulong)(100 + i * peersPerWriter));
            for (var n = 0; n < 500; n++) { Edit(ws[i], r, w, entryIds, senseIds, exIds, [], [], pos); clock[i] += r.Next(20, 120); ws[i].Commit(clock[i]); }
        }
        ws[1].Doc.Import(ws[2].Doc.ExportUpdates(before));
        Save(dir, "day.bin", ws[1].Doc.ExportUpdates(before));
        _ = day;
    }

    static string NewId(Random r) { var b = new byte[16]; r.NextBytes(b); return new Guid(b).ToString(); }
    static string Pick(Random r, List<string> l) => l[r.Next(l.Count)];
    static void Save(string dir, string name, byte[] bytes) { File.WriteAllBytes(Path.Combine(dir, name), bytes); Console.WriteLine($"  {name}: {bytes.Length / 1048576.0:F1} MB"); }

    static void Edit(Project p, Random r, Words w, List<string> entries, List<string> senses, List<string> exs, List<string> newSenses, List<string> newEx, string[] pos)
    {
        switch (r.Next(100))
        {
            case < 30: p.Set("Sense", Pick(r, senses), (r.Next(2) == 0 ? "Gloss/en" : "Gloss/pt", w.Phrase(1, 3))); break;
            case < 50: p.Set("Sense", Pick(r, senses), ("Definition/en", w.Phrase(5, 15))); break;
            case < 60: p.Set("Entry", Pick(r, entries), (r.Next(2) == 0 ? "LexemeForm/seh" : "Note/en", w.Phrase(1, 4))); break;
            case < 75: p.Set("Example", Pick(r, exs), (r.Next(2) == 0 ? "Sentence/seh" : "Translation/en", w.Phrase(5, 12))); break;
            case < 80: p.Set("Sense", Pick(r, senses), ("PartOfSpeechId", pos[r.Next(pos.Length)])); break;
            case < 88: { var id = NewId(r); newSenses.Add(id); p.Set("Sense", id, ("EntryId", Pick(r, entries)), ("Order", 3 + r.NextDouble()), ("Gloss/en", w.Phrase(1, 3)), ("Definition/en", w.Phrase(5, 15)), ("PartOfSpeechId", pos[r.Next(pos.Length)])); break; }
            case < 93: { var id = NewId(r); newEx.Add(id); p.Set("Example", id, ("SenseId", Pick(r, senses)), ("Order", 3 + r.NextDouble()), ("Sentence/seh", w.Phrase(5, 12)), ("Translation/en", w.Phrase(5, 12))); break; }
            case < 96: p.Set("Sense", Pick(r, senses), ("EntryId", Pick(r, entries)), ("Order", 5 * r.NextDouble())); break;
            case < 98: p.Set("Sense", Pick(r, senses), ("Order", 5 * r.NextDouble())); break;
            case < 99: p.Set("Sense", Pick(r, senses), ("DeletedAt", "2025")); break;
            default: p.Set("Example", Pick(r, exs), ("DeletedAt", "2025")); break;
        }
    }
}
