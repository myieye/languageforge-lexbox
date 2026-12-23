using LoroCs;
using LoroCs.Extensions;

static class Hard
{
    sealed class Outbox : LocalUpdateCallback { public readonly List<byte[]> Blobs = []; public void OnLocalUpdate(byte[] update) => Blobs.Add(update); }

    sealed record Case(string Name, Action<Project> Setup, Action<Project>[] Concurrent, Func<View, string?> Check, Action<Project>? Then = null, Func<View, string?>? CheckThen = null);

    static long _t = 1735689600;
    static void W(Project p, string type, string id, params (string, object?)[] f) { p.Set(type, id, f); p.Commit(_t += 60); }

    public static void Run(int seeds)
    {
        Case[] cases =
        [
            new("a) sense moved to another entry while edited elsewhere",
                p => { W(p, "Entry", "E1"); W(p, "Entry", "E2"); W(p, "Sense", "S", ("EntryId", "E1"), ("Order", 1.0), ("Gloss/en", "old")); },
                [p => W(p, "Sense", "S", ("EntryId", "E2"), ("Order", 1.0)), p => W(p, "Sense", "S", ("Gloss/en", "new"))],
                v => v.Canon == "E1: \nE2: S[en=new]\n" ? null : v.Canon),
            new("b) entry deleted while a sense is added",
                p => { W(p, "Entry", "E1"); W(p, "Sense", "S1", ("EntryId", "E1"), ("Order", 1.0), ("Gloss/en", "one")); },
                [p => W(p, "Entry", "E1", ("DeletedAt", "now")), p => W(p, "Sense", "S2", ("EntryId", "E1"), ("Order", 2.0), ("Gloss/en", "two"))],
                v => v.Canon == "" && v.Senses.ContainsKey("S2") ? null : v.Canon,
                p => W(p, "Entry", "E1", ("DeletedAt", null)),
                v => v.Canon == "E1: S1[en=one], S2[en=two]\n" ? null : v.Canon),
            new("c) concurrent inserts into an ordered list",
                p => { W(p, "Entry", "E1"); W(p, "Sense", "S1", ("EntryId", "E1"), ("Order", 1.0)); W(p, "Sense", "S2", ("EntryId", "E1"), ("Order", 2.0)); },
                [p => W(p, "Sense", "A", ("EntryId", "E1"), ("Order", 1.5)), p => W(p, "Sense", "B", ("EntryId", "E1"), ("Order", 1.5)), p => W(p, "Sense", "C", ("EntryId", "E1"), ("Order", 3.0))],
                v => string.Join(',', v.SensesByEntry["E1"]) == "S1,A,B,S2,C" ? null : v.Canon),
            new("d) per-writing-system fields",
                p => { W(p, "Entry", "E1"); W(p, "Sense", "S", ("EntryId", "E1"), ("Order", 1.0), ("Gloss/en", "old"), ("Gloss/pt", "velho")); },
                [p => W(p, "Sense", "S", ("Gloss/en", "en-from-0")), p => W(p, "Sense", "S", ("Gloss/pt", "pt-from-1")), p => W(p, "Sense", "S", ("Gloss/en", "en-from-2"))],
                v => v.Canon is "E1: S[en=en-from-0 pt=pt-from-1]\n" or "E1: S[en=en-from-2 pt=pt-from-1]\n" ? null : v.Canon),
            new("d2) same GUID created on two devices at once",
                p => W(p, "Entry", "E1"),
                [p => W(p, "Sense", "S", ("EntryId", "E1"), ("Order", 1.0), ("Gloss/en", "en")), p => W(p, "Sense", "S", ("EntryId", "E1"), ("Order", 1.0), ("Gloss/pt", "pt"))],
                v => v.Canon == "E1: S[en=en pt=pt]\n" ? null : v.Canon),
            new("e) merge entry A into B while a sense is added to A",
                p => { W(p, "Entry", "A"); W(p, "Entry", "B"); W(p, "Sense", "SA", ("EntryId", "A"), ("Order", 1.0)); W(p, "Sense", "SB", ("EntryId", "B"), ("Order", 1.0)); },
                [p => { p.Set("Sense", "SA", ("EntryId", "B"), ("Order", 2.0)); p.Set("Entry", "A", ("MergedInto", "B"), ("DeletedAt", "now")); p.Commit(_t += 60); },
                 p => W(p, "Sense", "SNew", ("EntryId", "A"), ("Order", 2.5))],
                v => v.Canon == "B: SB[], SA[], SNew[]\n" ? null : v.Canon),
            new("f) cycle in a part-of-speech tree (parent-id fields, broken at read time)",
                p => { W(p, "Pos", "P1"); W(p, "Pos", "P2"); W(p, "Pos", "P3", ("ParentId", "P2")); },
                [p => W(p, "Pos", "P1", ("ParentId", "P3")), p => W(p, "Pos", "P2", ("ParentId", "P1"))],
                v => v.Canon == "pos P1 -> root\npos P2 -> P1\npos P3 -> P2\n" ? null : v.Canon),
            new("h) long-offline device edits the same field",
                p => { W(p, "Entry", "E1"); W(p, "Sense", "S", ("EntryId", "E1"), ("Order", 1.0), ("Gloss/en", "old")); },
                [p => { for (var i = 0; i < 20; i++) W(p, "Sense", "S", ("Gloss/pt", $"busy{i}")); W(p, "Sense", "S", ("Gloss/en", "online-earlier-by-wall-clock")); },
                 p => W(p, "Sense", "S", ("Gloss/en", "offline-later-by-wall-clock"))],
                v => v.Canon.Contains("en=online-earlier") ? null : v.Canon),
        ];

        foreach (var c in cases)
        {
            var fails = new HashSet<string>(); var outcomes = new HashSet<string>();
            for (var seed = 0; seed < seeds; seed++)
            {
                var r = new Random(seed);
                var reps = new Project[3]; var boxes = new Outbox[3]; var subs = new Subscription[3];
                for (var i = 0; i < 3; i++) { reps[i] = new Project(new LoroDoc()); reps[i].Doc.SetPeerId((ulong)r.NextInt64(1, long.MaxValue)); }
                c.Setup(reps[0]);
                var snap = reps[0].Doc.ExportSnapshot();
                for (var i = 1; i < 3; i++) reps[i].Doc.Import(snap);
                for (var i = 0; i < 3; i++) { boxes[i] = new Outbox(); subs[i] = reps[i].Doc.SubscribeLocalUpdate(boxes[i]); }
                for (var i = 0; i < c.Concurrent.Length; i++) c.Concurrent[i](reps[i]);
                Deliver(r, reps, boxes);
                Verify(c.Check);
                if (c.Then is not null) { c.Then(reps[r.Next(3)]); Deliver(r, reps, boxes); Verify(c.CheckThen!); }
                foreach (var s in subs) s.Dispose();
                foreach (var p in reps) p.Dispose();

                void Verify(Func<View, string?> check)
                {
                    var views = reps.Select(p => new View(p)).ToArray();
                    if (views.Any(v => v.Canon != views[0].Canon)) fails.Add("replicas differ:\n" + string.Join("---\n", views.Select(v => v.Canon)));
                    if (!reps.All(p => p.Doc.OplogVv().Eq(reps[0].Doc.OplogVv()))) fails.Add("version vectors differ");
                    outcomes.Add(views[0].Canon.Trim().Replace("\n", " | "));
                    if (check(views[0]) is { } bad) fails.Add("unexpected view:\n" + bad);
                }
            }
            Console.WriteLine($"{(fails.Count == 0 ? "PASS" : "FAIL")} {c.Name} ({seeds} random orders; outcomes: {string.Join("  OR  ", outcomes)})");
            foreach (var f in fails.Take(2)) Console.WriteLine("    " + f.Replace("\n", "\n    "));
        }
        TreeCycle(seeds);
    }

