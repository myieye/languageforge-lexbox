using System.Reflection;
using System.Text;
using FwLiteProjectSync.Tests.Fixtures;
using LcmCrdt;
using LcmCrdt.Data;
using LcmCrdt.Utils;
using LexCore.Sync;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MiniLcm;
using MiniLcm.Models;
using MiniLcm.SyncHelpers;
using MiniLcm.Validators;
using SIL.Harmony;
using SIL.Harmony.Core;
using SIL.LCModel.Infrastructure;
using FwDataMiniLcmBridge;
using Xunit.Abstractions;

namespace FwLiteProjectSync.Tests;

/// <summary>
/// Random histories on three devices and in FieldWorks: subsenses, deletes, restores, merges, undos, moves and edits, and syncs that are killed at any point.
/// A second project gets the same without deletes, merges and kills. In the end all of that is taken back, and every part has to be there,
/// with its newest definition. Where it is only counts without merges, and is only reported.
/// </summary>
[Trait("Category", "Integration")]
public class RandomRestoreInTreesTests(ITestOutputHelper output)
{
    [Theory]
    [InlineData(1, false)]
    [InlineData(2, true)]
    public async Task NothingIsLost(int seed, bool withMerges)
    {
        await using var history = new History(seed, withMerges);
        try { await history.Run(); }
        catch (Exception e) { throw new Exception(history.Log.ToString(), e); }
        history.Lost.Should().BeEmpty(history.Log.ToString());
    }

    /// <summary>Set RESTORE_TREE_SEEDS=from-to to run more of them, and RESTORE_TREE_MERGES=true for those with merges.</summary>
    [Fact]
    public async Task ManySeeds()
    {
        if (Environment.GetEnvironmentVariable("RESTORE_TREE_SEEDS")?.Split('-') is not [var from, var to]) return;
        var withMerges = Environment.GetEnvironmentVariable("RESTORE_TREE_MERGES") == "true";
        var (lost, failed, elsewhere) = (0, 0, 0);
        var ops = new Dictionary<string, int>();
        for (var seed = int.Parse(from); seed <= int.Parse(to); seed++)
        {
            await using var history = new History(seed, withMerges);
            try
            {
                await history.Run();
                if (history.Lost.Length > 0) lost++;
                if (history.Elsewhere.Length > 0) elsewhere++;
                if (history.Lost.Length + history.Elsewhere.Length > 0)
                    output.WriteLine($"seed {seed} LOST {string.Join("; ", history.Lost)} ELSEWHERE {string.Join("; ", history.Elsewhere)}{history.Log}\n");
            }
            catch (Exception e)
            {
                failed++;
                output.WriteLine($"seed {seed} FAILED {e.Message[..Math.Min(1500, e.Message.Length)]}\n{string.Join('\n', e.StackTrace?.Split('\n').Where(l => l.Contains(".cs:line")).Take(6) ?? [])}{history.Log}\n");
            }
            foreach (var (op, count) in history.Count) ops[op] = ops.GetValueOrDefault(op) + count;
        }
        output.WriteLine($"{failed} failed, {lost} lost something, {elsewhere} have something in another place. {string.Join(", ", ops.OrderBy(o => o.Key).Select(o => $"{o.Key} {o.Value}"))}");
        (lost + failed).Should().Be(0);
    }

    private const int Devices = 3, FieldWorks = 3;
    private static readonly string[] Who = ["Ann", "Ben", "Cleo", "FieldWorks"];

    private sealed class World : IAsyncDisposable
    {
        public SwapSyncFixture Project { get; } = new();
        public SwapSyncFixture.Device[] Devices { get; private set; } = [];

        public static async Task<World> Create(Entry[] entries, bool repeatsMerges)
        {
            var world = new World();
            await world.Project.InitializeAsync();
            world.Project.RepeatsMerges = repeatsMerges;
            foreach (var entry in entries) await world.Project.FieldWorks.CreateEntry(entry.Copy());
            await world.Project.FirstSync();
            world.Devices = [.. await Repeat(RandomRestoreInTreesTests.Devices, world.Project.AddDevice)];
            foreach (var device in world.Devices) await device.Get<CurrentProjectService>().UpdateLastUser("Test", "test");
            return world;
        }

