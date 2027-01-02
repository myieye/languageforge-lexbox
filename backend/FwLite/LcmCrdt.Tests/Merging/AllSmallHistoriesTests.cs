using System.Text.RegularExpressions;
using LcmCrdt.Data;
using LcmCrdt.Merging;
using Microsoft.EntityFrameworkCore;
using SIL.Harmony;
using SIL.Harmony.Changes;
using SIL.Harmony.Core;
using Xunit.Abstractions;

namespace LcmCrdt.Tests.Merging;

/// <summary>
/// Every small history of a merge and late work on the merged word, not random ones: two or three people, one or two fields, each order of writing and of arrival,
/// an app killed around the automatic write, an older app, and a merge whose author never acts (as when the server made it).
/// Each runs with and without <see cref="LateEditsOfMerged"/>, and the two ends are compared text by text.
/// </summary>
/// <remarks>ALL_HISTORIES=1 runs all of them (about 7,000, more than an hour), otherwise every 50th. ALL_HISTORIES_MINUTES stops it early, ALL_HISTORIES_TABLE names a file for the table. ALL_HISTORIES_PART=1/3 runs the first of three parts, for processes side by side.</remarks>
public partial class AllSmallHistoriesTests(ITestOutputHelper output)
{
    public enum Op { MergeBIntoA, UndoMergeOfB, AppendToA, ReplaceInA, NewInB, ChangeB, EmptyB, ShortenB, MergeAIntoB, MergeAIntoC }

    public enum Kill { None, BeforeTheWrite, AfterTheWrite }

    /// <param name="Who">1 Ann, who merges B into A; 2 Ben; 3 Cid</param>
    public record Step(int Who, Op Op);

    /// <param name="Written">offline, in this order</param>
    /// <param name="SyncOrder">then each syncs once, then all once more</param>
    /// <param name="Afterwards">when everybody has everything</param>
    /// <param name="Killed">whose first sync ends early</param>
    public record History(string Group, int People, bool TwoFields, Step[] Written, int[] SyncOrder, Step? Afterwards = null, int Killed = 0, Kill Kill = Kill.None, bool BenHasOldApp = false, bool MergerNeverActs = false)
    {
        public string Ops(int who) => string.Join("+", Written.Where(s => s.Who == who).Select(s => s.Op));
        public override string ToString() => $"{Group}: {string.Join(", ", Written.Select(s => $"{s.Who} {s.Op}"))}; syncs {string.Join("", SyncOrder)}"
            + (Afterwards is null ? "" : $"; then {Afterwards.Who} {Afterwards.Op}") + (Kill == Kill.None ? "" : $"; {Killed} killed {Kill}");
    }

    private static IEnumerable<T[]> Interleaved<T>(params T[][] lists)
    {
        if (lists.All(l => l.Length == 0))
        {
            yield return [];
            yield break;
        }
        for (var i = 0; i < lists.Length; i++)
        {
            if (lists[i].Length == 0) continue;
            T[][] rest = [.. lists.Select((l, at) => at == i ? l[1..] : l)];
            foreach (var tail in Interleaved(rest)) yield return [lists[i][0], .. tail];
        }
    }

    private static IEnumerable<int[]> Orders(int[] people) =>
        people.Length <= 1 ? [people] : people.SelectMany(first => Orders([.. people.Where(p => p != first)]).Select(rest => (int[])[first, .. rest]));

    public static IEnumerable<History> All()
    {
        Op[][] ann = [[Op.MergeBIntoA], [Op.MergeBIntoA, Op.UndoMergeOfB], [Op.MergeBIntoA, Op.AppendToA], [Op.MergeBIntoA, Op.ReplaceInA]];
        Op[][] ben = [[Op.NewInB], [Op.ChangeB], [Op.EmptyB], [Op.ShortenB], [Op.ChangeB, Op.ChangeB], [Op.MergeAIntoB], [Op.MergeAIntoC], [Op.ReplaceInA], [Op.AppendToA]];
        Op[][] cid = [[Op.ChangeB], [Op.ReplaceInA], [Op.AppendToA], [Op.MergeAIntoC]];
        Step?[] afterwards = [null, new(1, Op.UndoMergeOfB), new(2, Op.ReplaceInA)];
        foreach (var a in ann)
        foreach (var b in ben)
        foreach (var written in Interleaved(Steps(1, a), Steps(2, b)))
        foreach (var order in Orders([1, 2]))
        {
            foreach (var twoFields in new[] { false, true })
            foreach (var then in afterwards)
                yield return new(then is null ? "plain" : $"then {then.Op}", 2, twoFields, written, order, then);
            foreach (var killed in new[] { 1, 2 })
            foreach (var kill in new[] { Kill.BeforeTheWrite, Kill.AfterTheWrite })
                yield return new($"killed {kill}", 2, false, written, order, Killed: killed, Kill: kill);
            // An app from before merging can't merge
            if (!b.Any(op => op is Op.MergeAIntoB or Op.MergeAIntoC)) yield return new("Ben has an old app", 2, false, written, order, BenHasOldApp: true);
            yield return new("the merger never acts", 2, false, written, order, MergerNeverActs: true);
        }
        foreach (var a in ann[..2])
        foreach (var b in ben)
        foreach (var c in cid)
        foreach (var written in Interleaved(Steps(1, a), Steps(2, b), Steps(3, c)))
        foreach (var order in Orders([1, 2, 3]))
            yield return new("three people", 3, false, written, order);

        static Step[] Steps(int who, Op[] ops) => [.. ops.Select(op => new Step(who, op))];
    }

