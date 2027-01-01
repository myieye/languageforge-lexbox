using System.Diagnostics;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using FwDataMiniLcmBridge.Api;
using FwLiteProjectSync.Tests.Fixtures;
using LcmCrdt;
using LcmCrdt.Data;
using LcmCrdt.Tests;
using LcmCrdt.Utils;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using MiniLcm;
using MiniLcm.Models;
using MiniLcm.SyncHelpers;
using SIL.Harmony;
using SIL.Harmony.Config;
using SIL.Harmony.Core;
using Xunit.Abstractions;

namespace FwLiteProjectSync.Tests;

/// <summary>
/// Random histories in which people on two devices, an older app and FieldWorks delete, restore, add, edit and move words' parts.
/// A second project gets the same history without the deletes and restores: in the end everything is restored, and must be under the same parent there.
/// A move loses in one of two cases: whoever restored the part didn't have it yet, or the place it goes to is deleted when the part comes back.
/// Then the part has to be where it was before that move, see "Can I get it back?" in faq.md.
/// The order is only reported, because a place that was chosen beside a deleted part means less.
/// </summary>
public class RandomRestoreWithOldAppTests(ITestOutputHelper output)
{
    /// <summary>A program that <c>OLD_APP</c> names, made from an older build. Without it a device of this build takes its place, one that doesn't bring back late parts.</summary>
    private static readonly string? OldApp = Environment.GetEnvironmentVariable("OLD_APP");
    private static readonly string[] Who = ["new1", "new2", "old", "FieldWorks"];
    private const int Old = 2, FieldWorks = 3;

    private sealed class OldDevice(JsonSerializerOptions syncOptions) : ISyncable, IAsyncDisposable
    {
        private readonly string _folder = Directory.CreateTempSubdirectory("old-app").FullName;
        private Process _process = null!;

        public async Task Start(string program, Guid projectId)
        {
            _process = Process.Start(new ProcessStartInfo("dotnet", [program, Path.Join(_folder, "old.sqlite"), projectId.ToString()])
            { RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true })!;
            _process.ErrorDataReceived += (_, _) => { };
            _process.BeginErrorReadLine();
            if (await _process.StandardOutput.ReadLineAsync() is null) throw new Exception("The old app didn't start");
        }

        public async Task<JsonNode?> Do(string op, object? args = null)
        {
            var command = args is null ? new JsonObject() : (JsonObject)JsonSerializer.SerializeToNode(args)!;
            command["op"] = op;
            await _process.StandardInput.WriteLineAsync(command.ToJsonString());
            await _process.StandardInput.FlushAsync();
            var answer = JsonNode.Parse(await _process.StandardOutput.ReadLineAsync() ?? throw new Exception($"The old app died at {op}"))!;
            if (answer["error"] is { } error) throw new Exception($"old app, {command.ToJsonString()}: {error}");
            return answer["result"];
        }

        public async Task<SyncState> GetSyncState() => (await Do("state"))!.Deserialize<SyncState>(syncOptions)!;
        public async Task<ChangesResult<Commit>> GetChanges(SyncState otherHeads) =>
            new((await Do("changes", new { state = JsonSerializer.SerializeToNode(otherHeads, syncOptions) }))!.Deserialize<Commit[]>(syncOptions)!, await GetSyncState());
        public async Task<Commit[]> AddRangeFromSync(IEnumerable<Commit> commits)
        {
            Commit[] all = [.. commits];
            await Do("receive", new { commits = JsonSerializer.SerializeToNode(all, syncOptions) });
            return all;
        }
        public Task<SyncResults> SyncWith(ISyncable remoteModel) => remoteModel.SyncWith(this);
        public Task SyncMany(ISyncable[] remotes) => throw new NotSupportedException();
        public ValueTask<bool> ShouldSync() => ValueTask.FromResult(true);
        public async Task<Entry[]> Read() => (await Do("read"))!.Deserialize<Entry[]>()!;

