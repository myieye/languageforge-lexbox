using LcmCrdt.Merging;
using Microsoft.EntityFrameworkCore;
using SIL.Harmony;
using SIL.Harmony.Changes;
using SIL.Harmony.Core;
using Xunit.Abstractions;

namespace LcmCrdt.Tests.Merging;

/// <summary>
/// Random work of several people, where each knows only what has reached them. It is known what each of them took out on purpose, so everything else that is gone,
/// or back, can be traced to the commit that did it: <see cref="LateEditsOfMerged"/> writes without a person asking, so none of it may be its fault.
/// </summary>
public class AutomaticWritesTests(ITestOutputHelper output)
{
    private static readonly int Histories = int.TryParse(Environment.GetEnvironmentVariable("AUTO_HISTORIES"), out var count) ? count : 4;
    private const int Steps = 35;

    private sealed class History(int seed, bool takesAlong, bool withOldApp, bool hasOwnLanguages) : IAsyncDisposable
    {
        private readonly Random _random = new(seed);
        private readonly List<MiniLcmApiFixture> _devices = [];
        private readonly List<Guid> _words = [];
        private readonly HashSet<string> _typed = [];
        private readonly HashSet<string> _takenOut = [];
        private readonly HashSet<Guid> _automatic = [];
        private readonly List<Guid> _merged = [];
        public List<string> Log { get; } = [];

        private MiniLcmApiFixture Server => _devices[0];
        private T Pick<T>(IReadOnlyList<T> items) => items[_random.Next(items.Count)];
        private string Name(Guid id) => _words.IndexOf(id) is >= 0 and var i ? "ABCDE"[i].ToString() : id.ToString()[..4];

        public async ValueTask DisposeAsync()
        {
            foreach (var device in _devices) await device.DisposeAsync();
        }

        public async Task<Outcome> Run()
        {
            for (var i = 0; i < 4; i++)
            {
                var device = MiniLcmApiFixture.Create(seedWs: i == 0);
                _devices.Add(device);
                await device.InitializeAsync();
            }
            foreach (var ws in new[] { "es", "fr", "de" })
                await Server.Api.CreateWritingSystem(new() { Id = Guid.NewGuid(), WsId = ws, Name = ws, Abbreviation = ws, Font = "Arial", Type = WritingSystemType.Analysis });
            for (var i = 0; i < 3; i++)
            {
                _words.Add((await Server.Api.CreateEntry(new Entry { LexemeForm = { ["en"] = "w" + i }, Senses = [new() { Id = Guid.NewGuid() }] })).Id);
            }
            foreach (var device in _devices.Skip(1)) await Sync(device);
            for (var step = 0; step < Steps; step++) await Step(_random.Next(1, _devices.Count), _random.Next(20));
            for (var round = 0; round < 3; round++) foreach (var device in _devices.Skip(1)) await Sync(device);
            return await Check();
        }

        private async Task Step(int who, int what)
        {
            var device = _devices[who];
            var isOldApp = withOldApp && who == 3;
            switch (what)
            {
                case < 11: await Write(device, who); break;
                case < 15: if (!isOldApp) await Merge(device, who); break;
                case 15: if (!isOldApp) await Undo(device, who); break;
                default: await Sync(device); Log.Add($"{who} syncs"); break;
            }
        }

        private async Task Sync(MiniLcmApiFixture device)
        {
            var results = await device.DataModel.SyncWith(Server.DataModel);
            if (!takesAlong || (withOldApp && device == _devices[3])) return;
            var known = await device.DbContext.Set<Commit>().AsNoTracking().Select(c => c.Id).ToHashSetAsync();
            var late = await device.GetService<LateEditsOfMerged>().TakeAlong(results.MissingFromLocal, results.MissingFromRemote);
            foreach (var id in await device.DbContext.Set<Commit>().AsNoTracking().Select(c => c.Id).ToArrayAsync()) if (!known.Contains(id)) _automatic.Add(id);
            if (late.ChangedEntryIds.Length > 0)
            {
                Log.Add($"  {_devices.IndexOf(device)} wrote by itself in {string.Join(", ", late.ChangedEntryIds.Select(Name))}");
                await device.DataModel.SyncWith(Server.DataModel);
            }
        }