    [GeneratedRegex(@"h\d{5}[tg]\d{2}")]
    private static partial Regex Token();

    private static HashSet<string> Tokens(string? text) => [.. Token().Matches(text ?? "").Select(m => m.Value)];

    /// <param name="Shown">how often each text is in a word that isn't merged or deleted, on the server</param>
    /// <param name="AreEqual">all devices show the same</param>
    /// <param name="SecondSyncWrites">another sync of everybody made a commit</param>
    private record End(Dictionary<string, int> Shown, HashSet<string> Typed, HashSet<string> TakenOut, bool AreEqual, bool SecondSyncWrites, List<string> Log)
    {
        public HashSet<string> Gone => [.. Typed.Except(TakenOut).Where(t => !Shown.ContainsKey(t))];
    }

    private sealed class World(bool takesAlong) : IAsyncDisposable
    {
        private readonly List<MiniLcmApiFixture> _devices = [];
        private MiniLcmApiFixture Server => _devices[0];

        public async Task Start()
        {
            for (var i = 0; i < 4; i++)
            {
                var device = MiniLcmApiFixture.Create(seedWs: i == 0);
                _devices.Add(device);
                await device.InitializeAsync();
                if (i > 0) await device.DataModel.SyncWith(Server.DataModel);
            }
        }

        public async ValueTask DisposeAsync()
        {
            foreach (var device in _devices) await device.DisposeAsync();
        }

        private static async Task MarkAsFromOldApp(MiniLcmApiFixture device)
        {
            var clientId = device.GetService<CurrentProjectService>().ProjectData.ClientId;
            await using var db = await device.GetService<IDbContextFactory<LcmCrdtDbContext>>().CreateDbContextAsync();
            var ids = db.Set<Commit>().Where(c => c.ClientId == clientId).Select(c => c.Id);
            await db.Set<ChangeEntity<IChange>>().Where(c => ids.Contains(c.CommitId)).ExecuteUpdateAsync(u => u.SetProperty(c => c.AuthoredModelVersion, LcmCrdtKernel.LateEditsModelVersion - 1));
        }

        /// <summary>Here the commits that the server has get the date, and after a sync that ended it has all of them</summary>
        private static async Task Dated(MiniLcmApiFixture device)
        {
            await using var db = await device.GetService<IDbContextFactory<LcmCrdtDbContext>>().CreateDbContextAsync();
            await device.GetService<SyncRepository>().UpdateSyncDate(DateTimeOffset.UtcNow, await db.Set<Commit>().AsNoTracking().Select(c => c.Id).ToArrayAsync());
        }