        public async ValueTask DisposeAsync()
        {
            _process.StandardInput.Close();
            await _process.WaitForExitAsync();
            _process.Dispose();
            Directory.Delete(_folder, true);
        }
    }

    private sealed class World : IAsyncDisposable
    {
        private readonly SyncFixture _fixture = new();
        private ProjectSnapshot _snapshot = null!;
        public FwDataMiniLcmApi FwData => _fixture.FwDataApi;
        public IMiniLcmApi Server => _fixture.CrdtApi;
        private DataModel ServerModel => _fixture.Services.GetRequiredService<DataModel>();
        public MiniLcmApiFixture[] Devices { get; private set; } = [];
        private OldDevice? _old;

        public static async Task<World> Create(Entry[] entries)
        {
            var world = new World();
            await world._fixture.InitializeAsync();
            foreach (var entry in entries) await world.FwData.CreateEntry(entry.Copy());
            await world._fixture.SyncService.Import(world.Server, world.FwData);
            world._snapshot = await world._fixture.RegenerateAndGetSnapshot();
            world.Devices = [.. Enumerable.Range(0, OldApp is null ? 3 : 2).Select(_ => MiniLcmApiFixture.Create(seedWs: false))];
            foreach (var device in world.Devices) await device.InitializeAsync();
            if (OldApp is not null)
            {
                world._old = new OldDevice(world._fixture.Services.GetRequiredService<IOptions<HarmonyConfig>>().Value.MakeLcmCrdtSyncJsonOptions());
                await world._old.Start(OldApp, world.Devices[0].Api.ProjectData.Id);
            }
            for (var i = 0; i < 3; i++) await world.Sync(i);
            return world;
        }

        /// <param name="interrupted">the app is closed after the exchange, before it looks for late parts</param>
        public async Task Sync(int who, bool interrupted = false)
        {
            if (who == FieldWorks)
            {
                await SyncFieldWorks();
                return;
            }
            if (who == Old && _old is not null)
            {
                await ServerModel.SyncWith(_old);
                return;
            }
            var results = await Devices[who].DataModel.SyncWith(ServerModel);
            if (who == Old || interrupted) return;
            if ((await Devices[who].GetService<EntryRestoreService>().RestoreLateParts()).Length > 0) await Devices[who].DataModel.SyncWith(ServerModel);
            await Devices[who].GetService<SyncRepository>().UpdateSyncDate(DateTimeOffset.UtcNow, results.MissingFromLocal.Concat(results.MissingFromRemote).Select(c => c.Id));
        }

        public async Task<(int, int)> SyncFieldWorks()
        {
            var result = await _fixture.SyncService.Sync(Server, FwData, _snapshot);
            _snapshot = await _fixture.RegenerateAndGetSnapshot();
            return (result.CrdtChanges, result.FwdataChanges);
        }

        public async Task SyncAll()
        {
            for (var round = 0; round < 3; round++) for (var i = 0; i < Who.Length; i++) await Sync(i);
        }

        public async Task<Entry[]> Read(int who) => who == Old && _old is not null ? await _old.Read()
            : await (who == FieldWorks ? (IMiniLcmApi)FwData : Devices[who].Api).GetEntries().ToArrayAsync();

        public async Task Do(int who, string op, Guid entry, Guid sense = default, Guid example = default, object? value = null, Guid? previous = null, Guid? next = null, MoveKind kind = default, string text = "")
        {
            if (who == Old && _old is not null)
            {
                await _old.Do(op, new { entry, sense, example, value, previous, next, kind = kind.ToString(), text });
                return;
            }
            IMiniLcmApi api = who == FieldWorks ? FwData : Devices[who].Api;
            var between = new BetweenPosition(previous, next);
            await (op switch
            {
                "delete-word" => api.DeleteEntry(entry),
                "delete-sense" => api.DeleteSense(entry, sense),
                "delete-example" => api.DeleteExampleSentence(entry, sense, example),
                "add-sense" => api.CreateSense(entry, ((Sense)value!).Copy(), between),
                "add-example" => api.CreateExampleSentence(entry, sense, ((ExampleSentence)value!).Copy(), between),
                "move-sense" => api.MoveSense(entry, sense, between, kind),
                "move-example" => api.MoveExampleSentence(entry, sense, example, between, kind),
                "define" => api.UpdateSense(entry, sense, new UpdateObjectInput<Sense>().Set(s => s.Definition["en"], new RichString(text, "en"))),
                _ => throw new ArgumentException(op),
            });
        }

