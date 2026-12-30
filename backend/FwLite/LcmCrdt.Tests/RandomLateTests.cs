using System.Text;
using LcmCrdt.Changes;
using LcmCrdt.Changes.Entries;
using LcmCrdt.Data;
using LcmCrdt.Utils;
using Microsoft.EntityFrameworkCore;
using MiniLcm.SyncHelpers;
using SIL.Harmony;
using SIL.Harmony.Changes;
using SIL.Harmony.Core;
using Xunit.Abstractions;

namespace LcmCrdt.Tests;

public record Node(DataModel DataModel, IMiniLcmApi Api, IServiceProvider Services)
{
    public T GetService<T>() where T : notnull => Microsoft.Extensions.DependencyInjection.ServiceProviderServiceExtensions.GetRequiredService<T>(Services);
    public async Task<int> CommitCount()
    {
        await using var db = await GetService<IDbContextFactory<LcmCrdtDbContext>>().CreateDbContextAsync();
        return await db.Set<Commit>().CountAsync();
    }
}

public record FieldWorks(IMiniLcmApi Api, Func<Task<int>> Sync);

public class RandomLateTests(ITestOutputHelper output)
{
    public Node? Server { get; init; }
    public FieldWorks? Fw { get; init; }
    private static int Env(string name, int fallback) => int.TryParse(Environment.GetEnvironmentVariable(name), out var v) ? v : fallback;
    private static readonly bool Late = Environment.GetEnvironmentVariable("LATE") != "off";
    private static readonly bool Local = Environment.GetEnvironmentVariable("LOCAL") != "off";
    private static readonly bool Kill = Environment.GetEnvironmentVariable("KILL") != "off";

    private class ClearDates(ISyncable inner) : ISyncable
    {
        public Task<Commit[]> AddRangeFromSync(IEnumerable<Commit> commits) => inner.AddRangeFromSync(commits);
        public Task<SyncState> GetSyncState() => inner.GetSyncState();
        public async Task<ChangesResult<Commit>> GetChanges(SyncState otherHeads)
        {
            var r = await inner.GetChanges(otherHeads);
            foreach (var c in r.MissingFromClient) c.SetSyncDate(null);
            return r;
        }
        public Task<SyncResults> SyncWith(ISyncable remoteModel) => throw new NotSupportedException();
        public Task SyncMany(ISyncable[] remotes) => throw new NotSupportedException();
        public ValueTask<bool> ShouldSync() => inner.ShouldSync();
    }

    private int _wrote;
    private async Task Sync(Node d, Node server, bool kill = false)
    {
        await d.DataModel.SyncWith(new ClearDates(server.DataModel));
        if (kill) return;
        if (Late && (await d.GetService<EntryRestoreService>().RestoreLateParts()).Length is > 0 and var n)
        {
            _wrote += n;
            await d.DataModel.SyncWith(new ClearDates(server.DataModel));
        }
        await d.GetService<SyncRepository>().UpdateSyncDate(DateTimeOffset.UtcNow);
    }

    private async Task LocalSync(Node d, Node host)
    {
        var r = await d.DataModel.SyncWith(new ClearDates(host.DataModel));
        if (!Late) return;
        // the host handles what it got before the joiner hears back
        _wrote += (await host.GetService<EntryRestoreService>().RestoreLateParts([.. r.MissingFromRemote])).Length;
        if ((await d.GetService<EntryRestoreService>().RestoreLateParts([.. r.MissingFromLocal, .. r.MissingFromRemote])).Length > 0)
            await d.DataModel.SyncWith(new ClearDates(host.DataModel));
    }