        private static List<string> Parts(string? text) => [.. (text ?? "").Split("; ", StringSplitOptions.RemoveEmptyEntries)];
        private static string? TextOf(RichMultiString texts, WritingSystemId ws) => texts.TryGetValue(ws, out var text) ? text.GetPlainText() : null;
        private static string? TextOf(MultiString texts, WritingSystemId ws) => texts.Values.TryGetValue(ws, out var text) ? text : null;
        private static RichString? Rich(string text, string ws) => text == "" ? null : new(text, ws);

        /// <summary>Adds something, puts it in place of all, or takes something out</summary>
        private async Task Write(MiniLcmApiFixture device, int who)
        {
            if (await device.Api.GetEntry(Pick(_words)) is not { } entry) return;
            var ws = hasOwnLanguages ? new[] { "es", "fr", "de" }[who - 1] : "en";
            var (field, how, text) = (_random.Next(3), _random.Next(10), "t" + _typed.Count);
            var after = entry.Copy();
            if (field == 2 && after.Senses.Count == 0) return;
            var sense = field == 2 ? Pick(after.Senses) : null;
            var parts = field switch
            {
                0 => Parts(TextOf(entry.Note, ws)),
                1 => Parts(TextOf(entry.LiteralMeaning, ws)),
                _ => Parts(TextOf(sense!.Gloss, ws)),
            };
            var old = parts.ToArray();
            if (how == 0 && parts.Count > 0) parts.RemoveAt(_random.Next(parts.Count));
            else if (how == 1) parts = [text];
            else parts.Add(text);
            _typed.UnionWith(parts);
            _takenOut.UnionWith(old.Except(parts));
            var joined = string.Join("; ", parts);
            if (field == 0) Set(after.Note, joined);
            else if (field == 1) Set(after.LiteralMeaning, joined);
            else if (joined == "") sense!.Gloss.Values.Remove(ws);
            else sense!.Gloss[ws] = joined;
            await device.Api.UpdateEntry(entry, after);
            if (withOldApp && who == 3) await MarkAsFromOldApp(device);
            Log.Add($"{who} {new[] { "note", "literal", "gloss" }[field]} of {Name(entry.Id)}: '{string.Join("; ", old)}' -> '{joined}'");

            void Set(RichMultiString texts, string value)
            {
                if (value == "") texts.Remove(ws);
                else texts[ws] = Rich(value, ws)!;
            }
        }

        private static async Task MarkAsFromOldApp(MiniLcmApiFixture device)
        {
            var clientId = device.GetService<CurrentProjectService>().ProjectData.ClientId;
            await using var db = await device.GetService<IDbContextFactory<LcmCrdtDbContext>>().CreateDbContextAsync();
            var ids = db.Set<Commit>().Where(c => c.ClientId == clientId).Select(c => c.Id);
            await db.Set<ChangeEntity<IChange>>().Where(c => ids.Contains(c.CommitId)).ExecuteUpdateAsync(u => u.SetProperty(c => c.AuthoredModelVersion, LcmCrdtKernel.LateEditsModelVersion - 1));
        }

