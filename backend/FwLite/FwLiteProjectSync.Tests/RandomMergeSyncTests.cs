using System.Reflection;
using FluentValidation;
using FwDataMiniLcmBridge;
using FwDataMiniLcmBridge.Tests.MiniLcmTests;
using FwLiteProjectSync.Tests.Fixtures;
using LcmCrdt;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MiniLcm;
using MiniLcm.Models;
using MiniLcm.SyncHelpers;
using MiniLcm.Tests;
using MiniLcm.Validators;
using SIL.LCModel;
using Xunit.Abstractions;

namespace FwLiteProjectSync.Tests;

/// <summary>
/// Random merges, undos and edits on both sides, with syncs in between, some of which are killed halfway.
/// After each round both sides are the same and the next sync has nothing to do. As long as nobody deletes anything, nothing is lost.
/// </summary>
[Trait("Category", "Integration")]
public class RandomMergeSyncTests(SyncFixture fixture, ITestOutputHelper output) : MergeSyncTestsBase(fixture)
{
    private static readonly int Histories = int.TryParse(Environment.GetEnvironmentVariable("MERGE_SYNC_HISTORIES"), out var count) ? count : 4;
    private const int Rounds = 5;

    private Random _random = null!;
    private int _count;
    private readonly List<string> _log = [];
    private readonly HashSet<string> _undoable = [];
    /// <summary>What FieldWorks combined, which leaves no trace of its own</summary>
    private readonly Dictionary<string, string> _combinedInFieldWorks = [];
    private HashSet<string> _synced = [];
    private ILookup<string, Guid> _syncedSensesOf = null!;

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public Task NothingIsLost(int seed) => Run(seed, withKills: false, withDeletes: false);

    [Theory]
    [InlineData(4)]
    [InlineData(5)]
    public Task WithSyncsThatAreKilled_NothingIsLost(int seed) => Run(seed, withKills: true, withDeletes: false);

    [Theory]
    [InlineData(6)]
    [InlineData(7)]
    public Task WithDeletes_BothSidesAreTheSame(int seed) => Run(seed, withKills: true, withDeletes: true);

    /// <summary>What only Lite has in a word is deleted with it when its merge isn't repeated, so this doesn't look for what is lost</summary>
    [Theory]
    [InlineData(8)]
    [InlineData(9)]
    public Task WhenMergesAreRepeatedOnlySometimes_BothSidesAreTheSame(int seed) => Run(seed, withKills: true, withDeletes: true, isSwitched: true);

    /// <summary>While merges of FieldWorks reach Lite as moves and a delete. Comments are deleted with the word then, so this doesn't look for them</summary>
    [Theory]
    [InlineData(10)]
    [InlineData(11)]
    public Task WhenMergesAreNotRepeated_NothingButCommentsIsLost(int seed) => Run(seed, withKills: true, withDeletes: false, isOff: true);

    /// <summary>
    /// The same, and each side only adds words to notes and glosses, never to the same one in one round. So all of them must be there in the end.
    /// Lite doesn't merge here, because then it chooses which texts stay
    /// </summary>
    [Theory]
    [InlineData(12, false)]
    [InlineData(13, true)]
    [InlineData(14, true)]
    public Task WhenMergesAreNotRepeated_NoTextIsLost(int seed, bool withKills) => Run(seed, withKills, withDeletes: false, isOff: true, onlyAddsTexts: true);

    private bool _isOff;
    private bool _onlyAddsTexts;
    private readonly List<string> _typed = [];
    private readonly Dictionary<Guid, string> _typedBy = [];

    private async Task Run(int seed, bool withKills, bool withDeletes, bool isSwitched = false, bool isOff = false, bool onlyAddsTexts = false)
    {
        (_isOff, _onlyAddsTexts) = (isOff, onlyAddsTexts);
        if (isOff) Fixture.SyncConfig.RepeatFieldWorksMergesInCrdt = false;
        for (var i = 0; i < Histories; i++)
        {
            _random = new Random(seed * 10_000 + i);
            foreach (var collection in new ICollection<string>[] { _log, _undoable, _synced, _typed }) collection.Clear();
            _combinedInFieldWorks.Clear();
            Names.Clear();
            try
            {
                await RunHistory(withKills, withDeletes, isSwitched);
            }
            catch (Exception)
            {
                output.WriteLine($"seed {seed}, history {i}:\n" + string.Join('\n', _log));
                throw;
            }
            await DisposeAsync();
        }
    }