    [Fact]
    public async Task Histories()
    {
        var totals = new SortedDictionary<string, int>();
        var examples = new Dictionary<string, List<string>>();
        for (var seed = Env("SEED", 1); seed < Env("SEED", 1) + Env("SEEDS", 1); seed++)
        {
            await Run(seed, Env("HIST", 30), Env("STEPS", 14), (kind, text) =>
            {
                totals[kind] = totals.GetValueOrDefault(kind) + 1;
                if (!examples.TryGetValue(kind, out var l)) examples[kind] = l = [];
                if (l.Count < Env("SHOW", 2)) l.Add(text);
            });
        }
        var sb = new StringBuilder($"late={Late} wrote={_wrote}\n");
        foreach (var (k, v) in totals) sb.AppendLine($"{k}: {v}");
        foreach (var (k, v) in examples.Where(e => e.Key.StartsWith('!'))) foreach (var t in v) sb.AppendLine($"--- {k}\n{t}");
        await File.WriteAllTextAsync(Environment.GetEnvironmentVariable("OUT") ?? "/tmp/run/late-rand.txt", sb.ToString());
        output.WriteLine(sb.ToString());
    }

    private static Sense NewSense(string gloss, params ExampleSentence[] examples) => new() { Id = Guid.NewGuid(), Gloss = { ["en"] = gloss }, ExampleSentences = [.. examples] };

    private async Task Run(int seed, int histories, int steps, Action<string, string> report)
    {
        var devices = new List<MiniLcmApiFixture>();
        async Task<Node> Add(Node? server)
        {
            var d = MiniLcmApiFixture.Create(seedWs: server is null);
            devices.Add(d);
            await d.InitializeAsync();
            var node = new Node(d.DataModel, d.Api, d.GetService<IServiceProvider>());
            if (server is not null) await Sync(node, server);
            return node;
        }
        try
        {
            var random = new Random(seed);
            var server = Server ?? await Add(null);
            var words = new List<Guid[]>();
            for (var h = 0; h < histories; h++)
            {
                var ids = new Guid[3];
                for (var i = 0; i < 3; i++)
                    ids[i] = (await server.Api.CreateEntry(new Entry
                    {
                        LexemeForm = { ["en"] = $"h{h}w{i}" },
                        Senses = i == 2 ? [] : [NewSense($"s{i}a", new ExampleSentence { Id = Guid.NewGuid(), Sentence = { ["en"] = new RichString("x", "en") } }), NewSense($"s{i}b")],
                    })).Id;
                if (random.Next(2) == 0) await server.Api.CreateComplexFormComponent(new() { ComplexFormEntryId = ids[0], ComponentEntryId = ids[1] });
                words.Add(ids);
            }
            if (Fw is not null) await Fw.Sync();
            Node[] d = [await Add(server), await Add(server), await Add(server)];
            var logs = words.Select(_ => new StringBuilder()).ToArray();
            void LogAll(string t) { foreach (var l in logs) l.AppendLine(t); }

            for (var step = 0; step < steps; step++)
            {
                var who = random.Next(3);
                var r = random.Next(10);
                if (Fw is not null && r is 4 or 5)
                {
                    LogAll($"  FwHeadless syncs");
                    await Fw.Sync();
                    continue;
                }
                if (Fw is not null && r is 6 or 7)
                {
                    for (var h = 0; h < histories; h++) logs[h].AppendLine("FW " + await Act(Fw.Api, null, words[h], random, step));
                    continue;
                }
                if (r < 4)
                {
                    var kill = Kill && random.Next(6) == 0;
                    if (Local && random.Next(4) == 0)
                    {
                        var host = (who + 1 + random.Next(2)) % 3;
                        LogAll($"  D{who} syncs with D{host}");
                        await LocalSync(d[who], d[host]);
                    }
                    else
                    {
                        LogAll($"  D{who} syncs{(kill ? ", killed after" : "")}");
                        await Sync(d[who], server, kill);
                    }
                    continue;
                }
                for (var h = 0; h < histories; h++) logs[h].AppendLine($"D{who} " + await Act(d[who].Api, id => d[who].GetService<EntryRestoreService>().RestoreEntry(id), words[h], random, step));
            }

            var counts = new List<int>();
            for (var round = 0; round < 5; round++)
            {
                foreach (var x in d) await Sync(x, server);
                if (Fw is not null) { var n = await Fw.Sync(); if (round > 1 && n > 0) report("!FwHeadless still writes", $"seed {seed} round {round}: {n}"); }
                counts.Add(await server.CommitCount());
            }
            report(counts[^1] == counts[2] ? "settled" : "!endless", string.Join(' ', counts));
            if (counts[2] != counts[1]) report("!needs a third round", $"seed {seed} " + string.Join(' ', counts));

            var descriptions = new List<Dictionary<int, string>>();
            foreach (var x in d.Append(server)) descriptions.Add(await Describe(x.Api, words));
            await d[0].DataModel.RegenerateSnapshots();
            descriptions.Add(await Describe(d[0].Api, words));
            if (Fw is not null)
            {
                var fw = await Describe(Fw.Api, words);
                for (var h = 0; h < histories; h++) if (fw[h] != descriptions[^1][h]) report("!FieldWorks differs", $"seed {seed} h{h}\n{logs[h]}\n{descriptions[^1][h]}\n{fw[h]}");
            }
            for (var h = 0; h < histories; h++)
                if (descriptions.Any(x => x[h] != descriptions[0][h])) report("!devices differ", $"seed {seed} h{h}\n{logs[h]}\n" + string.Join("\n", descriptions.Select(x => x[h])));

            await Check(server, words, (h, kind, text) => report(kind, $"seed {seed} h{h}: {text}\n{logs[h]}{descriptions[0][h]}"));
        }
        finally
        {
            foreach (var x in devices) await x.DisposeAsync();
        }
    }

