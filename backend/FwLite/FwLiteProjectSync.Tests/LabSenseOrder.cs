using System.Text.RegularExpressions;
using FwDataMiniLcmBridge.Api;
using FwLiteProjectSync.Tests.Fixtures;
using LcmCrdt;
using MiniLcm;
using LexCore.Sync;
using MiniLcm.Models;
using MiniLcm.SyncHelpers;
using SIL.LCModel;
using SIL.LCModel.Infrastructure;
using Xunit.Abstractions;

namespace FwLiteProjectSync.Tests;

public class LabSenseOrder(ITestOutputHelper output) : IAsyncLifetime
{
    private readonly SyncFixture _fixture = new();
    private FwDataMiniLcmApi Fw => _fixture.FwDataApi;
    private CrdtMiniLcmApi Crdt => _fixture.CrdtApi;
    public Task InitializeAsync() => _fixture.InitializeAsync();
    public Task DisposeAsync() => _fixture.DisposeAsync();

    static string Name(ILexSense s) => s.Gloss.AnalysisDefaultWritingSystem.Text;
    static string Tree(IEnumerable<ILexSense> l) => string.Join(",", l.Select(s => Name(s) + (s.SensesOS.Count == 0 ? "" : $"({Tree(s.SensesOS)})")));
    string Tree(Guid e) => Tree(Fw.EntriesRepository.GetObject(e).SensesOS);
    async Task<string> CrdtFlat(Guid e) => string.Join(",", (await Crdt.GetEntry(e))!.Senses.Select(s => s.Gloss["en"]));
    static string Flat(string tree) => string.Join(",", Regex.Matches(tree, @"\w+").Select(m => m.Value));

    async Task<Guid> Create(string tree, Dictionary<string, Guid> ids, bool sortedIds = false)
    {
        var entry = await Fw.CreateEntry(new Entry { LexemeForm = { { "en", $"entry {Guid.NewGuid()}" } } });
        UndoableUnitOfWorkHelper.DoUsingNewOrCurrentUOW("a", "b", Fw.Cache.ServiceLocator.ActionHandler, () =>
        {
            var owners = new Stack<ILcmOwningSequence<ILexSense>>([Fw.EntriesRepository.GetObject(entry.Id).SensesOS]);
            foreach (var token in Regex.Matches(tree, @"\w+|[()]").Select(m => m.Value))
            {
                if (token == "(") owners.Push(owners.Peek().Last().SensesOS);
                else if (token == ")") owners.Pop();
                else
                {
                    var s = Fw.Cache.ServiceLocator.GetInstance<ILexSenseFactory>().Create(ids[token] = sortedIds ? new Guid(token[^1] + Guid.NewGuid().ToString()[1..]) : Guid.NewGuid());
                    owners.Peek().Add(s);
                    s.Gloss.set_String(Fw.Cache.DefaultAnalWs, token);
                }
            }
        });
        return entry.Id;
    }
    Task<SyncResult> Sync(ProjectSnapshot s) => Task.Run(() => _fixture.SyncService.Sync(Crdt, Fw, s)).WaitAsync(TimeSpan.FromSeconds(60));