        private static async Task<List<T>> Repeat<T>(int count, Func<Task<T>> create)
        {
            List<T> all = [];
            for (var i = 0; i < count; i++) all.Add(await create());
            return all;
        }

        public IMiniLcmApi Api(int who) => who == FieldWorks ? Project.FieldWorks : Devices[who].Api;

        /// <param name="stopAfter">1: only received, 2: only sent, 3: before it looked for late parts, 4: before it sent those</param>
        public async Task SyncDevice(int who, int stopAfter = 0)
        {
            var (device, server) = (Devices[who], (ISyncable)Project.ServerModel);
            var model = (ISyncable)device.Model;
            if (stopAfter == 1)
            {
                await model.AddRangeFromSync((await server.GetChanges(await model.GetSyncState())).MissingFromClient);
                return;
            }
            if (stopAfter == 2)
            {
                await server.AddRangeFromSync((await model.GetChanges(await server.GetSyncState())).MissingFromClient);
                return;
            }
            var results = await device.Model.SyncWith(Project.ServerModel);
            if (stopAfter == 3) return;
            var restored = await device.Get<EntryRestoreService>().RestoreLateParts();
            if (stopAfter == 4) return;
            if (restored.Length > 0) await device.Model.SyncWith(Project.ServerModel);
            await device.Get<SyncRepository>().UpdateSyncDate(DateTimeOffset.UtcNow, results.MissingFromLocal.Concat(results.MissingFromRemote).Select(c => c.Id));
        }

        /// <returns>whether it was killed</returns>
        public async Task<bool> KilledSync(int writes)
        {
            var undo = Project.FieldWorks.Cache.ActionHandlerAccessor;
            var before = undo.UndoableSequenceCount;
            var services = Project.Services;
            var sync = new CrdtFwdataProjectSyncService(
                services.GetRequiredService<MiniLcmImport>(),
                services.GetRequiredService<ILogger<CrdtFwdataProjectSyncService>>(),
                new KillingFactory(services.GetRequiredService<MiniLcmValidators>(), () => writes-- <= 0),
                services.GetRequiredService<CrdtProjectsService>(),
                services.GetRequiredService<FwDataFactory>(),
                services.GetRequiredService<IOptions<FwLiteProjectSyncConfig>>());
            try
            {
                await Project.SyncWithFieldWorks(sync);
                return false;
            }
            catch (Exception e) when (e is KilledException or { InnerException: KilledException } or { InnerException.InnerException: KilledException })
            {
                while (undo.UndoableSequenceCount > before) undo.Undo();
                return true;
            }
        }

        public async Task SyncAll()
        {
            for (var round = 0; round < 3; round++)
            {
                for (var i = 0; i < Devices.Length; i++) await SyncDevice(i);
                await Project.SyncWithFieldWorks();
            }
            for (var i = 0; i < Devices.Length; i++) await SyncDevice(i);
        }

        public async ValueTask DisposeAsync() => await Project.DisposeAsync();
    }

    private sealed class KilledException : Exception;

    private sealed class KillingFactory(MiniLcmValidators validators, Func<bool> isKilled) : MiniLcmApiValidationWrapperFactory(validators)
    {
        public override IMiniLcmApi CreateForSync(IMiniLcmApi api)
        {
            var proxy = DispatchProxy.Create<IMiniLcmApi, KillingProxy>();
            ((KillingProxy)(object)proxy).Set(base.CreateForSync(api), isKilled);
            return proxy;
        }
    }

    public class KillingProxy : DispatchProxy
    {
        private IMiniLcmApi _api = null!;
        private Func<bool> _isKilled = null!;

        public void Set(IMiniLcmApi api, Func<bool> isKilled) => (_api, _isKilled) = (api, isKilled);

        protected override object? Invoke(MethodInfo? method, object?[]? args)
        {
            if (!method!.Name.StartsWith("Get") && _isKilled()) throw new KilledException();
            return method.Invoke(_api, BindingFlags.DoNotWrapExceptions, null, args, null);
        }
    }

    private sealed class History(int seed, bool withMerges) : IAsyncDisposable
    {
        private readonly Random _random = new(seed);
        private readonly List<Guid> _words = [];
        private World _actual = null!, _control = null!;