    private async Task RunHistory(bool withKills, bool withDeletes, bool isSwitched)
    {
        for (var i = 0; i < 4; i++) await CreateEntry(FwData, NextName("W"), Sense(NextName("s"), NextName("e")), Sense(NextName("s"), NextName("e")));
        await Import();
        await Synced();
        for (var round = 0; round < Rounds; round++)
        {
            _typedBy.Clear();
            for (var i = _random.Next(2, 7); i > 0; i--)
            {
                if (_random.Next(2) == 0) await LiteDoesSomething(withDeletes);
                else await FieldWorksDoesSomething(withDeletes);
            }
            if (isSwitched) Switch();
            if (withKills && _random.Next(2) == 0) await KilledSync();
            if (isSwitched) Switch();
            if (withKills && _random.Next(3) == 0)
            {
                await LiteDoesSomething(withDeletes);
                await FieldWorksDoesSomething(withDeletes);
            }
            Log("sync");
            await Sync();
            // Syncs aren't always done at once: FieldWorks gives a word with a new component a type and corrects homograph numbers
            await Sync();
            Log("  " + await ShouldBeInSync());
            if (!withDeletes) await ShouldHaveEverything();
            await Synced();
        }
    }

    private void Switch()
    {
        var isOn = Fixture.SyncConfig.RepeatFieldWorksMergesInCrdt = _random.Next(2) == 0;
        Log($"  merges in FieldWorks are {(isOn ? "" : "not ")}repeated");
    }

    protected override Guid NewId()
    {
        var id = new byte[16];
        _random.NextBytes(id);
        return new Guid(id);
    }

    private void Log(string what) => _log.Add(what);
    private string NextName(string prefix) => prefix + ++_count;
    private T Pick<T>(IReadOnlyList<T> items) => items[_random.Next(items.Count)];

    private async Task Synced()
    {
        var entries = await FwData.GetAllEntries().ToArrayAsync();
        _syncedSensesOf = entries.SelectMany(e => e.Senses.Select(s => (Entry: Names[e.Id], s.Id))).ToLookup(s => s.Entry, s => s.Id);
        _synced = [.. entries.Select(e => Names[e.Id]), .. entries.SelectMany(e => e.Senses).Where(s => s.ExampleSentences.Count > 0).Select(s => Names[s.Id])];
    }

    private async Task<Entry[]> Entries(IMiniLcmApi api) => [.. (await api.GetAllEntries().ToArrayAsync()).OrderBy(e => Names[e.Id], StringComparer.Ordinal)];

    private async Task<(string Source, string Into, (string, string)[] Combine)?> PickMerge(IMiniLcmApi api)
    {
        var entries = await Entries(api);
        if (entries.Length < 3) return null;
        var (source, into) = (Pick(entries), Pick(entries));
        if (source == into) return null;
        List<(string, string)> combine = [];
        foreach (var sense in source.Senses)
        {
            if (into.Senses.Count > 0 && _random.Next(3) == 0) combine.Add((Names[sense.Id], Names[Pick(into.Senses).Id]));
        }
        return (Names[source.Id], Names[into.Id], [.. combine]);
    }

    private async Task LiteDoesSomething(bool withDeletes)
    {
        // As an app does it, which refuses some merges
        var api = TestMiniLcmWrappers.CreateValidationFactory().Create(Crdt);
        var action = _random.Next(withDeletes ? 12 : 10);
        if (_onlyAddsTexts && action < 5) await Edit(Crdt, api, "Lite", delete: false);
        else if (action < 4)
        {
            if (await PickMerge(Crdt) is not var (source, into, combine)) return;
            var target = await Entry(Crdt, into);
            var result = target.Copy();
            if (_random.Next(3) == 0) result.LexemeForm["en"] = (await Entry(Crdt, source)).LexemeForm["en"];
            if (_random.Next(3) == 0) result.Note["en"] = new RichString(NextName("note"), "en");
            try
            {
                await api.MergeEntries(await Entry(Crdt, source), target, result, combine.ToDictionary(c => Id(c.Item1), c => Id(c.Item2)));
            }
            catch (ValidationException)
            {
                return;
            }
            _undoable.Add(source);
            Log($"Lite merges {source} into {into} [{string.Join(", ", combine)}]{(result.LexemeForm["en"] == target.LexemeForm["en"] ? "" : " with its headword")}");
        }
        else if (action == 4 && _undoable.Count > 0)
        {
            var name = Pick(_undoable.Order().ToArray());
            _undoable.Remove(name);
            if (await MergedInto(name) is null) return;
            await Crdt.UndoMergeEntries(Id(name));
            Log($"Lite undoes the merge of {name}");
        }
        else if (action == 5)
        {
            var entries = await Entries(Crdt);
            if (entries.Length == 0) return;
            var entry = Pick(entries);
            var subject = Names[entry.Senses.Count > 0 && _random.Next(2) == 0 ? Pick(entry.Senses).Id : entry.Id];
            var name = NextName("t");
            await Comment(subject, name);
            Log($"Lite comments {name} on {subject}");
        }
        else await Edit(Crdt, api, "Lite", withDeletes && action > 9);
    }