    private static async Task<string> Act(IMiniLcmApi api, Func<Guid, Task>? restore, Guid[] ids, Random random, int step)
    {
        string N(Guid id) => "w" + Array.IndexOf(ids, id);
        var live = new List<Entry>();
        foreach (var id in ids) if (await api.GetEntry(id) is { } e) live.Add(e);
        var dead = ids.Except(live.Select(e => e.Id)).ToArray();
        if (restore is not null && dead.Length > 0 && random.Next(3) == 0)
        {
            var id = dead[random.Next(dead.Length)];
            await restore(id);
            return $"restores {N(id)}";
        }
        if (live.Count == 0) return "nothing";
        var entry = live[random.Next(live.Count)];
        var senses = entry.Senses;
        var sense = senses.Count == 0 ? null : senses[random.Next(senses.Count)];
        var other = live[random.Next(live.Count)];
        switch (random.Next(12))
        {
            case 0 or 1:
                await api.DeleteEntry(entry.Id);
                return $"deletes {N(entry.Id)}";
            case 2 or 3:
                await api.CreateSense(entry.Id, NewSense($"n{step}"));
                return $"adds sense n{step} to {N(entry.Id)}";
            case 4 when sense is not null:
                await api.CreateExampleSentence(entry.Id, sense.Id, new() { Id = Guid.NewGuid(), Sentence = { ["en"] = new RichString($"e{step}", "en") } });
                return $"adds example e{step} to {sense.Gloss["en"]} in {N(entry.Id)}";
            case 5 when sense is not null:
                await api.DeleteSense(entry.Id, sense.Id);
                return $"deletes sense {sense.Gloss["en"]} in {N(entry.Id)}";
            case 6 or 7 when sense is not null && other.Id != entry.Id:
                await api.MoveSense(other.Id, sense.Id, new(other.Senses.LastOrDefault()?.Id, null), MoveKind.Reparent);
                return $"moves sense {sense.Gloss["en"]} from {N(entry.Id)} to {N(other.Id)}";
            case 8 when sense is not null && sense.ExampleSentences.Count > 0 && other.Senses.Count > 0 && other.Senses[0].Id != sense.Id:
                var ex = sense.ExampleSentences[random.Next(sense.ExampleSentences.Count)];
                await api.MoveExampleSentence(other.Id, other.Senses[0].Id, ex.Id, new(null, null), MoveKind.Reparent);
                return $"moves example {ex.Sentence["en"].GetPlainText()} to {other.Senses[0].Gloss["en"]} in {N(other.Id)}";
            case 9 when other.Id != entry.Id && !entry.Components.Any(c => c.ComponentEntryId == other.Id) && !entry.ComplexForms.Any(c => c.ComplexFormEntryId == other.Id):
                var s = other.Senses.Count > 0 && random.Next(3) == 0 ? other.Senses[0] : null;
                try { await api.CreateComplexFormComponent(new() { ComplexFormEntryId = entry.Id, ComponentEntryId = other.Id, ComponentSenseId = s?.Id }); }
                catch (Exception e) { return $"link refused {e.GetType().Name}"; }
                return $"links {N(entry.Id)} has {N(other.Id)} {s?.Gloss["en"]}";
            case 10 when entry.Components.Count > 0:
                var c = entry.Components[0];
                await api.DeleteComplexFormComponent(c);
                return $"removes link {N(entry.Id)} has {N(c.ComponentEntryId)}";
            case 11 when senses.Count > 1:
                await api.MoveSense(entry.Id, senses[0].Id, new(senses[^1].Id, null), MoveKind.Reorder);
                return $"moves sense {senses[0].Gloss["en"]} last in {N(entry.Id)}";
            default: return "nothing";
        }
    }

