using System.Security.Cryptography;
using LoroCs;

/// Stub server: stores opaque update blobs keyed by (peer, counter range) read from the blob header. Never loads a document.
sealed class RelayServer
{
    public sealed record Row(ulong Peer, int Start, int End, string Hash, byte[] Bytes);
    public readonly List<Row> Rows = [];
    public readonly Dictionary<ulong, int> Vv = new();
    public int Duplicates, Gaps, Conflicts;

    /// Returns the counter the server expects next from that peer.
    public int Push(byte[] blob)
    {
        var (start, end, _, _, _, _, _) = LoroMethods.DecodeImportBlobMeta(blob, false);
        var (s, e) = (start.ToHashmap(), end.ToHashmap());
        if (e.Count != 1) throw new InvalidOperationException("clients push their own changes only");
        var peer = e.Keys.Single(); var from = s.GetValueOrDefault(peer); var to = e[peer];
        var known = Vv.GetValueOrDefault(peer); var hash = Convert.ToHexString(SHA256.HashData(blob));
        if (from > known) Gaps++;
        else if (from == known) { Rows.Add(new(peer, from, to, hash, blob)); Vv[peer] = to; }
        else if (Rows.Any(r => r.Peer == peer && r.Start == from && r.End == to && r.Hash == hash)) Duplicates++;
        else Conflicts++; // same counters, different bytes: two installs share a replica id
        return Vv.GetValueOrDefault(peer);
    }
    public List<byte[]> Pull(Dictionary<ulong, int> clientVv) => Rows.Where(r => r.End > clientVv.GetValueOrDefault(r.Peer)).Select(r => r.Bytes).ToList();
}

static class Relay
{
    sealed class Client : LocalUpdateCallback
    {
        public readonly Project P; public readonly List<byte[]> Outbox = []; public readonly Subscription Sub; public int Pending;
        public Client(ulong peer, byte[]? snapshot = null)
        {
            P = new Project(new LoroDoc()); if (snapshot is not null) P.Doc.Import(snapshot);
            P.Doc.SetPeerId(peer); Sub = P.Doc.SubscribeLocalUpdate(this);
        }
        public void OnLocalUpdate(byte[] update) => Outbox.Add(update);
        public ulong Peer => P.Doc.PeerId();
        public int LocalEnd => P.Doc.OplogVv().ToHashmap().GetValueOrDefault(Peer);

        public void Sync(RelayServer server, Random r, bool faults)
        {
            var expected = server.Vv.GetValueOrDefault(Peer);
            foreach (var b in Faulty(Outbox, r, faults)) expected = server.Push(b);
            Outbox.Clear();
            // The reply says what the server has from us; resend the rest as one blob.
            if (expected < LocalEnd && (!faults || r.Next(4) != 0))
                server.Push(P.Doc.ExportUpdatesInRange([new IdSpan(Peer, new CounterSpan(expected, LocalEnd))]));
            foreach (var b in Faulty(server.Pull(P.Doc.OplogVv().ToHashmap()), r, faults))
            {
                var (_, pending) = P.Doc.Import(b);
                if (pending is { Count: > 0 }) Pending++;
            }
        }
    }

    static List<byte[]> Faulty(List<byte[]> blobs, Random r, bool faults)
    {
        if (!faults) return [.. blobs];
        var res = blobs.Where(_ => r.Next(5) != 0).ToList();          // 20% lost
        res.AddRange(blobs.Where(_ => r.Next(5) == 0).ToArray());     // 20% duplicated
        r.Shuffle(System.Runtime.InteropServices.CollectionsMarshal.AsSpan(res));
        return res;
    }

    static long _t = 1735689600;
    static void RandomEdit(Client c, Random r)
    {
        var e = $"E{r.Next(5)}"; var s = $"S{r.Next(15)}";
        switch (r.Next(6))
        {
            case 0: c.P.Set("Entry", e, ("LexemeForm/seh", $"w{r.Next(1000)}")); break;
            case 1: c.P.Set("Sense", s, ("EntryId", e), ("Order", r.NextDouble())); break;
            case 2: c.P.Set("Sense", s, ("DeletedAt", r.Next(2) == 0 ? "x" : null)); break;
            case 3: c.P.Set("Entry", e, ("DeletedAt", r.Next(3) == 0 ? "x" : null)); break;
            default: c.P.Set("Sense", s, ($"Gloss/{(r.Next(2) == 0 ? "en" : "pt")}", $"g{r.Next(1000)}")); break;
        }
        c.P.Commit(_t += 30);
    }