    // tree in FieldWorks; one drag in FW Lite: sense, to right below previous, or "-" for the top
    [Theory]
    [InlineData("a,c(d)", "c", "-")]
    [InlineData("a(b),c(d),e", "c", "-")]
    [InlineData("a,b,c(d)", "c", "-")]
    [InlineData("a,c(d)", "a", "c")]
    [InlineData("a,c(d),e", "a", "c")]
    [InlineData("a,c(d),e", "c", "e")]
    [InlineData("p(a)", "a", "-")]
    [InlineData("p(a,b)", "a", "-")]
    [InlineData("p(a,b)", "b", "-")]
    [InlineData("x,p(a)", "a", "x")]
    [InlineData("x,p(a),y", "a", "x")]
    [InlineData("x,p(a,b),y", "a", "x")]
    [InlineData("x,p(a,b),y", "p", "a")]
    [InlineData("p(a)", "p", "a")]
    [InlineData("c(d),a", "c", "a")]
    [InlineData("c(d),a,b", "c", "a")]
    public async Task OneDrag(string tree, string moved, string below)
    {
        var ids = new Dictionary<string, Guid>();
        var e = await Create(tree, ids);
        await _fixture.SyncService.Import(Crdt, Fw);
        var snap = await _fixture.RegenerateAndGetSnapshot();
        var l = (await Crdt.GetEntry(e))!.Senses.Select(s => s.Id).ToList(); l.Remove(ids[moved]);
        var i = below == "-" ? 0 : l.IndexOf(ids[below]) + 1;
        await Crdt.MoveSense(e, ids[moved], new BetweenPosition(i == 0 ? null : l[i - 1], i == l.Count ? null : l[i]));
        var line = $"@@ {tree}: {moved} below {below}; wanted {await CrdtFlat(e)}";
        for (var n = 1; n <= 4; n++)
        {
            try { var r = await Sync(snap); line += $" | sync {n}: Lite {await CrdtFlat(e)} FW {Tree(e)} changes {r.CrdtChanges}/{r.FwdataChanges}"; }
            catch (Exception x) { line += $" | sync {n}: {x.GetType().Name}"; break; }
            snap = await _fixture.RegenerateAndGetSnapshot();
        }
        output.WriteLine(line);
    }

    // moves on both sides before one sync; nobody touches s0
    [Fact]
    public async Task SharedPosition()
    {
        var all = new List<(Guid E, Dictionary<string, Guid> Ids)>();
        for (var i = 0; i < 20; i++) { var ids = new Dictionary<string, Guid>(); all.Add((await Create("s2(s1(s0)),s3", ids, sortedIds: Env("SORTED", 0) == 1), ids)); }
        await _fixture.SyncService.Import(Crdt, Fw);
        var snap = await _fixture.RegenerateAndGetSnapshot();
        foreach (var (e, ids) in all)
        {
            await Crdt.MoveSense(e, ids["s1"], new BetweenPosition(null, ids["s2"]));
            UndoableUnitOfWorkHelper.DoUsingNewOrCurrentUOW("a", "b", Fw.Cache.ServiceLocator.ActionHandler, () =>
                Fw.SenseRepository.GetObject(ids["s3"]).SensesOS.Insert(0, Fw.SenseRepository.GetObject(ids["s2"])));
        }
        var lines = all.Select(_ => "").ToArray();
        for (var n = 1; n <= 4; n++)
        {
            var r = await SyncLong(snap); snap = await _fixture.RegenerateAndGetSnapshot();
            for (var i = 0; i < all.Count; i++) lines[i] += $" | {n}: FW {Tree(all[i].E)} Lite {await CrdtFlat(all[i].E)}";
            output.WriteLine($"@@ sync {n}: {r}");
        }
        foreach (var g in lines.GroupBy(l => l)) output.WriteLine($"@@ {g.Count()} x{g.Key}");
    }

    async Task<string> Orders(Guid e) => string.Join(",", (await Crdt.GetEntry(e))!.Senses.Select(s => s.Gloss["en"] + "=" + s.Order));
    static List<string> Trees(int n) // every tree of n senses, named a, b, c, ... in flat order
    {
        var result = new List<string>();
        void Build(int[] depth, int i)
        {
            if (i == n)
            {
                var sb = new System.Text.StringBuilder("a");
                for (var j = 1; j < n; j++)
                {
                    if (depth[j] > depth[j - 1]) sb.Append('(');
                    else { sb.Append(')', depth[j - 1] - depth[j]); sb.Append(','); }
                    sb.Append((char)('a' + j));
                }
                result.Add(sb.Append(')', depth[n - 1]).ToString());
                return;
            }
            for (var d = 0; d <= depth[i - 1] + 1; d++) { depth[i] = d; Build(depth, i + 1); }
        }
        Build(new int[n], 1);
        return result;
    }
    static Dictionary<string, string> Parents(IEnumerable<ILexSense> all) => all.ToDictionary(Name, s => s.Owner is ILexSense p ? Name(p) : "");