        public StringBuilder Log { get; } = new();
        public Dictionary<string, int> Count { get; } = [];
        public string[] Lost { get; private set; } = [];
        /// <summary>Not a loss: an example that somebody moved while others deleted its new parent stays where it was</summary>
        public string[] Elsewhere { get; private set; } = [];

        private T? Pick<T>(IReadOnlyList<T> items) where T : class => items.Count == 0 ? null : items[_random.Next(items.Count)];
        private Guid NewId()
        {
            var id = new byte[16];
            _random.NextBytes(id);
            return new Guid(id);
        }
        private ExampleSentence Example(string text) => new() { Id = NewId(), Sentence = { ["en"] = new RichString(text, "en") } };
        private Sense Sense(string gloss, int examples) => new()
        {
            Id = NewId(),
            Gloss = { ["en"] = gloss },
            ExampleSentences = [.. Enumerable.Range(0, examples).Select(i => Example($"{gloss}{i}"))],
        };

        private static async Task<Entry[]> Read(IMiniLcmApi api) => [.. (await api.GetAllEntries().ToArrayAsync()).OrderBy(e => e.LexemeForm["en"], StringComparer.Ordinal)];

        private void Note(string op, string what)
        {
            Count[op] = Count.GetValueOrDefault(op) + 1;
            Log.Append($"\n  {what}");
        }

        public async Task Run()
        {
            Entry[] entries = [.. new[] { "a", "b", "c" }.Select(w => new Entry { Id = NewId(), LexemeForm = { ["en"] = w }, Senses = [Sense($"{w}W", 1), Sense($"{w}X", 2), Sense($"{w}Y", 0), Sense($"{w}Z", 1)] })];
            _words.AddRange(entries.Select(e => e.Id));
            var repeats = _random.Next(2) == 0;
            Log.Append($"\n  seed {seed}, FieldWorks' merges {(repeats ? "" : "not ")}repeated");
            _actual = await World.Create(entries, repeats);
            _control = await World.Create(entries, repeats);
            foreach (var entry in entries.Take(2)) await Both(w => Nest(w, entry.Senses[1].Id, entry.Senses[0].Id, 0));
            Log.Append($"\n  {Describe(await Read(_actual.Project.FieldWorks))}");

            for (var step = 0; step < 24; step++) await Step(step);

            Log.Append("\n  all sync");
            await _actual.SyncAll();
            await _control.SyncAll();
            await ShouldBeTheSame("before the last restores");
            await RestoreAll();
            Log.Append("\n  all restored");
            await _actual.SyncAll();
            await ShouldBeTheSame("after the last restores");

            var (result, expected) = (await Read(_actual.Project.FieldWorks), await Read(_control.Project.FieldWorks));
            Lost = [.. Names(expected).Except(Names(result)), .. Names(result).Except(Names(expected)).Select(p => "extra " + p)];
            if (withMerges)
            {
                // Nor what is part of another meaning now, which a word's undo leaves so if somebody else had merged the words the other way round
                foreach (var sense in expected.SelectMany(e => e.Senses))
                {
                    if (await _actual.Project.ServerModel.GetLatest<Sense>(sense.Id) is { Merged: not null }) Lost = [.. Lost.Where(l => l != sense.Gloss["en"])];
                }
            }
            else Elsewhere = [.. Places(result).Except(Places(expected))];
        }

        private async Task Both(Func<World, Task> change)
        {
            await change(_actual);
            await change(_control);
        }

        /// <summary>Its entry in this project: in the other one it can be in a word that this one was merged into</summary>
        private static async Task<Guid> HomeOf(IMiniLcmApi api, Guid senseId) => (await Read(api)).Single(e => e.Senses.Exists(s => s.Id == senseId)).Id;

        private static async Task Move(IMiniLcmApi api, Guid entryId, Guid senseId, BetweenPosition at) =>
            await api.MoveSense(entryId, senseId, at, await HomeOf(api, senseId) == entryId ? MoveKind.Reorder : MoveKind.Reparent);

        private static Task Nest(World world, Guid senseId, Guid? parentId, int index)
        {
            var senses = world.Project.FieldWorks.SenseRepository;
            var sense = senses.GetObject(senseId);
            // Another person's change can make this impossible in the other project
            if (parentId is { } id && (!senses.TryGetObject(id, out var parent) || parent.Entry != sense.Entry || sense.AllSenses.Contains(parent))) return Task.CompletedTask;
            var siblings = parentId is { } p ? senses.GetObject(p).SensesOS : sense.Entry.SensesOS;
            world.Project.InFieldWorks(() => siblings.Insert(Math.Min(index, siblings.Count), sense));
            return Task.CompletedTask;
        }