    public static void Run(int seeds)
    {
        int ok = 0, gaps = 0, dups = 0, conflicts = 0, pendings = 0, maxFinalRounds = 0; long blobs = 0;
        for (var seed = 0; seed < seeds; seed++)
        {
            var r = new Random(seed); var server = new RelayServer();
            var clients = Enumerable.Range(0, 4).Select(i => new Client((ulong)(i + 1))).ToArray();
            for (var round = 0; round < 30; round++)
                foreach (var c in clients)
                {
                    for (var n = r.Next(0, 6); n > 0; n--) RandomEdit(c, r);
                    if (r.Next(3) != 0) c.Sync(server, r, faults: true); // offline a third of the time
                }
            var finalRounds = 0;
            while (finalRounds < 50 && !clients.All(c => Same(c.P.Doc.OplogVv().ToHashmap(), server.Vv))) { finalRounds++; foreach (var c in clients) c.Sync(server, r, faults: true); }
            // Reference: a doc that gets every stored blob once, in server order.
            using var reference = new Project(new LoroDoc());
            foreach (var row in server.Rows) reference.Doc.Import(row.Bytes);
            var want = new View(reference).Canon;
            if (finalRounds < 50 && clients.All(c => new View(c.P).Canon == want)) ok++;
            gaps += server.Gaps; dups += server.Duplicates; conflicts += server.Conflicts; pendings += clients.Sum(c => c.Pending); blobs += server.Rows.Count;
            maxFinalRounds = Math.Max(maxFinalRounds, finalRounds);
            foreach (var c in clients) { c.Sub.Dispose(); c.P.Dispose(); }
        }
        Console.WriteLine($"{(ok == seeds ? "PASS" : "FAIL")} relay with lost, duplicated and reordered blobs: {ok}/{seeds} runs converged to the reference; " +
                          $"stored blobs={blobs}, server refused gaps={gaps}, ignored duplicates={dups}, false conflict flags={conflicts}, imports left pending then healed={pendings}, worst catch-up={maxFinalRounds} sync rounds");
        CopiedReplica();
    }

    static bool Same(Dictionary<ulong, int> a, Dictionary<ulong, int> b) => a.Count == b.Count && a.All(kv => b.GetValueOrDefault(kv.Key) == kv.Value);

    static void CopiedReplica()
    {
        var r = new Random(1); var server = new RelayServer();
        var a = new Client(1); var b = new Client(2);
        for (var i = 0; i < 5; i++) RandomEdit(a, r);
        a.Sync(server, r, false); b.Sync(server, r, false);
        var copy = new Client(1, a.P.Doc.ExportSnapshot()); // project folder copied to another machine, replica id included
        for (var i = 0; i < 3; i++) { RandomEdit(a, r); RandomEdit(copy, r); }
        a.Sync(server, r, false);
        var before = server.Conflicts;
        copy.Outbox.ForEach(blob => server.Push(blob));
        Console.WriteLine($"{(server.Conflicts > before ? "PASS" : "FAIL")} copied replica id, server side: {server.Conflicts - before} of {copy.Outbox.Count} blobs from the copy flagged as conflicting (same counters, different bytes), none stored");

        Console.WriteLine($"  import of the copy's blob into the original: {Try(() => a.P.Doc.Import(copy.Outbox[0]))}");
        b.Sync(server, r, false);
        var viewBefore = new View(b.P).Canon;
        Console.WriteLine($"  import of the copy's blob into a third device that already has the original's ops: {Try(() => b.P.Doc.Import(copy.Outbox[0]))}; state changed={new View(b.P).Canon != viewBefore}");
        var fresh1 = new Client(3, null); var fresh2 = new Client(4, null);
        string order1 = Try(() => { foreach (var row in server.Rows) fresh1.P.Doc.Import(row.Bytes); foreach (var x in copy.Outbox) fresh1.P.Doc.Import(x); });
        string order2 = Try(() => { foreach (var row in server.Rows.Where(x => x.Start < 5 || x.Peer != 1)) fresh2.P.Doc.Import(row.Bytes); foreach (var x in copy.Outbox) fresh2.P.Doc.Import(x); foreach (var row in server.Rows) fresh2.P.Doc.Import(row.Bytes); });
        Console.WriteLine($"  two devices that get original-then-copy vs copy-then-original: [{order1}] vs [{order2}]; same state={new View(fresh1.P).Canon == new View(fresh2.P).Canon}");
    }

    static string Try(Action f) { try { f(); return "no error"; } catch (Exception e) { return $"{e.GetType().Name}: {e.Message.Split('\n')[0]}"; } }
    static string Try(Func<ImportStatus> f) => Try(() => { var (ok, pending) = f(); if (pending is { Count: > 0 }) throw new Exception("pending"); });
}