        /// <summary>With both texts</summary>
        private async Task Merge(MiniLcmApiFixture device, int who)
        {
            var (a, b, combines) = (Pick(_words), Pick(_words), _random.Next(2) == 0);
            if (a == b || await device.Api.GetEntry(a) is not { } source || await device.Api.GetEntry(b) is not { } target) return;
            var result = target.Copy();
            Join(result.Note, source.Note);
            Join(result.LiteralMeaning, source.LiteralMeaning);
            Dictionary<Guid, Guid> combined = [];
            if (combines && source.Senses.Count > 0 && target.Senses.Count > 0)
            {
                var (from, into) = (Pick(source.Senses), Pick(result.Senses));
                combined[from.Id] = into.Id;
                foreach (var (ws, text) in from.Gloss.Values) into.Gloss[ws] = string.Join("; ", Parts(TextOf(into.Gloss, ws)).Union(Parts(text)));
            }
            await device.Api.MergeEntries(source, target, result, combined);
            if (!_merged.Contains(a)) _merged.Add(a);
            Log.Add($"{who} merges {Name(a)} into {Name(b)}{(combined.Count > 0 ? " with a meaning" : "")}");

            void Join(RichMultiString own, RichMultiString other)
            {
                foreach (var (ws, text) in other) own[ws] = Rich(string.Join("; ", Parts(TextOf(own, ws)).Union(Parts(text.GetPlainText()))), ws.Code)!;
            }
        }

        private async Task Undo(MiniLcmApiFixture device, int who)
        {
            if (_merged.Count == 0) return;
            var id = Pick(_merged);
            if (await device.DataModel.GetLatest<Entry>(id) is not { Merged: not null }) return;
            await device.Api.UndoMergeEntries(id);
            Log.Add($"{who} undoes the merge of {Name(id)}");
        }

        private static IEnumerable<string> PartsOf(object? o) => o switch
        {
            Entry e => e.Note.Values.Concat(e.LiteralMeaning.Values).SelectMany(t => Parts(t.GetPlainText())),
            Sense s => s.Gloss.Values.Values.SelectMany(Parts),
            _ => [],
        };

        private async Task<Outcome> Check()
        {
            var model = Server.DataModel;
            var shown = new HashSet<string>();
            HashSet<string> twice = [];
            await foreach (var entry in Server.Api.GetAllEntries())
            {
                shown.UnionWith(PartsOf(entry).Concat(entry.Senses.SelectMany(PartsOf)));
                foreach (var text in entry.Note.Values.Concat(entry.LiteralMeaning.Values).Select(t => t.GetPlainText()).Concat(entry.Senses.SelectMany(x => x.Gloss.Values.Values)))
                    twice.UnionWith(Parts(text).GroupBy(t => t).Where(g => g.Count() > 1).Select(g => g.Key));
            }
            foreach (var device in _devices.Skip(1))
            {
                var there = new HashSet<string>();
                await foreach (var entry in device.Api.GetAllEntries()) there.UnionWith(PartsOf(entry).Concat(entry.Senses.SelectMany(PartsOf)));
                there.Should().BeEquivalentTo(shown);
            }
            var all = await model.GetLatestSnapshots().Select(s => s.Entity.DbObject).ToArrayAsync();
            var hidden = all.OfType<IMergeable>().Where(o => o.Merged is not null).SelectMany(PartsOf).ToHashSet();
            var gone = _typed.Except(shown).Except(_takenOut).ToHashSet();
            HashSet<string> removed = [], added = [];
            var commits = (await Server.DbContext.Set<Commit>().AsNoTracking().Include(c => c.ChangeEntities).ToArrayAsync()).OrderBy(c => c.CompareKey);
            foreach (var commit in commits)
            {
                // A merge or undo also writes in others
                foreach (var id in gone.Count > 0 ? [.. _words, .. all.OfType<Sense>().Select(x => x.Id)] : commit.ChangeEntities.Select(c => c.EntityId).Distinct())
                {
                    var isEntry = _words.Contains(id);
                    if (!isEntry && all.OfType<Sense>().All(x => x.Id != id)) continue;
                    IObjectWithId? stateBefore = isEntry ? await model.GetBeforeCommit<Entry>(commit.Id, id) : await model.GetBeforeCommit<Sense>(commit.Id, id);
                    if (stateBefore is null && commit.ChangeEntities.All(c => c.EntityId != id)) continue;
                    var before = PartsOf(stateBefore).ToHashSet();
                    var after = PartsOf(isEntry ? await model.GetAtCommit<Entry>(commit.Id, id) : await model.GetAtCommit<Sense>(commit.Id, id)).ToHashSet();
                    var isAutomatic = _automatic.Contains(commit.Id);
                    foreach (var text in before.Except(after)) if (isAutomatic) removed.Add(text);
                    foreach (var text in after.Except(before)) if (isAutomatic) added.Add(text); else removed.Remove(text);
                    if (gone.Overlaps(before.Except(after)) || _takenOut.Overlaps(after.Except(before)) || isAutomatic)
                        Log.Add($"    [{commit.HybridDateTime.DateTime:ss.fff} {(isAutomatic ? "AUTO" : "")} {_devices.FindIndex(d => d.GetService<CurrentProjectService>().ProjectData.ClientId == commit.ClientId)}] {Name(id)} {string.Join(",", commit.ChangeEntities.Select(c => c.Change.GetType().Name).Distinct())} '{string.Join("; ", before)}' -> '{string.Join("; ", after)}'");
                }
            }
            return new([.. gone.Intersect(hidden)], [.. gone.Except(hidden)], [.. gone.Except(hidden).Intersect(removed)], [.. shown.Intersect(_takenOut).Intersect(added)], [.. shown.Intersect(_takenOut)], [.. twice]);
        }
    }