        private async Task Step(int step)
        {
            var who = _random.Next(5) switch { 4 => FieldWorks, var i => i };
            var api = _actual.Api(who);
            var words = await Read(api);
            if (words.Length == 0) return;
            var (word, target) = (Pick(words)!, Pick(words)!);
            var sense = Pick(word.Senses);
            var example = sense is null ? null : Pick(sense.ExampleSentences);
            var name = $"{step} {Who[who]}:";
            // Lexbox never heard of what FieldWorks changed since its last sync, so a delete there takes it along
            async Task BeforeFieldWorksDeletes()
            {
                if (who == FieldWorks) await Both(w => w.Project.SyncWithFieldWorks());
            }
            BetweenPosition Place(IEnumerable<Guid> siblings)
            {
                Guid?[] all = [null, .. siblings.Select(id => (Guid?)id), null];
                var i = _random.Next(all.Length - 1);
                return new(all[i], all[i + 1]);
            }
            string? After(IEnumerable<Sense> senses, BetweenPosition at) => senses.FirstOrDefault(s => s.Id == at.Previous)?.Gloss["en"];

            switch (_random.Next(withMerges ? 24 : 19))
            {
                case 0 or 1 when sense is not null:
                    await BeforeFieldWorksDeletes();
                    if ((await Read(api)).FirstOrDefault(e => e.Senses.Any(s => s.Id == sense.Id)) is not { } home) return;
                    Note("delete", $"{name} delete {sense.Gloss["en"]}");
                    if (who == FieldWorks) _actual.Project.InFieldWorks(() => _actual.Project.FieldWorks.SenseRepository.GetObject(sense.Id).Delete());
                    else await api.DeleteSense(home.Id, sense.Id);
                    return;
                case 2 when example is not null:
                    await BeforeFieldWorksDeletes();
                    if ((await Read(api)).SelectMany(e => e.Senses).FirstOrDefault(s => s.ExampleSentences.Any(e => e.Id == example.Id)) is not { } owner) return;
                    Note("delete example", $"{name} delete example {example.Sentence["en"].GetPlainText()}");
                    await api.DeleteExampleSentence(owner.EntryId, owner.Id, example.Id);
                    return;
                case 3 when words.Length > 1:
                    await BeforeFieldWorksDeletes();
                    if ((await Read(api)).All(e => e.Id != word.Id)) return;
                    Note("delete word", $"{name} delete word {word.LexemeForm["en"]}");
                    await api.DeleteEntry(word.Id);
                    return;
                case 4 or 5 or 6 when who < Devices:
                    var service = _actual.Devices[who].Get<EntryRestoreService>();
                    List<Deleted> all = [];
                    foreach (var w in words) all.AddRange(await GetDeleted(service, w.Id));
                    if (Pick(all) is { } deleted && _random.Next(4) > 0)
                    {
                        Note("restore", $"{name} restore {deleted.Name}");
                        await service.RestorePart(deleted.Id);
                    }
                    else if (_words.Where(id => words.All(w => w.Id != id)).Cast<Guid?>().FirstOrDefault() is { } gone)
                    {
                        Note("restore word", $"{name} restore word {_words.IndexOf(gone)}");
                        await service.RestoreEntry(gone);
                    }
                    return;
                case 7:
                    var added = Sense($"n{step}", 1);
                    var at = Place(word.Senses.Select(s => s.Id));
                    if (who == FieldWorks) at = new(null, null);
                    Note("add", $"{name} add n{step} to {word.LexemeForm["en"]} after {After(word.Senses, at)}");
                    await Both(w => w.Api(who).CreateSense(word.Id, added.Copy(), at));
                    return;
                case 8 when sense is not null:
                    var newExample = Example($"e{step}");
                    at = Place(sense.ExampleSentences.Select(e => e.Id));
                    Note("add example", $"{name} add example e{step} to {sense.Gloss["en"]}");
                    await Both(async w => await w.Api(who).CreateExampleSentence(await HomeOf(w.Api(who), sense.Id), sense.Id, newExample.Copy(), at));
                    return;
                case 9 or 10 or 11 when sense is not null && who == FieldWorks:
                case 12 or 13 when sense is not null && who == FieldWorks:
                    var parent = _random.Next(3) == 0 ? null : Pick(word.Senses.Where(s => s.Id != sense.Id).ToArray());
                    var lex = _actual.Project.FieldWorks.SenseRepository;
                    if (parent is not null && lex.GetObject(sense.Id).AllSenses.Any(s => s.Guid == parent.Id)) return;
                    var index = _random.Next(3);
                    Note("put under", $"{name} put {sense.Gloss["en"]} under {parent?.Gloss["en"] ?? "nothing"} at {index}");
                    await Both(w => Nest(w, sense.Id, parent?.Id, index));
                    return;
                case 9 or 10 when sense is not null:
                    at = Place(word.Senses.Where(s => s.Id != sense.Id).Select(s => s.Id));
                    Note("reorder", $"{name} move {sense.Gloss["en"]} after {After(word.Senses, at)}");
                    await Both(async w => await Move(w.Api(who), w == _actual ? word.Id : await HomeOf(w.Api(who), sense.Id), sense.Id, at));
                    return;
                case 11 when sense is not null && target.Id != word.Id:
                    at = Place(target.Senses.Select(s => s.Id));
                    Note("move", $"{name} move {sense.Gloss["en"]} to {target.LexemeForm["en"]} after {After(target.Senses, at)}");
                    await Both(w => Move(w.Api(who), target.Id, sense.Id, at));
                    return;
                case 12 when example is not null && Pick(target.Senses) is { } newOwner:
                    at = Place(newOwner.ExampleSentences.Where(e => e.Id != example.Id).Select(e => e.Id));
                    Note("move example", $"{name} move example {example.Sentence["en"].GetPlainText()} to {newOwner.Gloss["en"]}");
                    await Both(async w => await w.Api(who).MoveExampleSentence(await HomeOf(w.Api(who), newOwner.Id), newOwner.Id, example.Id, at, newOwner.Id == sense!.Id ? MoveKind.Reorder : MoveKind.Reparent));
                    return;
                case 13 or 14 when sense is not null:
                    Note("define", $"{name} define {sense.Gloss["en"]} d{step}");
                    await Both(async w => await w.Api(who).UpdateSense(await HomeOf(w.Api(who), sense.Id), sense.Id, new UpdateObjectInput<Sense>().Set(s => s.Definition["en"], new RichString($"d{step}", "en"))));
                    return;
                case 19 or 20 when word.Id != target.Id && who < Devices:
                    var combine = word.Senses.Where(_ => target.Senses.Count > 0 && _random.Next(4) == 0).ToDictionary(s => s.Id, _ => Pick(target.Senses)!.Id);
                    Note("merge", $"{name} merge {word.LexemeForm["en"]} into {target.LexemeForm["en"]}, {combine.Count} combined");
                    await api.MergeEntries(word, target, target.Copy(), combine);
                    return;
                case 19 or 20 when word.Id != target.Id:
                    await BeforeFieldWorksDeletes();
                    var entries = _actual.Project.FieldWorks.EntriesRepository;
                    if (!entries.TryGetObject(word.Id, out var source) || !entries.TryGetObject(target.Id, out var into)) return;
                    Note("merge in FieldWorks", $"{name} merge {word.LexemeForm["en"]} into {target.LexemeForm["en"]}");
                    _actual.Project.InFieldWorks(() => into.MergeObject(source, true));
                    return;
                case 21 or 22 or 23 when who < Devices:
                    foreach (var id in _words)
                    {
                        if (await _actual.Devices[who].Model.GetLatest<Entry>(id) is not { DeletedAt: not null, Merged: not null }) continue;
                        Note("undo", $"{name} undo the merge of word {_words.IndexOf(id)}");
                        await api.UndoMergeEntries(id);
                        return;
                    }
                    return;
                default:
                    if (who == FieldWorks)
                    {
                        if (_random.Next(3) > 0)
                        {
                            var writes = _random.Next(6);
                            var isKilled = await _actual.KilledSync(writes);
                            Note(isKilled ? "killed sync" : "sync", $"{name} sync{(isKilled ? $", killed after {writes} writes" : "")}");
                            // Or a device in one project knows parts that the other project doesn't have yet
                            if (!isKilled) await _control.Project.SyncWithFieldWorks();
                            return;
                        }
                        Note("sync", $"{name} sync");
                        await Both(w => w.Project.SyncWithFieldWorks());
                        return;
                    }
                    var stop = _random.Next(3) == 0 ? _random.Next(1, 5) : 0;
                    Note(stop == 0 ? "sync" : "killed device", $"{name} sync{(stop == 0 ? "" : $", killed at {stop}")}");
                    await _actual.SyncDevice(who, stop);
                    await _control.SyncDevice(who);
                    return;
            }
        }