    private static async Task<Dictionary<int, string>> Describe(IMiniLcmApi api, List<Guid[]> words)
    {
        var result = new Dictionary<int, string>();
        for (var h = 0; h < words.Count; h++)
        {
            var text = new StringBuilder();
            foreach (var id in words[h])
            {
                var e = await api.GetEntry(id);
                text.Append(e is null ? "-" : e.LexemeForm["en"]).Append(": ");
                foreach (var s in e?.Senses ?? []) text.Append(s.Gloss["en"]).Append('[').AppendJoin(',', s.ExampleSentences.Select(x => x.Sentence["en"].GetPlainText())).Append("] ");
                text.AppendJoin(' ', e?.Components.OrderBy(c => c.ComponentEntryId).ThenBy(c => c.ComponentSenseId).Select(c => $"has {c.ComponentHeadword} {c.ComponentSenseId}") ?? []).Append(". ");
            }
            result[h] = text.ToString();
        }
        return result;
    }

    private static bool IsDelete(IChange change) => change.GetType() is { IsGenericType: true } t && t.GetGenericTypeDefinition() == typeof(DeleteChange<>);

    private static async Task Check(Node server, List<Guid[]> words, Action<int, string, string> report)
    {
        await using var db = await server.GetService<IDbContextFactory<LcmCrdtDbContext>>().CreateDbContextAsync();
        var commits = (await db.Set<Commit>().AsNoTracking().Include(c => c.ChangeEntities).ToArrayAsync()).OrderBy(c => c.CompareKey).ToArray();
        var changes = commits.SelectMany(c => c.ChangeEntities.OrderBy(x => x.Index), (c, x) => (Commit: c, x.Change)).ToLookup(x => x.Change.EntityId);
        var wordOf = words.SelectMany((w, h) => w.Select(id => (id, h))).ToDictionary(x => x.id, x => x.h);
        // an automatic commit doesn't undelete the entry
        bool IsAuto(Commit c) => c.IsRestore() && !c.ChangeEntities.Any(x => x.Change is JsonPatchChange<Entry>);

        var senses = new Dictionary<Guid, Sense>();
        foreach (var g in changes)
        {
            if (await server.DataModel.GetLatest<IObjectWithId>(g.Key) is Sense s) senses[g.Key] = s;
        }
        async Task<bool> Live(Guid entryId) => (await server.DataModel.GetLatest<Entry>(entryId)) is { DeletedAt: null };
        bool Restored(Guid entryId) => changes[entryId].Any(c => c.Commit.IsRestore());

        void Part(int h, string kind, IObjectWithId part, bool parentLive, bool parentRestored, string name)
        {
            var own = changes[part.Id].ToArray();
            var deletes = own.Where(c => IsDelete(c.Change)).ToArray();
            var undeletes = own.Where(c => c.Commit.IsRestore() && c.Change.Undeletes()).ToArray();
            if (part.DeletedAt is null && deletes.Length > 0)
            {
                var by = undeletes.LastOrDefault().Commit;
                report(h, $"!{kind} deleted on purpose is back, by {(by is null ? "nobody" : IsAuto(by) ? "the automatic step" : "a user's restore")}", name);
            }
            if (part.DeletedAt is null && deletes.Length == 0 && parentLive) report(h, $"{kind} fine", name);
            if (part.DeletedAt is null && !parentLive) report(h, $"!{kind} lives under a dead word", name);
            if (part.DeletedAt is not null && deletes.Length == 0 && parentLive)
                report(h, parentRestored ? $"!{kind} missing in a restored word" : $"{kind} missing in a word that wasn't restored", name);
        }

        foreach (var s in senses.Values)
        {
            if (!wordOf.TryGetValue(s.EntryId, out var h)) continue;
            Part(h, "sense", s, await Live(s.EntryId), Restored(s.EntryId), s.Gloss["en"]);
            var moves = changes[s.Id].Where(c => c.Change is MoveSenseToEntryChange).ToArray();
            var users = moves.Where(m => !m.Commit.IsRestore()).ToArray();
            if (users.Length > 0 && s.DeletedAt is null && ((MoveSenseToEntryChange)users[^1].Change).EntryId != s.EntryId)
                report(h, $"!sense isn't where a user moved it last, by {(IsAuto(moves[^1].Commit) ? "the automatic step" : "a user's restore")}", s.Gloss["en"]);
        }
        foreach (var g in changes)
        {
            var o = await server.DataModel.GetLatest<IObjectWithId>(g.Key);
            if (o is ExampleSentence e && senses.TryGetValue(e.SenseId, out var s) && wordOf.TryGetValue(s.EntryId, out var h))
                Part(h, "example", e, s.DeletedAt is null && await Live(s.EntryId), Restored(s.EntryId), e.Sentence["en"].GetPlainText());
        }
        // links by their ends, as a user sees them
        var links = new List<ComplexFormComponent>();
        foreach (var g in changes) if (await server.DataModel.GetLatest<IObjectWithId>(g.Key) is ComplexFormComponent l && wordOf.ContainsKey(l.ComplexFormEntryId)) links.Add(l);
        foreach (var g in links.GroupBy(l => (l.ComplexFormEntryId, l.ComponentEntryId, l.ComponentSenseId)))
        {
            var h = wordOf[g.Key.ComplexFormEntryId];
            var name = $"w{Array.IndexOf(words[h], g.Key.ComplexFormEntryId)} has w{Array.IndexOf(words[h], g.Key.ComponentEntryId)}";
            var live = g.Where(l => l.DeletedAt is null).ToArray();
            var all = g.SelectMany(l => changes[l.Id]).OrderBy(c => c.Commit.CompareKey).ToArray();
            var lastDelete = all.LastOrDefault(c => IsDelete(c.Change)).Commit;
            if (live.Length > 1) report(h, "!link twice", name);
            if (live.Length > 0 && lastDelete is not null)
            {
                var userAdds = all.Where(c => c.Change is AddEntryComponentChange && !c.Commit.IsRestore()).Select(c => c.Commit).LastOrDefault();
                var add = all.Last(c => c.Change is AddEntryComponentChange).Commit;
                if (userAdds!.CompareKey.CompareTo(lastDelete.CompareKey) < 0) report(h, $"!link removed on purpose is back, by {(IsAuto(add) ? "the automatic step" : add.IsRestore() ? "a user's restore" : "nobody")}", name);
            }
            if (live.Length == 0 && lastDelete is null && await Live(g.Key.ComplexFormEntryId) && await Live(g.Key.ComponentEntryId)
                && (g.Key.ComponentSenseId is not { } sid || senses[sid] is { DeletedAt: null }))
            {
                var loop = links.Any(l => l.DeletedAt is null && l.ComponentEntryId == g.Key.ComplexFormEntryId);
                var restored = Restored(g.Key.ComplexFormEntryId) || Restored(g.Key.ComponentEntryId);
                report(h, loop ? "link dropped, maybe a loop" : restored ? "!link missing" : "link missing, not restored", name);
            }
            else if (live.Length > 0) report(h, "link fine", name);
        }
    }
}