        public async Task<string[]> Orphans(int device)
        {
            await using var db = await Devices[device].GetService<Microsoft.EntityFrameworkCore.IDbContextFactory<LcmCrdtDbContext>>().CreateDbContextAsync();
            return [.. db.Senses.Where(s => !db.Entries.Any(e => e.Id == s.EntryId)).Select(s => $"sense {s.Id}"),
                .. db.ExampleSentences.Where(e => !db.Senses.Any(s => s.Id == e.SenseId)).Select(e => $"example {e.Id}")];
        }

        public async ValueTask DisposeAsync()
        {
            if (_old is not null) await _old.DisposeAsync();
            foreach (var device in Devices) await device.DisposeAsync();
            await _fixture.DisposeAsync();
        }
    }

    private static ExampleSentence NewExample(string text) => new() { Id = Guid.NewGuid(), Sentence = { ["en"] = new RichString(text, "en") } };
    private static Sense NewSense(string gloss, int examples) => new()
    {
        Id = Guid.NewGuid(),
        Gloss = { ["en"] = gloss },
        ExampleSentences = [.. Enumerable.Range(0, examples).Select(i => NewExample($"{gloss}{i}"))],
    };

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public async Task EverythingComesBackUnderItsParent(int seed) => (await Run(seed)).Lost.Should().BeEmpty();

    /// <summary>Set RESTORE_SEEDS=from-to to run more of them.</summary>
    [Fact]
    public async Task ManySeeds()
    {
        if (Environment.GetEnvironmentVariable("RESTORE_SEEDS")?.Split('-') is not [var from, var to]) return;
        int lost = 0, other = 0, inOldPlace = 0, failed = 0, all = 0;
        for (var seed = int.Parse(from); seed <= int.Parse(to); seed++)
        {
            all++;
            try
            {
                var result = await Run(seed);
                if (result.Lost.Length > 0) lost++;
                if (result.Order.Length > 0) other++;
                if (result.InOldPlace > 0) inOldPlace++;
                if (result.Lost.Length + result.Order.Length > 0) output.WriteLine($"seed {seed} LOST {string.Join("; ", result.Lost)} ORDER {string.Join("; ", result.Order)}{result.Log}\n");
            }
            catch (Exception e)
            {
                failed++;
                output.WriteLine($"seed {seed} FAILED {e.Message[..Math.Min(1500, e.Message.Length)]}\n{e.StackTrace?.Split('\n').FirstOrDefault(l => l.Contains("RandomRestoreWithOldApp"))}\n");
            }
        }
        output.WriteLine($"{all} histories, {failed} failed, {lost} lost something, {other} in another order, {inOldPlace} with a part in its old place");
        (lost + failed).Should().Be(0);
    }

    private record Result(string[] Lost, string[] Order, int InOldPlace, string Log);