    private async Task FieldWorksDoesSomething(bool withDeletes)
    {
        var action = _random.Next(withDeletes ? 12 : 10);
        if (action < 3)
        {
            if (await PickMerge(FwData) is not var (source, into, combine)) return;
            // Only what leaves a trace, see MergedEntries.Find: a synced meaning that isn't combined, or whose example is,
            // and none that went to a third word
            combine = [.. combine.Where(c => _synced.Contains(c.Item1))];
            var isTraceable = (await Entry(FwData, source)).Senses.Any(s => _synced.Contains(Names[s.Id]))
                && (await Entries(FwData)).Where(e => e.Id != Id(source) && e.Id != Id(into)).SelectMany(e => e.Senses).All(s => !_syncedSensesOf[source].Contains(s.Id));
            if (!isTraceable) return;
            try
            {
                MergeInFieldWorks(source, into, combine);
            }
            catch (ArgumentException)
            {
                // liblcm refuses to close a loop
                return;
            }
            foreach (var (sense, intoSense) in combine) _combinedInFieldWorks[sense] = intoSense;
            Log($"FieldWorks merges {source} into {into} [{string.Join(", ", combine)}]");
        }
        else if (action is 3 or 4)
        {
            var entries = await Entries(FwData);
            if (entries.Length == 0) return;
            var (from, to) = (Pick(entries), Pick(entries));
            if (from.Senses.Count == 0 || from == to) return;
            var sense = Pick(from.Senses);
            await FwData.MoveSense(to.Id, sense.Id, new BetweenPosition(null, null), MoveKind.Reparent);
            Log($"FieldWorks moves {Names[sense.Id]} to {Names[to.Id]}");
        }
        else if (action == 5)
        {
            var entries = (await Entries(FwData)).Where(e => e.Senses.Count > 0).ToArray();
            if (entries.Length == 0) return;
            var sense = Names[Pick(Pick(entries).Senses).Id];
            var name = NextName("p");
            await AddPicture(FwData, sense, name);
            Log($"FieldWorks adds {name} to {sense}");
        }
        else await Edit(FwData, FwData, "FieldWorks", withDeletes && action > 9);
    }

    private async Task Edit(IMiniLcmApi read, IMiniLcmApi api, string who, bool delete)
    {
        var entries = await Entries(read);
        if (entries.Length == 0) return;
        var entry = Pick(entries);
        var name = Names[entry.Id];
        if (delete)
        {
            if (entry.Senses.Count > 0 && _random.Next(2) == 0)
            {
                var sense = Pick(entry.Senses).Id;
                await api.DeleteSense(entry.Id, sense);
                Log($"{who} deletes {Names[sense]}");
                return;
            }
            await api.DeleteEntry(entry.Id);
            Log($"{who} deletes {name}");
            return;
        }
        switch (_random.Next(6))
        {
            case 0:
                var word = NextName("W");
                await CreateEntry(api, word, Sense(NextName("s"), NextName("e")));
                Log($"{who} creates {word} with {Names.Last(n => n.Value.StartsWith('s')).Value}");
                break;
            case 1:
                var added = NextName("s");
                await AddSense(api, name, Sense(added, NextName("e")));
                Log($"{who} adds {added} to {name}");
                break;
            case 2 when entry.Senses.Count > 0:
                var into = Pick(entry.Senses).Id;
                var example = NextName("e");
                await api.CreateExampleSentence(entry.Id, into, new() { Id = New(example), Sentence = { { "en", new RichString(example, "en") } } });
                Log($"{who} adds {example} to {Names[into]}");
                break;
            case 3:
                if (_onlyAddsTexts)
                {
                    await AddTexts(entry, api, who);
                    break;
                }
                var text = NextName("edit");
                await Edit(api, name, e =>
                {
                    e.CitationForm["en"] = text;
                    if (e.Senses.Count > 0) e.Senses[0].Gloss["en"] = text;
                });
                Log($"{who} edits {name}: {text}");
                break;
            case 4 or 5:
                var other = Pick(entries);
                if (other == entry) return;
                var toSense = other.Senses.Count > 0 && _random.Next(2) == 0 ? Names[Pick(other.Senses).Id] : null;
                var isVariant = _random.Next(2) == 0;
                try
                {
                    if (isVariant) await VariantLink(api, name, Names[other.Id], toSense, NextName("link"), LexEntryTypeTags.kguidLexTypSpellingVar);
                    else await Component(api, name, Names[other.Id], toSense);
                }
                catch (Exception e) when (e is ValidationException or InvalidOperationException)
                {
                    // A loop, or the link is there already
                    return;
                }
                Log($"{who} links {name}{(isVariant ? "~" : ">")}{toSense ?? Names[other.Id]}");
                break;
        }
    }