    /// <param name="Hidden">only in a merged word</param>
    /// <param name="Gone">not even there</param>
    /// <param name="GoneByItself">those of the gone that an automatic write took out, and that are there without it</param>
    /// <param name="BackByItself">what somebody took out on purpose, and an automatic write put back</param>
    /// <param name="Back">whoever put it back</param>
    /// <param name="Twice">in the same text</param>
    private record Outcome(string[] Hidden, string[] Gone, string[] GoneByItself, string[] BackByItself, string[] Back, string[] Twice);

    [Theory]
    [InlineData(1, false, false)]
    [InlineData(2, false, true)]
    [InlineData(3, true, false)]
    [InlineData(4, true, true)]
    public async Task WhatIsWrittenByItself_CostsNobodyAnything(int seed, bool withOldApp, bool hasOwnLanguages)
    {
        int[] with = new int[6], without = new int[6];
        for (var i = 0; i < Histories; i++)
        {
            await using var history = new History(seed * 10_000 + i, true, withOldApp, hasOwnLanguages);
            var outcome = await history.Run();
            await using var control = new History(seed * 10_000 + i, false, withOldApp, hasOwnLanguages);
            var outcomeWithout = await control.Run();
            outcome = outcome with { GoneByItself = [.. outcome.GoneByItself.Except(outcomeWithout.Gone)] };
            var extra = outcome.Gone.Except(outcomeWithout.Gone).ToArray();
            Add(with, outcome);
            Add(without, outcomeWithout);
            if (extra.Length + outcome.GoneByItself.Length + outcome.BackByItself.Length + outcome.Hidden.Length + outcome.Twice.Length > 0)
                output.WriteLine($"HISTORY {i}: more gone {string.Join(",", extra)}; by itself: gone {string.Join(",", outcome.GoneByItself)}, back {string.Join(",", outcome.BackByItself)}; hidden {string.Join(",", outcome.Hidden)}; twice {string.Join(",", outcome.Twice)}\n{string.Join('\n', history.Log)}\n");
        }
        output.WriteLine($"SUM old app {withOldApp}, own languages {hasOwnLanguages}: hidden, gone, gone by itself, back by itself, back, twice: with {string.Join(" ", with)}, without {string.Join(" ", without)}");
        with[2].Should().Be(0);

        static void Add(int[] sum, Outcome o)
        {
            sum[0] += o.Hidden.Length; sum[1] += o.Gone.Length; sum[2] += o.GoneByItself.Length; sum[3] += o.BackByItself.Length; sum[4] += o.Back.Length; sum[5] += o.Twice.Length;
        }
    }
}