    /// Every replica gets every other replica's per-commit blobs, shuffled, with duplicates.
    static void Deliver(Random r, Project[] reps, Outbox[] boxes)
    {
        for (var to = 0; to < reps.Length; to++)
        {
            var blobs = Enumerable.Range(0, reps.Length).Where(i => i != to).SelectMany(i => boxes[i].Blobs).ToList();
            blobs.AddRange(blobs.Where(_ => r.Next(3) == 0).ToArray());
            r.Shuffle(System.Runtime.InteropServices.CollectionsMarshal.AsSpan(blobs));
            foreach (var b in blobs) reps[to].Doc.Import(b);
        }
    }

    static void TreeCycle(int seeds)
    {
        var outcomes = new HashSet<string>(); var fails = 0;
        for (var seed = 0; seed < seeds; seed++)
        {
            var r = new Random(seed);
            var a = new LoroDoc(); a.SetPeerId((ulong)r.NextInt64(1, long.MaxValue));
            var ta = a.GetTree("pos".ToLoroContainerIdLike());
            var n1 = ta.Create(new TreeParentId.Root()); var n2 = ta.Create(new TreeParentId.Root()); a.Commit();
            var b = new LoroDoc(); b.SetPeerId((ulong)r.NextInt64(1, long.MaxValue)); b.Import(a.ExportSnapshot());
            var tb = b.GetTree("pos".ToLoroContainerIdLike());
            var (va, vb) = (a.OplogVv(), b.OplogVv());
            ta.Mov(n1, new TreeParentId.Node(n2)); a.Commit();
            tb.Mov(n2, new TreeParentId.Node(n1)); b.Commit();
            var (ua, ub) = (a.ExportUpdates(va), b.ExportUpdates(vb));
            if (r.Next(2) == 0) { a.Import(ub); b.Import(ua); b.Import(ua); } else { b.Import(ua); a.Import(ub); a.Import(ub); }
            string Shape(LoroTree t) => $"n1->{P(t.Parent(n1))} n2->{P(t.Parent(n2))}";
            string P(TreeParentId p) => p is TreeParentId.Node(var id) ? (id == n1 ? "n1" : "n2") : "root";
            var (sa, sb) = (Shape(ta), Shape(tb));
            if (sa != sb || sa is not ("n1->n2 n2->root" or "n1->root n2->n1")) fails++;
            outcomes.Add(sa);
        }
        Console.WriteLine($"{(fails == 0 ? "PASS" : "FAIL")} f2) cycle in a LoroTree (engine refuses one move) ({seeds} runs; outcomes: {string.Join("  OR  ", outcomes)})");
    }
}