    private static async Task<Result> Run(int seed)
    {
        var random = new Random(seed);
        var log = new StringBuilder();
        T? Pick<T>(IList<T> items) where T : class => items.Count == 0 ? null : items[random.Next(items.Count)];
        Entry[] entries = [.. new[] { "a", "b" }.Select(w => new Entry { Id = Guid.NewGuid(), LexemeForm = { ["en"] = w }, Senses = [NewSense($"{w}X", 2), NewSense($"{w}Y", 1), NewSense($"{w}Z", 0)] })];
        await using var actual = await World.Create(entries);
        await using var control = await World.Create(entries);
        var restores = 0;
        var moves = new List<(Guid Part, Guid From, Guid To)>();
        // The moves that each device, FieldWorks and then the server have
        HashSet<int>[] known = [.. Enumerable.Range(0, Who.Length + 1).Select(_ => new HashSet<int>())];
        // Where a part is since it was restored without the move that counts otherwise
        var wentBack = new HashSet<(Guid Part, Guid Place, Guid Instead)>();

        void Exchanged(int who)
        {
            known[^1].UnionWith(known[who]);
            known[who].UnionWith(known[^1]);
        }

        void Moved(int who, Guid part, Guid from, Guid to)
        {
            if (from == to) return;
            known[who].Add(moves.Count);
            moves.Add((part, from, to));
        }

        async Task Restore(int who, Func<Task> restore)
        {
            var before = Places(await actual.Read(who));
            await restore();
            var after = Places(await actual.Read(who));
            foreach (var (part, place) in after.Where(p => !before.ContainsKey(p.Key)))
            {
                foreach (var (i, move) in moves.Index().Where(m => m.Item.Part == part && m.Item.From == place))
                    if (!known[who].Contains(i) || !after.ContainsKey(move.To)) wentBack.Add((part, place, move.To));
            }
        }

        for (var step = 0; step < 16; step++)
        {
            var who = random.Next(Who.Length);
            var words = (await actual.Read(who)).OrderBy(e => e.LexemeForm["en"]).ToArray();
            void Log(string what) => log.Append($"\n  {step} {Who[who]}: {what}");
            var (word, target) = (Pick(words), Pick(words));
            if (word is null || target is null) continue;
            var sense = Pick(word.Senses);
            var example = sense is null ? null : Pick(sense.ExampleSentences);
            // Lexbox never heard of what FieldWorks changed since its last sync, so a delete there takes it along
            async Task BeforeDelete() { if (who == FieldWorks) { await actual.SyncFieldWorks(); await control.SyncFieldWorks(); Exchanged(who); } }
            (Guid? Previous, Guid? Next) Place(IEnumerable<Guid> siblings)
            {
                Guid?[] all = [null, .. siblings.Select(id => (Guid?)id), null];
                var i = random.Next(all.Length - 1);
                return (all[i], all[i + 1]);
            }
            async Task Both(string what, Func<World, Task> change) { Log(what); await change(actual); await change(control); }

            switch (random.Next(14))
            {
                case 0 or 1 when sense is not null:
                    await BeforeDelete();
                    if ((await actual.Read(who)).All(e => e.Senses.All(s => s.Id != sense.Id))) break;
                    var home = (await actual.Read(who)).Single(e => e.Senses.Any(s => s.Id == sense.Id));
                    Log($"delete {sense.Gloss["en"]}");
                    await actual.Do(who, "delete-sense", home.Id, sense.Id);
                    break;
                case 2 when example is not null:
                    await BeforeDelete();
                    if ((await actual.Read(who)).SelectMany(e => e.Senses).FirstOrDefault(s => s.ExampleSentences.Any(e => e.Id == example.Id)) is not { } owner) break;
                    Log($"delete example {example.Sentence["en"].GetPlainText()}");
                    await actual.Do(who, "delete-example", owner.EntryId, owner.Id, example.Id);
                    break;
                case 3 when random.Next(2) == 0:
                    await BeforeDelete();
                    if ((await actual.Read(who)).All(e => e.Id != word.Id)) break;
                    Log($"delete word {word.LexemeForm["en"]}");
                    await actual.Do(who, "delete-word", word.Id);
                    break;
                case 4 or 5 or 6 when who < Old:
                    var service = actual.Devices[who].GetService<EntryRestoreService>();
                    var gone = entries.Where(e => words.All(w => w.Id != e.Id)).ToArray();
                    if (gone.Length > 0)
                    {
                        Log($"restore word {gone[0].LexemeForm["en"]}");
                        await Restore(who, () => service.RestoreEntry(gone[0].Id));
                        restores++;
                        break;
                    }
                    if (Pick(await GetDeleted(service, word.Id)) is not { } deleted) break;
                    Log($"restore {deleted.Name}");
                    await Restore(who, () => service.RestorePart(deleted.Id));
                    restores++;
                    break;
                case 7:
                    var newSense = NewSense($"n{step}", 1);
                    var at = Place(word.Senses.Select(s => s.Id));
                    await Both($"add {word.LexemeForm["en"]}.n{step} after {word.Senses.Find(s => s.Id == at.Previous)?.Gloss["en"]}", w => w.Do(who, "add-sense", word.Id, value: newSense, previous: at.Previous, next: at.Next));
                    break;
                case 8 when sense is not null:
                    var newExample = NewExample($"e{step}");
                    at = Place(sense.ExampleSentences.Select(e => e.Id));
                    await Both($"add example e{step} to {sense.Gloss["en"]}", w => w.Do(who, "add-example", word.Id, sense.Id, value: newExample, previous: at.Previous, next: at.Next));
                    break;
                case 9 when sense is not null:
                    at = Place(target.Senses.Where(s => s.Id != sense.Id).Select(s => s.Id));
                    await Both($"move {sense.Gloss["en"]} to {target.LexemeForm["en"]} after {target.Senses.Find(s => s.Id == at.Previous)?.Gloss["en"]}",
                        w => w.Do(who, "move-sense", target.Id, sense.Id, previous: at.Previous, next: at.Next, kind: target.Id == word.Id ? MoveKind.Reorder : MoveKind.Reparent));
                    Moved(who, sense.Id, word.Id, target.Id);
                    break;
                case 10 when example is not null && Pick(target.Senses) is { } newOwner:
                    at = Place(newOwner.ExampleSentences.Where(e => e.Id != example.Id).Select(e => e.Id));
                    await Both($"move example {example.Sentence["en"].GetPlainText()} to {newOwner.Gloss["en"]}",
                        w => w.Do(who, "move-example", target.Id, newOwner.Id, example.Id, previous: at.Previous, next: at.Next, kind: newOwner.Id == sense!.Id ? MoveKind.Reorder : MoveKind.Reparent));
                    Moved(who, example.Id, sense!.Id, newOwner.Id);
                    break;
                case 11 when sense is not null:
                    await Both($"define {sense.Gloss["en"]}", w => w.Do(who, "define", word.Id, sense.Id, text: $"d{step}"));
                    break;
                default:
                    var interrupted = who < Old && random.Next(4) == 0;
                    Log(interrupted ? "interrupted sync" : "sync");
                    await actual.Sync(who, interrupted);
                    await control.Sync(who, interrupted);
                    Exchanged(who);
                    break;
            }
        }

        await actual.SyncAll();
        await control.SyncAll();
        for (var i = 0; i < 2 * Who.Length; i++) Exchanged(i % Who.Length);
        await AssertSame(actual, log.ToString());
        var last = actual.Devices[0].GetService<EntryRestoreService>();
        foreach (var entry in entries) await Restore(0, () => last.RestoreEntry(entry.Id));
        for (var found = true; found;)
        {
            found = false;
            foreach (var entry in entries)
            {
                if ((await GetDeleted(last, entry.Id)).FirstOrDefault() is not { } deleted) continue;
                await Restore(0, () => last.RestorePart(deleted.Id));
                found = true;
            }
        }
        await actual.SyncAll();
        await AssertSame(actual, log.ToString());

        var (result, expected) = (await actual.Read(FieldWorks), await control.Read(FieldWorks));
        var (places, expectedPlaces) = (Places(result), Places(expected));
        // Only those that are in their old place for one of the two reasons, and the rest of each has to be the same
        var old = places.Where(p => expectedPlaces.TryGetValue(p.Key, out var instead) && wentBack.Contains((p.Key, p.Value, instead))).ToDictionary();
        expected = WithPlaces(expected, old);
        string[] lost = [.. Parts(expected).Except(Parts(result)), .. Parts(result).Except(Parts(expected)).Select(p => $"extra {p}")];
        string[] order = [.. Describe(result).Zip(Describe(expected)).Where(p => p.First != p.Second).Select(p => $"{p.First} instead of {p.Second}")];
        foreach (var (part, place) in old) log.Append($"\n  {part} is back in {place} instead of {expectedPlaces[part]}");
        return new Result(lost, lost.Length > 0 || old.Count > 0 ? [] : order, old.Count, log.ToString());
    }