    // every tree of 2 to 5 senses, every single drag, in real syncs
    [Fact]
    public async Task EveryDrag()
    {
        var cases = new List<(Guid Entry, string Tree, string Drag, string Want, string Moved, Dictionary<string, string> Parents)>();
        var plan = new List<(Guid Entry, string Tree, Dictionary<string, Guid> Ids, string Moved, int To)>();
        for (var n = 2; n <= 5; n++) foreach (var tree in Trees(n)) for (var m = 0; m < n; m++) for (var to = 0; to < n; to++)
        {
            if (to == m) continue;
            var ids = new Dictionary<string, Guid>();
            plan.Add((await Create(tree, ids), tree, ids, ((char)('a' + m)).ToString(), to));
        }
        await _fixture.SyncService.Import(Crdt, Fw);
        var snap = await _fixture.RegenerateAndGetSnapshot();
        foreach (var (e, tree, ids, moved, to) in plan)
        {
            var parents = Parents(Fw.EntriesRepository.GetObject(e).AllSenses);
            var l = ids.Values.ToList(); l.Remove(ids[moved]);
            await Crdt.MoveSense(e, ids[moved], new BetweenPosition(to == 0 ? null : l[to - 1], to == l.Count ? null : l[to]));
            cases.Add((e, tree, $"{moved} to {to}", await CrdtFlat(e), moved, parents));
        }
        var r1 = await SyncLong(snap); snap = await _fixture.RegenerateAndGetSnapshot();
        var after1 = new Dictionary<Guid, (string Lite, string Fw)>();
        foreach (var c in cases) after1[c.Entry] = (await CrdtFlat(c.Entry), Tree(c.Entry));
        var r2 = await SyncLong(snap); snap = await _fixture.RegenerateAndGetSnapshot();
        var r3 = await SyncLong(snap);
        var tally = new SortedDictionary<string, List<string>>();
        foreach (var c in cases)
        {
            var (lite, fw) = after1[c.Entry];
            var (lite2, fw2) = (await CrdtFlat(c.Entry), Tree(c.Entry));
            var nested = c.Parents.Values.Any(p => p != "");
            var key = !nested ? "no subsenses: " : "with subsenses: ";
            key += lite2 == c.Want ? "order kept" : lite2 == Flat(c.Tree) ? "DRAG UNDONE at sync 2" : "order corrected at sync 2";
            if (lite != c.Want || fw2 != fw || lite2 != Flat(fw2)) key += " UNEXPECTED";
            var now = Parents(Fw.EntriesRepository.GetObject(c.Entry).AllSenses);
            if (now.Any(x => x.Key != c.Moved && x.Value != c.Parents[x.Key])) key += ", another sense got a new parent";
            if (!tally.TryGetValue(key, out var list)) tally[key] = list = [];
            list.Add($"{c.Tree}: {c.Drag}, wanted {c.Want}, FW {fw2}, Lite {lite2}");
        }
        output.WriteLine($"@@ {cases.Count} drags. sync 1 {r1}, sync 2 {r2}, sync 3 {r3}");
        foreach (var (k, v) in tally) output.WriteLine($"@@ {k}: {v.Count}\n   " + string.Join("\n   ", v.Take(6)));
        r3.Should().Be(new SyncResult(0, 0));
    }
    Task<SyncResult> SyncLong(ProjectSnapshot s) => Task.Run(() => _fixture.SyncService.Sync(Crdt, Fw, s)).WaitAsync(TimeSpan.FromMinutes(6));

    static int Env(string n, int d) => int.TryParse(Environment.GetEnvironmentVariable(n), out var v) ? v : d;