        public async Task<End> Run(History history, int number)
        {
            var count = 0;
            HashSet<string> typed = [], takenOut = [];
            List<string> log = [];
            string NewText()
            {
                var text = $"h{number:D5}t{count++:D2}";
                typed.Add(text);
                return text;
            }

            var ops = history.Written.Select(s => s.Op).ToArray();
            Guid[] words = [Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid()], senses = [Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid()];
            for (var i = 0; i < 3; i++)
            {
                // The merged word has no text where somebody writes its first one, and two words where somebody takes one away
                var text = i != 1 ? NewText() : ops.Contains(Op.NewInB) ? "" : ops.Contains(Op.ShortenB) ? NewText() + " " + NewText() : NewText();
                var entry = new Entry { Id = words[i], LexemeForm = { ["en"] = "w" + number + "ABC"[i] } };
                if (text != "") entry.Note["en"] = new RichString(text, "en");
                if (history.TwoFields) entry.Senses = [new() { Id = senses[i], Gloss = text == "" ? new() : new() { ["en"] = text.Replace("t", "g") } }];
                await Server.Api.CreateEntry(entry);
            }
            if (history.TwoFields) typed.UnionWith(typed.Select(t => t.Replace("t", "g")).ToArray());
            foreach (var device in _devices.Skip(1)) await device.DataModel.SyncWith(Server.DataModel);
            foreach (var device in _devices.Skip(1)) await Dated(device);

            foreach (var step in history.Written) await Do(step);
            var kill = history.Kill;
            foreach (var who in history.SyncOrder)
            {
                await Sync(who, who == history.Killed ? kill : Kill.None);
            }
            for (var who = 1; who <= history.People; who++) await Sync(who);
            if (history.Afterwards is { } afterwards) await Do(afterwards);
            for (var round = 0; round < 2; round++)
            {
                for (var who = 1; who <= history.People; who++) await Sync(who);
            }

            var states = new List<string>();
            Dictionary<string, int> shown = [];
            foreach (var device in _devices)
            {
                var state = "";
                foreach (var id in words)
                {
                    var entry = await device.Api.GetEntry(id);
                    state += $"{"ABC"[Array.IndexOf(words, id)]}: {Note(entry)} | {string.Join(" / ", entry?.Senses.Select(s => Gloss(s)) ?? [])}\n";
                }
                states.Add(state);
            }
            foreach (var text in Token().Matches(states[0]).Select(m => m.Value)) shown[text] = shown.GetValueOrDefault(text) + 1;
            log.Add(states[0].Replace($"h{number:D5}", ""));
            var commits = await Server.DbContext.Set<Commit>().AsNoTracking().CountAsync();
            for (var who = 1; who <= history.People; who++) await Sync(who);
            var secondSyncWrites = await Server.DbContext.Set<Commit>().AsNoTracking().CountAsync() != commits;
            // Without the number, so that two runs can be compared
            return new(shown.ToDictionary(t => t.Key[6..], t => t.Value), [.. typed.Select(t => t[6..])], [.. takenOut.Select(t => t[6..])], states.Take(history.People + 1).Distinct().Count() == 1, secondSyncWrites, log);

            static string Note(Entry? entry) => entry is not null && entry.Note.TryGetValue("en", out var note) ? note.GetPlainText() : "";
            static string Gloss(Sense? sense) => sense is not null && sense.Gloss.Values.TryGetValue("en", out var gloss) ? gloss : "";

            async Task Sync(int who, Kill killed = Kill.None)
            {
                var device = _devices[who];
                var latest = await device.DataModel.SyncWith(Server.DataModel);
                var acts = takesAlong && !(history.BenHasOldApp && who == 2) && !(history.MergerNeverActs && who == 1);
                if (killed == Kill.BeforeTheWrite) return;
                // As SyncResultsProcessor.TakeLateEditsAlong does it
                for (var round = 0; acts && round < 3; round++)
                {
                    var late = await device.GetService<LateEditsOfMerged>().TakeAlong(latest.MissingFromLocal, latest.MissingFromRemote, withUndated: round == 0);
                    if (late.ChangedEntryIds.Length == 0) break;
                    log.Add($"  {who} wrote by itself");
                    if (killed == Kill.AfterTheWrite) return;
                    latest = await device.DataModel.SyncWith(Server.DataModel);
                }
                await Dated(device);
            }

            async Task Do(Step step)
            {
                var device = _devices[step.Who];
                switch (step.Op)
                {
                    case Op.MergeBIntoA: await Merge(1, 0); break;
                    case Op.MergeAIntoB: await Merge(0, 1); break;
                    case Op.MergeAIntoC: await Merge(0, 2); break;
                    case Op.UndoMergeOfB:
                        if (await device.DataModel.GetLatest<Entry>(words[1]) is { Merged: not null }) await device.Api.UndoMergeEntries(words[1]);
                        break;
                    case Op.AppendToA: await Write(0, old => old == "" ? NewText() : old + "; " + NewText()); break;
                    case Op.ReplaceInA: await Write(0, _ => NewText()); break;
                    case Op.NewInB or Op.ChangeB: await Write(1, _ => NewText()); break;
                    case Op.EmptyB: await Write(1, _ => ""); break;
                    case Op.ShortenB: await Write(1, old => old.Split(' ')[0]); break;
                }
                if (history.BenHasOldApp && step.Who == 2) await MarkAsFromOldApp(device);

                async Task Write(int word, Func<string, string> change)
                {
                    if (await device.Api.GetEntry(words[word]) is not { } entry) return;
                    var after = entry.Copy();
                    var (old, text) = (Note(entry), change(Note(entry)));
                    takenOut.UnionWith(Tokens(old).Except(Tokens(text)));
                    if (text == "") after.Note.Remove("en");
                    else after.Note["en"] = new RichString(text, "en");
                    if (history.TwoFields && after.Senses.FirstOrDefault(s => s.Id == senses[word]) is { } sense)
                    {
                        var gloss = text.Replace("t", "g");
                        typed.UnionWith(Tokens(gloss));
                        takenOut.UnionWith(Tokens(Gloss(sense)).Except(Tokens(gloss)));
                        if (gloss == "") sense.Gloss.Values.Remove("en");
                        else sense.Gloss["en"] = gloss;
                    }
                    await device.Api.UpdateEntry(entry, after);
                    log.Add($"{step.Who} {step.Op}: '{old}' -> '{text}'".Replace($"h{number:D5}", ""));
                }

                // With the texts of both, as the dialog offers them
                async Task Merge(int from, int into)
                {
                    if (await device.Api.GetEntry(words[from]) is not { } source || await device.Api.GetEntry(words[into]) is not { } target) return;
                    var result = target.Copy();
                    if (Joined(Note(target), Note(source)) is { Length: > 0 } note) result.Note["en"] = new RichString(note, "en");
                    Dictionary<Guid, Guid> combined = [];
                    if (source.Senses.FirstOrDefault(s => s.Id == senses[from]) is { } sourceSense && result.Senses.FirstOrDefault(s => s.Id == senses[into]) is { } sense)
                    {
                        combined[sourceSense.Id] = sense.Id;
                        if (Joined(Gloss(sense), Gloss(sourceSense)) is { Length: > 0 } gloss) sense.Gloss["en"] = gloss;
                    }
                    await device.Api.MergeEntries(source, target, result, combined);
                    log.Add($"{step.Who} {step.Op}");

                    static string Joined(string own, string other) => string.Join("; ", own.Split("; ", StringSplitOptions.RemoveEmptyEntries).Union(other.Split("; ", StringSplitOptions.RemoveEmptyEntries)));
                }
            }
        }
    }