    private static Dictionary<Guid, Guid> Places(Entry[] entries) => entries.SelectMany(e => e.Senses.SelectMany(s => s.ExampleSentences
        .Select(x => (Part: x.Id, Place: s.Id)).Append((s.Id, e.Id)))).Concat(entries.Select(e => (e.Id, Guid.Empty))).ToDictionary();

    private static Entry[] WithPlaces(Entry[] entries, Dictionary<Guid, Guid> places)
    {
        foreach (var sense in entries.SelectMany(e => e.Senses).Where(s => places.ContainsKey(s.Id)).ToArray())
        {
            foreach (var entry in entries) entry.Senses.Remove(sense);
            entries.Single(e => e.Id == places[sense.Id]).Senses.Add(sense);
        }
        foreach (var example in entries.SelectMany(e => e.Senses).SelectMany(s => s.ExampleSentences).Where(e => places.ContainsKey(e.Id)).ToArray())
        {
            foreach (var sense in entries.SelectMany(e => e.Senses)) sense.ExampleSentences.Remove(example);
            entries.SelectMany(e => e.Senses).Single(s => s.Id == places[example.Id]).ExampleSentences.Add(example);
        }
        return entries;
    }

    private record Deleted(Guid Id, string Name);

    private static async Task<Deleted[]> GetDeleted(EntryRestoreService service, Guid entryId)
    {
        var parts = await service.GetDeletedParts(entryId);
        return [.. parts.Senses.Select(s => new Deleted(s.Id, s.Gloss["en"])), .. parts.ExampleSentences.Select(e => new Deleted(e.Id, e.Sentence["en"].GetPlainText()))];
    }