    // moves within entries on both sides at once, over several rounds: does it always settle, and equal?
    [Fact]
    public async Task BothSides()
    {
        var stats = new int[8];
        for (var seed = Env("FROM", 1); seed < Env("FROM", 1) + Env("SEEDS", 1); seed++)
        {
            var random = new Random(seed);
            var entries = new List<Guid>();
            for (var i = 0; i < 100; i++) { var n = random.Next(2, 9); var d = 0; entries.Add(await Create(RandomTree(n), [])); string RandomTree(int c) { var sb = new System.Text.StringBuilder("s0"); for (var j = 1; j < c; j++) { var nd = random.Next(0, d + 2); if (nd > d) sb.Append('('); else { sb.Append(')', d - nd); sb.Append(','); } d = nd; sb.Append("s" + j); } return sb.Append(')', d).ToString(); } }
            if (seed == Env("FROM", 1)) await _fixture.SyncService.Import(Crdt, Fw);
            var snap = await _fixture.RegenerateAndGetSnapshot();
            if (seed != Env("FROM", 1)) { await SyncLong(snap); snap = await _fixture.RegenerateAndGetSnapshot(); }
            for (var round = 0; round < Env("ROUNDS", 6); round++)
            {
                var gap = random.Next(2) == 0; // edit again before the second sync, or after it settled
                var start = new List<string>(); foreach (var e in entries) start.Add(Tree(e) + " | " + await Orders(e));
                var log = new string[entries.Count];
                foreach (var e in entries)
                {
                    var at = entries.IndexOf(e);
                    if (random.Next(3) > 0) for (var k = random.Next(1, 4); k > 0; k--)
                    {
                        var l = (await Crdt.GetEntry(e))!.Senses.Select(s => s.Id).ToList(); var s = l[random.Next(l.Count)]; l.Remove(s); var i = random.Next(l.Count + 1);
                        await Crdt.MoveSense(e, s, new BetweenPosition(i == 0 ? null : l[i - 1], i == l.Count ? null : l[i]));
                        log[at] += ", Lite " + await Orders(e);
                    }
                    if (random.Next(3) == 0)
                    {
                        var x = Fw.EntriesRepository.GetObject(e); var s = x.AllSenses[random.Next(x.AllSenses.Count)];
                        ILcmOwningSequence<ILexSense>[] places = [x.SensesOS, .. x.AllSenses.Except(s.AllSenses).Select(q => q.SensesOS)]; var p = places[random.Next(places.Length)];
                        UndoableUnitOfWorkHelper.DoUsingNewOrCurrentUOW("a", "b", Fw.Cache.ServiceLocator.ActionHandler, () => p.Insert(random.Next(p.Count + 1), s));
                        log[at] += ", FieldWorks " + Tree(e);
                    }
                }
                await SyncLong(snap); snap = await _fixture.RegenerateAndGetSnapshot(); stats[0]++;
                if (gap) continue;
                var diff = 0; foreach (var e in entries) if (await CrdtFlat(e) != Flat(Tree(e))) diff++;
                stats[1] += entries.Count; stats[2] += diff;
                var trees = entries.Select(Tree).ToArray();
                var liteBefore = new List<string>(); foreach (var e in entries) liteBefore.Add(await Orders(e));
                var r2 = await SyncLong(snap); snap = await _fixture.RegenerateAndGetSnapshot();
                for (var j = 0; j < entries.Count; j++) if (Tree(entries[j]) != trees[j]) output.WriteLine($"@@   start [{start[j]}]{log[j]}\n@@   after sync 1: FW {trees[j]}, Lite {liteBefore[j]}\n@@   after sync 2: FW {Tree(entries[j])}, Lite {await Orders(entries[j])}");
                if (r2.FwdataChanges != 0 || !entries.Select(Tree).SequenceEqual(trees)) { stats[3]++; output.WriteLine($"@@ seed {seed} round {round}: sync 2 changed FieldWorks: {r2}"); }
                var r3 = await SyncLong(snap); var first3 = r3; var syncs = 3;
                while (r3 != new SyncResult(0, 0) && syncs < 12) { snap = await _fixture.RegenerateAndGetSnapshot(); r3 = await SyncLong(snap); syncs++; }
                snap = await _fixture.RegenerateAndGetSnapshot(); stats[6] = Math.Max(stats[6], syncs); r3 = first3;
                if (r3 != new SyncResult(0, 0)) { stats[4]++; output.WriteLine($"@@ seed {seed} round {round}: sync 3 not empty: {r3}"); }
                foreach (var e in entries) if (await CrdtFlat(e) != Flat(Tree(e))) stats[5]++;
            }
        }
        output.WriteLine($"@@ rounds {stats[0]}, entries checked {stats[1]}, different after sync 1: {stats[2]}, sync 2 changed FieldWorks: {stats[3]}, sync 3 not empty: {stats[4]}, different once quiet: {stats[5]}, most syncs until an empty one: {stats[6]}");
        (stats[3] + stats[4] + stats[5]).Should().Be(0);
    }
}