    /// <param name="GoneOnlyWith">texts that nobody took out, that are shown without the feature and not with it</param>
    /// <param name="Kept">texts that are shown only with it</param>
    /// <param name="Twice">texts that are shown more often with it than without</param>
    /// <param name="Back">texts that somebody took out, and that are shown only with it</param>
    private record Row(int Histories, int GoneOnlyWith, int Kept, int StillGone, int Twice, int Back, int NotEqual, int SecondSyncWrites)
    {
        public Row Add(Row o) => new(Histories + o.Histories, GoneOnlyWith + o.GoneOnlyWith, Kept + o.Kept, StillGone + o.StillGone, Twice + o.Twice, Back + o.Back, NotEqual + o.NotEqual, SecondSyncWrites + o.SecondSyncWrites);
    }

    /// <summary>
    /// Ann merged and then added to the same text. Her app was closed right after its sync, so at the next one it takes its own commits for new ones.
    /// Ben's app had seen her text when it took his along, so there is nothing of hers to put beside.
    /// </summary>
    [Fact]
    public async Task AfterAnAppWasKilled_WhatTheOthersHadSeenIsNotPutBesideAgain()
    {
        await using var world = new World(true);
        await world.Start();
        var end = await world.Run(new("killed", 2, false, [new(1, Op.MergeBIntoA), new(1, Op.AppendToA), new(2, Op.ChangeB)], [1, 2], Killed: 1, Kill: Kill.BeforeTheWrite), 1);
        output.WriteLine(string.Join('\n', end.Log));
        end.Shown.Should().OnlyContain(text => text.Value == 1);
        end.Gone.Should().BeEmpty();
    }