        private async Task RestoreAll()
        {
            var device = _actual.Devices[0];
            var service = device.Get<EntryRestoreService>();
            // Undoing a merge can show another that is inside it
            for (var round = 0; round < 4; round++) foreach (var id in _words) await service.RestoreEntry(id);
            for (var found = true; found;)
            {
                found = false;
                foreach (var entry in await Read(device.Api))
                {
                    if ((await GetDeleted(service, entry.Id)).FirstOrDefault() is not { } deleted) continue;
                    await service.RestorePart(deleted.Id);
                    found = true;
                }
            }
        }

        private sealed record Deleted(Guid Id, string Name);

        private static async Task<Deleted[]> GetDeleted(EntryRestoreService service, Guid entryId)
        {
            var parts = await service.GetDeletedParts(entryId);
            return [.. parts.Senses.Select(s => new Deleted(s.Id, s.Gloss["en"])), .. parts.ExampleSentences.Select(e => new Deleted(e.Id, e.Sentence["en"].GetPlainText()))];
        }

        private async Task ShouldBeTheSame(string when)
        {
            foreach (var world in new[] { _control, _actual })
            {
                var because = $"{(world == _actual ? "" : "control ")}{when}";
                var expected = Describe(await Read(world.Project.FieldWorks));
                Describe(await Read(world.Project.Server)).Should().Be(expected, because + ", server");
                for (var i = 0; i < Devices; i++) Describe(await Read(world.Devices[i].Api)).Should().Be(expected, $"{because}, {Who[i]}");
                (await world.Project.SyncWithFieldWorks()).Should().Be(new SyncResult(0, 0), because);
                await world.Project.ServerModel.RegenerateSnapshots();
                Describe(await Read(world.Project.Server)).Should().Be(expected, because + ", replayed");
            }
        }