    private async Task AddTexts(Entry entry, IMiniLcmApi api, string who)
    {
        var note = _random.Next(2) == 0;
        var sense = entry.Senses.FirstOrDefault();
        if (!note && sense is null) return;
        var id = note ? entry.Id : sense!.Id;
        if (_typedBy.TryGetValue(id, out var other) && other != who) return;
        _typedBy[id] = who;
        var text = NextName("text") + ".";
        await Edit(api, Names[entry.Id], e =>
        {
            if (note) e.Note["en"] = new RichString(e.Note.TryGetValue("en", out var old) ? old.GetPlainText() + ", " + text : text, "en");
            else e.Senses[0].Gloss["en"] += ", " + text;
        });
        _typed.Add(text);
        Log($"{who} types {text} in {Names[id]}");
    }

    /// <summary>
    /// Stops at a random write to either side. FieldWorks wasn't saved then, so it is as before. Or after saving it, before the snapshot is.
    /// </summary>
    private async Task KilledSync()
    {
        var undo = FwData.Cache.ActionHandlerAccessor;
        var before = undo.UndoableSequenceCount;
        var writes = _random.Next(1, 30);
        var services = Fixture.Services;
        var sync = new CrdtFwdataProjectSyncService(
            services.GetRequiredService<MiniLcmImport>(),
            services.GetRequiredService<ILogger<CrdtFwdataProjectSyncService>>(),
            new KillingFactory(services.GetRequiredService<MiniLcmValidators>(), () => writes-- <= 0),
            services.GetRequiredService<CrdtProjectsService>(),
            services.GetRequiredService<FwDataFactory>(),
            services.GetRequiredService<IOptions<FwLiteProjectSyncConfig>>());
        try
        {
            await sync.Sync(Crdt, FwData, await SavedSnapshot());
            Log("sync, killed before the snapshot");
        }
        catch (Exception e) when (e is KilledException or { InnerException: KilledException } or { InnerException.InnerException: KilledException })
        {
            while (undo.UndoableSequenceCount > before) undo.Undo();
            Log("sync, killed halfway");
        }
    }

    private class KilledException : Exception;

    private class KillingFactory(MiniLcmValidators validators, Func<bool> isKilled) : MiniLcmApiValidationWrapperFactory(validators)
    {
        public override IMiniLcmApi Create(IMiniLcmApi api)
        {
            var proxy = DispatchProxy.Create<IMiniLcmApi, KillingProxy>();
            ((KillingProxy)(object)proxy).Set(base.Create(api), isKilled);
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

    private async Task ShouldHaveEverything()
    {
        var entries = await Entries(Crdt);
        var there = entries.Select(e => Names[e.Id])
            .Concat(entries.SelectMany(e => e.Senses).SelectMany(s => s.ExampleSentences.Select(e => e.Id).Concat(s.Pictures.Select(p => p.Id)).Append(s.Id)).Select(id => Names[id]))
            .ToHashSet();
        List<string> lost = [];
        foreach (var name in Names.Values.Where(n => n[0] is not 'W' && !there.Contains(n)))
        {
            if (name[0] == 't' && (_isOff || name.StartsWith("text"))) continue;
            if (name[0] == 't' ? await SubjectOf(name) is { } subject && there.Contains(subject) : name[0] == 's' && await IsPartOfAnother(name)) continue;
            lost.Add(name);
        }
        var texts = string.Join('\n', entries.SelectMany(e => e.Senses.Select(s => s.Gloss["en"]).Append(e.Note.TryGetValue("en", out var note) ? note.GetPlainText() : "")));
        lost.AddRange(_typed.Where(text => !texts.Contains(text, StringComparison.Ordinal)));
        lost.Should().BeEmpty();

        async Task<bool> IsPartOfAnother(string sense)
        {
            for (var i = 0; i < 20 && !there.Contains(sense); i++)
            {
                if (await Latest<Sense>(sense) is { Merged.IntoId: var id }) sense = Names[id];
                else if (_combinedInFieldWorks.TryGetValue(sense, out var into)) sense = into;
                else return false;
            }
            return there.Contains(sense);
        }
    }
}