    [Fact]
    public async Task NoSmallHistoryLosesATextThatIsThereWithoutThis()
    {
        var isFull = Environment.GetEnvironmentVariable("ALL_HISTORIES") == "1";
        // In an order of which every start is a fair sample, for a run that has to stop early
        var histories = All().Select((history, number) => (history, number)).Where(h => isFull || h.number % 50 == 0).OrderBy(h => h.number % 16).ThenBy(h => h.number).ToArray();
        if (Environment.GetEnvironmentVariable("ALL_HISTORIES_ONLY") is { Length: > 0 } only) histories = [.. histories.Where(h => $"{h.history} {(h.history.TwoFields ? "two fields" : "one field")}".Contains(only))];
        if (Environment.GetEnvironmentVariable("ALL_HISTORIES_PART")?.Split('/') is [var part, var parts]) histories = [.. histories.Where((_, i) => i % int.Parse(parts) == int.Parse(part) - 1)];
        var until = DateTime.UtcNow.AddMinutes(int.TryParse(Environment.GetEnvironmentVariable("ALL_HISTORIES_MINUTES"), out var minutes) ? minutes : 600);
        var withoutIt = new System.Collections.Concurrent.ConcurrentDictionary<string, End>();
        const int shards = 3;
        var results = await Task.WhenAll(Enumerable.Range(0, shards).Select(shard => Task.Run(async () =>
        {
            List<(History History, int Number, End With, End Without)> ends = [];
            // New devices now and then: the databases only grow, and a sync looks at all of it
            foreach (var chunk in histories.Where((_, i) => i % shards == shard).Chunk(40))
            {
                await using var with = new World(true);
                await using var without = new World(false);
                await with.Start();
                await without.Start();
                foreach (var (history, number) in chunk)
                {
                    if (DateTime.UtcNow > until) break;
                    // Who acts makes no difference where nobody does
                    var plain = (history with { Group = "", Killed = 0, Kill = Kill.None, BenHasOldApp = false, MergerNeverActs = false }).ToString() + history.TwoFields;
                    if (!withoutIt.TryGetValue(plain, out var control)) withoutIt[plain] = control = await without.Run(history, number);
                    ends.Add((history, number, await with.Run(history, number), control));
                }
            }
            return ends;
        })));

        Dictionary<string, Row> table = [];
        List<string> faults = [];
        foreach (var (history, number, with, without) in results.SelectMany(r => r).OrderBy(r => r.Number))
        {
            string[] goneOnlyWith = [.. with.Gone.Where(without.Shown.ContainsKey)];
            string[] kept = [.. without.Gone.Where(with.Shown.ContainsKey)];
            string[] twice = [.. with.Shown.Where(t => t.Value > 1 && t.Value > without.Shown.GetValueOrDefault(t.Key)).Select(t => t.Key)];
            string[] back = [.. with.TakenOut.Intersect(without.TakenOut).Where(t => with.Shown.ContainsKey(t) && !without.Shown.ContainsKey(t))];
            var row = new Row(1, goneOnlyWith.Length, kept.Length, with.Gone.Count - goneOnlyWith.Length, twice.Length, back.Length, with.AreEqual ? 0 : 1, with.SecondSyncWrites ? 1 : 0);
            foreach (var key in new[] { $"{history.Group} | {history.People} people, {(history.TwoFields ? "two fields" : "one field")} | Ben: {history.Ops(2)}", $"ALL | {history.Group} |", "ALL | |" })
                table[key] = table.TryGetValue(key, out var sum) ? sum.Add(row) : row;
            if (goneOnlyWith.Length + twice.Length + back.Length + row.NotEqual + row.SecondSyncWrites > 0)
                faults.Add($"#{number} {history}\n  gone only with: {string.Join(",", goneOnlyWith)}; twice: {string.Join(",", twice)}; back: {string.Join(",", back)}; equal: {with.AreEqual}; second sync writes: {with.SecondSyncWrites}\n  WITH\n  {string.Join("\n  ", with.Log)}  WITHOUT\n  {string.Join("\n  ", without.Log)}");
        }
        var lines = table.OrderBy(r => r.Key, StringComparer.Ordinal).Select(r =>
            $"| {r.Key} | {r.Value.Histories} | {r.Value.GoneOnlyWith} | {r.Value.Kept} | {r.Value.StillGone} | {r.Value.Twice} | {r.Value.Back} | {r.Value.NotEqual} | {r.Value.SecondSyncWrites} |");
        var text = $"{table["ALL | |"].Histories} of {All().Count()} histories\n\n| Kind | People, fields | Late work | Histories | Texts gone only with it | Texts kept by it | Gone with and without | Twice | Back though taken out | Devices differ | Second sync writes |\n| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |\n"
            + string.Join('\n', lines) + $"\n\n{faults.Count} histories with something to look at\n\n" + string.Join('\n', faults);
        if (Environment.GetEnvironmentVariable("ALL_HISTORIES_TABLE") is { Length: > 0 } file) await File.WriteAllTextAsync(file, text);
        output.WriteLine(text.Length > 60_000 ? text[..60_000] : text);

        var all = table["ALL | |"];
        (all.GoneOnlyWith, all.NotEqual, all.SecondSyncWrites).Should().Be((0, 0, 0));
    }
}