        private static string DefinitionOf(Sense sense) => sense.Definition.TryGetValue("en", out var text) ? text.GetPlainText() : "";

        /// <summary>With the definitions, which can differ after a merge and its undo</summary>
        private HashSet<string> Names(Entry[] entries) => [.. entries.Select(e => e.LexemeForm["en"]), .. entries.SelectMany(e => e.Senses.SelectMany(s => s.ExampleSentences.Select(x => x.Sentence["en"].GetPlainText())
            .Append(s.Gloss["en"] + (withMerges ? "" : ":" + DefinitionOf(s)))))];

        private static HashSet<string> Places(Entry[] entries) => [.. entries.SelectMany(e => e.Senses.SelectMany(s => s.ExampleSentences
            .Select(x => $"{x.Sentence["en"].GetPlainText()} in {s.Gloss["en"]}").Append($"{s.Gloss["en"]} in {e.LexemeForm["en"]}")))];

        private static string Describe(Entry[] entries) => string.Join(" | ", entries.Select(e =>
        {
            var names = e.Senses.ToDictionary(s => s.Id, s => s.Gloss["en"]);
            return $"{e.LexemeForm["en"]}: " + string.Join(' ', e.Senses.Select(s =>
                $"{(s.ParentSenseId is { } p ? names.GetValueOrDefault(p, "?") + "/" : "")}{s.Gloss["en"]}:{DefinitionOf(s)}[{string.Join(',', s.ExampleSentences.Select(x => x.Sentence["en"].GetPlainText()))}]"));
        }));

        public async ValueTask DisposeAsync()
        {
            if (_actual is not null) await _actual.DisposeAsync();
            if (_control is not null) await _control.DisposeAsync();
        }
    }
}