    private static async Task AssertSame(World world, string log)
    {
        var expected = Describe(await world.Read(FieldWorks));
        Describe(await world.Server.GetEntries().ToArrayAsync()).Should().Equal(expected, "server" + log);
        for (var i = 0; i < FieldWorks; i++) Describe(await world.Read(i)).Should().Equal(expected, Who[i] + log);
        (await world.Orphans(0)).Should().BeEmpty(log);
        (await world.SyncFieldWorks()).Should().Be((0, 0), log);
        await world.Devices[0].DataModel.RegenerateSnapshots();
        Describe(await world.Read(0)).Should().Equal(expected, "regenerated" + log);
    }

    private static string DefinitionOf(Sense sense) => sense.Definition.TryGetValue("en", out var text) ? text.GetPlainText() : "";

    private static HashSet<string> Parts(Entry[] entries) => [.. entries.SelectMany(e => e.Senses.SelectMany(s => s.ExampleSentences
        .Select(x => $"{x.Sentence["en"].GetPlainText()} in {s.Gloss["en"]}").Append($"{s.Gloss["en"]}:{DefinitionOf(s)} in {e.LexemeForm["en"]}")))];

    private static string[] Describe(Entry[] entries) => [.. entries.OrderBy(e => e.LexemeForm["en"]).Select(e => $"{e.LexemeForm["en"]}: "
        + string.Join(' ', e.Senses.Select(s => $"{s.Gloss["en"]}:{DefinitionOf(s)}[{string.Join(',', s.ExampleSentences.Select(x => x.Sentence["en"].GetPlainText()))}]")))];
}
