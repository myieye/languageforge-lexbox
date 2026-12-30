using System.Text.Json;
using FluentValidation;
using FwLiteProjectSync.Tests.Fixtures;
using LcmCrdt;
using LcmCrdt.Data;
using LexCore.Sync;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using MiniLcm;
using MiniLcm.Exceptions;
using MiniLcm.Models;
using MiniLcm.SyncHelpers;
using MiniLcm.Tests;
using SIL.Harmony;
using SIL.Harmony.Config;
using SIL.LCModel;
using SIL.LCModel.Core.Cellar;
using SIL.LCModel.Infrastructure;
using Xunit.Abstractions;

namespace FwLiteProjectSync.Tests;

/// <summary>
/// Random changes on two devices and in FieldWorks: subsenses, merges, undos, moves, deletes and restores, together with custom texts, links to senses,
/// reversal entries and reviewed marks. After each round everybody has the same, a replay changes nothing, and the next sync with FieldWorks is empty.
/// </summary>
[Trait("Category", "Integration")]
public class RandomTreeSyncTests(ITestOutputHelper output)
{
    private static readonly int Histories = int.TryParse(Environment.GetEnvironmentVariable("TREE_SYNC_HISTORIES"), out var count) ? count : 2;
    private static readonly int First = int.TryParse(Environment.GetEnvironmentVariable("TREE_SYNC_FIRST"), out var first) ? first : 0;
    private const int Rounds = 4;

    [Theory]
    [InlineData(1, false)]
    [InlineData(2, false)]
    [InlineData(3, true)]
    public async Task EverybodyHasTheSame(int seed, bool withDeletes)
    {
        List<string> failures = [];
        for (var i = First; i < First + Histories; i++)
        {
            await using var history = new History(new Random(seed * 10_000 + i), withDeletes);
            try
            {
                await history.Run();
                output.WriteLine(string.Join('\n', history.Log.Prepend($"seed {seed}, history {i}: fine")));
            }
            catch (Exception e)
            {
                output.WriteLine($"seed {seed}, history {i}:\n{string.Join('\n', history.Log)}\n{e}\n");
                failures.Add($"history {i}: {e.Message}");
            }
        }
        failures.Should().BeEmpty();
    }

    private sealed class History(Random random, bool withDeletes) : IAsyncDisposable
    {
        private readonly SwapSyncFixture _project = new();
        private readonly Dictionary<Guid, string> _names = [];
        private readonly Dictionary<string, SwapSyncFixture.Device> _devices = [];
        private readonly HashSet<Guid> _withText = [];
        private readonly HashSet<Guid> _merged = [];
        private readonly HashSet<string> _texts = [];
        /// <summary>What a device writes in the same round as a merge can lose to the text that the merge writes, as for every other text</summary>
        private readonly HashSet<string> _newTexts = [];
        private bool _liteMerges;
        private IReversalIndex _index = null!;
        private int _count;

        public List<string> Log { get; } = [];

        public async Task Run()
        {
            await _project.InitializeAsync();
            var fieldWorks = _project.FieldWorks;
            fieldWorks.ReadCustomFieldValues = true;
            foreach (var classId in new[] { LexEntryTags.kClassId, LexSenseTags.kClassId })
            {
                var field = new FieldDescription(fieldWorks.Cache) { Class = classId, Name = "Text", Userlabel = "Text", HelpString = "", Type = CellarPropertyType.String, WsSelector = -1 };
                _project.InFieldWorks(field.UpdateCustomField);
            }
            _project.InFieldWorks(() =>
            {
                _index = Create<IReversalIndexFactory>().Create();
                fieldWorks.Cache.LangProject.LexDbOA.ReversalIndexesOC.Add(_index);
                _index.WritingSystem = "en";
            });
            for (var i = 0; i < 4; i++)
            {
                var entry = await fieldWorks.CreateEntry(NewEntry(3));
                Nest(entry.Senses[1].Id, entry.Senses[0].Id);
                if (i % 2 == 0) Nest(entry.Senses[2].Id, entry.Senses[1].Id);
                AddReversalEntry(entry.Senses[random.Next(3)].Id);
            }
            await _project.FirstSync();
            foreach (var name in new[] { "Ann", "Ben" })
            {
                _devices[name] = await _project.AddDevice();
                await _devices[name].Get<CurrentProjectService>().UpdateLastUser(name, name);
            }
            Log.Add(await Show(_project.Server));
            for (var round = 0; round < Rounds; round++)
            {
                for (var i = random.Next(4, 10); i > 0; i--)
                {
                    var who = random.Next(3);
                    if (who == 2) await InFieldWorks();
                    else await OnDevice(who == 0 ? "Ann" : "Ben");
                    if (random.Next(6) == 0) await _devices[random.Next(2) == 0 ? "Ann" : "Ben"].Sync();
                }
                foreach (var name in random.Next(2) == 0 ? new[] { "Ann", "Ben" } : ["Ben", "Ann"]) await _devices[name].Sync();
                Log.Add($"sync {await _project.SyncWithFieldWorks()}, then {await _project.SyncWithFieldWorks()}");
                foreach (var device in _devices.Values) await device.Sync();
                Log.Add("  " + await Show(_project.Server));
                if (!_liteMerges) _texts.UnionWith(_newTexts);
                _newTexts.Clear();
                _liteMerges = false;
                await Check();
            }
        }

        private async Task Check()
        {
            var (server, model) = (_project.Server, _project.ServerModel);
            (await Show(server)).Should().Be(await Show(_project.FieldWorks), "FieldWorks has this");
            SyncTests.AssertSnapshotsAreEquivalent(await _project.FieldWorks.TakeProjectSnapshot(), await server.TakeProjectSnapshot());

            var stored = await Stored(model, _project.Services);
            foreach (var (name, device) in _devices) ShouldBeTheSame(await Stored(device.Model, device.Services), stored, name);
            var reviews = await Reviews(server);
            await model.RegenerateSnapshots();
            ShouldBeTheSame(await Stored(model, _project.Services), stored, "a replay");
            (await Reviews(server)).Should().Be(reviews, "a replay changes no review");
            foreach (var (name, device) in _devices) (await Reviews(device.Api)).Should().Be(reviews, name);

            (await _project.SyncWithFieldWorks()).Should().Be(new SyncResult(0, 0), "nothing is left to sync");
            (await Reviews(server)).Should().Be(reviews, "an empty sync asks for no check");
            if (withDeletes) return;

            var entries = await server.GetAllEntries().ToArrayAsync();
            var there = entries.SelectMany(e => e.Senses.SelectMany(s => s.ExampleSentences.Select(x => x.Id).Append(s.Id))).ToHashSet();
            var lost = _names.Where(n => n.Value[0] is 's' or 'x' && !there.Contains(n.Key) && !_merged.Contains(n.Key)).Select(n => n.Value);
            lost.Should().BeEmpty();
            var texts = string.Join(' ', entries.SelectMany(e => e.Senses.Select(s => s.CustomFields).Append(e.CustomFields)).SelectMany(c => c!.Texts.Values).Select(t => t["en"].GetPlainText()));
            _texts.Where(t => !texts.Contains(t)).Should().BeEmpty();
        }

        private static void ShouldBeTheSame(Dictionary<Guid, string> actual, Dictionary<Guid, string> expected, string who)
        {
            actual.Keys.Should().BeEquivalentTo(expected.Keys, who);
            foreach (var (id, json) in expected) actual[id].Should().Be(json, who);
        }

        private static async Task<Dictionary<Guid, string>> Stored(DataModel model, IServiceProvider services)
        {
            var options = services.GetRequiredService<IOptions<HarmonyConfig>>().Value.JsonSerializerOptions;
            await using var db = await services.GetRequiredService<IDbContextFactory<LcmCrdtDbContext>>().CreateDbContextAsync();
            var ids = await db.Set<SIL.Harmony.Core.ChangeEntity<SIL.Harmony.Changes.IChange>>().Select(c => c.EntityId).Distinct().ToArrayAsync();
            Dictionary<Guid, string> stored = [];
            foreach (var id in ids) stored[id] = JsonSerializer.Serialize<object?>(await model.GetLatest<IObjectWithId>(id), options);
            return stored;
        }

        private static async Task<string> Reviews(CrdtMiniLcmApi api)
        {
            var ids = await api.GetAllEntries().Select(e => e.Id).OrderBy(id => id).ToArrayAsync();
            return string.Join('\n', (await api.GetEntryReviews(ids)).Select(r => $"{r.EntryId} {r.State}"));
        }

        private async Task<string> Show(IMiniLcmApi api)
        {
            var entries = (await api.GetAllEntries().ToArrayAsync()).OrderBy(e => Name(e.Id), StringComparer.Ordinal).ToArray();
            return string.Join(' ', entries.Select(e =>
            {
                var numbers = SenseNumbers.Of(e.Senses);
                return $"{Name(e.Id)}({string.Join(' ', e.Senses.Select(s => $"{numbers[s.Id]}:{Name(s.Id)}"))})"
                    + string.Concat(e.Components.Select(c => ">" + Name(c.ComponentSenseId ?? c.ComponentEntryId)))
                    + string.Concat(e.VariantOf.Select(v => "~" + Name(v.MainSenseId ?? v.MainEntryId)));
            }));
        }

        private string Name(Guid id) => _names.GetValueOrDefault(id, "?");
        private Guid New(string prefix)
        {
            var id = Guid.NewGuid();
            _names[id] = prefix + ++_count;
            return id;
        }
        private T Pick<T>(IReadOnlyList<T> items) => items[random.Next(items.Count)];
        private T Create<T>() where T : class => _project.FieldWorks.Cache.ServiceLocator.GetInstance<T>();

        private Sense NewSense()
        {
            var id = New("s");
            var exampleId = New("x");
            return new() { Id = id, Gloss = { ["en"] = Name(id) }, ExampleSentences = [new() { Id = exampleId, Sentence = { ["en"] = new RichString(Name(exampleId), "en") } }] };
        }

        private Entry NewEntry(int senses)
        {
            var id = New("W");
            return new() { Id = id, LexemeForm = { ["en"] = Name(id) }, Senses = [.. Enumerable.Range(0, senses).Select(_ => NewSense())] };
        }

        private void Nest(Guid senseId, Guid? parentId)
        {
            var sense = _project.FieldWorks.SenseRepository.GetObject(senseId);
            var siblings = parentId is { } id ? _project.FieldWorks.SenseRepository.GetObject(id).SensesOS : sense.Entry.SensesOS;
            // Add would put one that is already there in twice
            _project.InFieldWorks(() => siblings.Insert(siblings.Count, sense));
        }

        private void AddReversalEntry(params Guid[] senses) => _project.InFieldWorks(() =>
        {
            var entry = Create<IReversalIndexEntryFactory>().Create();
            _index.EntriesOC.Add(entry);
            entry.ReversalForm.set_String(_project.FieldWorks.Cache.DefaultAnalWs, $"r{++_count}");
            foreach (var id in senses) entry.SensesRS.Add(_project.FieldWorks.SenseRepository.GetObject(id));
        });

        private async Task InFieldWorks()
        {
            var api = _project.FieldWorks;
            var entries = await api.GetAllEntries().OrderBy(e => Name(e.Id), StringComparer.Ordinal).ToArrayAsync();
            var entry = Pick(entries.Where(e => e.Senses.Count > 1).DefaultIfEmpty(entries[0]).ToArray());
            var lex = _project.LexEntry(entry.Id);
            switch (random.Next(withDeletes ? 9 : 7))
            {
                case 0 or 1 or 2 when entry.Senses.Count > 1:
                    var sense = api.SenseRepository.GetObject(Pick(entry.Senses).Id);
                    var parents = lex.AllSenses.Where(s => !sense.AllSenses.Contains(s)).ToArray();
                    if (parents.Length == 0 || random.Next(3) == 0) parents = [];
                    var parent = parents.Length == 0 ? null : Pick(parents);
                    Nest(sense.Guid, parent?.Guid);
                    Log.Add($"FieldWorks puts {Name(sense.Guid)} under {(parent is null ? "nothing" : Name(parent.Guid))}");
                    return;
                case 3:
                    var linked = entries.SelectMany(e => e.Senses).ToArray();
                    if (linked.Length < 2) return;
                    Guid[] ids = [.. new[] { Pick(linked).Id, Pick(linked).Id }.Distinct()];
                    AddReversalEntry(ids);
                    Log.Add($"FieldWorks adds a reversal entry for {string.Join(',', ids.Select(Name))}");
                    return;
                case 4 or 5:
                    await AddText(api, entry, "FieldWorks");
                    return;
                case 6 when entry.Senses.Count > 1:
                    var (from, into) = (lex.AllSenses.First(), lex.AllSenses.Last());
                    if (from == into || from.AllSenses.Contains(into)) return;
                    _merged.Add(from.Guid);
                    _project.InFieldWorks(() => into.MergeObject(from, true));
                    Log.Add($"FieldWorks merges {Name(from.Guid)} into {Name(into.Guid)}");
                    return;
                case 7 when entry.Senses.Count > 0:
                    var deleted = Pick(entry.Senses).Id;
                    _project.InFieldWorks(() => api.SenseRepository.GetObject(deleted).Delete());
                    Log.Add($"FieldWorks deletes {Name(deleted)} with its subsenses");
                    return;
                case 8 when entries.Length > 3:
                    await api.DeleteEntry(entry.Id);
                    Log.Add($"FieldWorks deletes {Name(entry.Id)}");
                    return;
            }
        }

        private async Task AddText(IMiniLcmApi api, Entry entry, string who)
        {
            var sense = entry.Senses.Count > 0 && random.Next(3) > 0 ? Pick(entry.Senses) : null;
            var field = CustomFieldDefinition.MakeId(sense is null ? CustomFieldClass.Entry : CustomFieldClass.Sense, "String", "Text");
            // each only once, because the later text of two wins
            if ((sense is null ? entry.CustomFields : sense.CustomFields)?.Texts.ContainsKey(field) is true || !_withText.Add(sense?.Id ?? entry.Id)) return;
            var text = $"c{++_count}.";
            CustomFieldText[] texts = [new(field, "en", new RichString(text, "en"))];
            if (sense is null) await api.SetCustomFieldTexts<Entry>(entry.Id, entry.Id, texts);
            else await api.SetCustomFieldTexts<Sense>(entry.Id, sense.Id, texts);
            (who == "FieldWorks" ? _texts : _newTexts).Add(text);
            Log.Add($"{who} writes {text} on {Name(sense?.Id ?? entry.Id)}");
        }

        private async Task OnDevice(string who)
        {
            var device = _devices[who];
            var api = device.Api;
            var app = TestMiniLcmWrappers.CreateValidationFactory().Create(api);
            var entries = await api.GetAllEntries().OrderBy(e => Name(e.Id), StringComparer.Ordinal).ToArrayAsync();
            if (entries.Length < 2) return;
            var (entry, other) = (Pick(entries), Pick(entries));
            try
            {
                switch (random.Next(withDeletes ? 18 : 14))
                {
                    case 0 or 1 when entry != other:
                        // Any of the two words' senses can become part of any other, also of its own subsense
                        var all = entry.Senses.Concat(other.Senses).Select(s => s.Id).ToArray();
                        var remaining = all.Where(_ => random.Next(4) > 0).ToArray();
                        var combine = remaining.Length == 0 ? [] : all.Except(remaining).ToDictionary(id => id, _ => Pick(remaining));
                        await app.MergeEntries(entry, other, other.Copy(), combine);
                        _merged.UnionWith(combine.Keys);
                        _liteMerges = true;
                        Log.Add($"{who} merges {Name(entry.Id)} into {Name(other.Id)} [{string.Join(' ', combine.Select(c => $"{Name(c.Key)}>{Name(c.Value)}"))}]");
                        return;
                    case 2 or 3:
                        var merged = await MergedWords(device);
                        if (merged.Length == 0) return;
                        var undone = Pick(merged);
                        await app.UndoMergeEntries(undone);
                        _liteMerges = true;
                        Log.Add($"{who} undoes the merge of {Name(undone)}");
                        return;
                    case 4 or 5 when entry.Senses.Count > 1:
                        var (moved, after) = (Pick(entry.Senses).Id, Pick(entry.Senses).Id);
                        if (moved == after) return;
                        await app.MoveSense(entry.Id, moved, Below(entry, after, moved));
                        Log.Add($"{who} moves {Name(moved)} below {Name(after)}");
                        return;
                    case 6 when entry != other && entry.Senses.Count > 0:
                        var sense = Pick(entry.Senses).Id;
                        var place = other.Senses.Count == 0 ? (Guid?)null : Pick(other.Senses).Id;
                        await app.MoveSense(other.Id, sense, place is { } id ? Below(other, id, sense) : new BetweenPosition(null, null), MoveKind.Reparent);
                        Log.Add($"{who} moves {Name(sense)} to {Name(other.Id)} below {(place is { } p ? Name(p) : "nothing")}");
                        return;
                    case 7:
                        var added = NewSense();
                        await app.CreateSense(entry.Id, added, entry.Senses.Count == 0 ? null : Below(entry, Pick(entry.Senses).Id, added.Id));
                        Log.Add($"{who} adds {Name(added.Id)} to {Name(entry.Id)}");
                        return;
                    case 8:
                        await AddText(app, entry, who);
                        return;
                    case 9 when entry != other:
                        var target = other.Senses.Count == 0 ? (Guid?)null : Pick(other.Senses).Id;
                        await app.CreateComplexFormComponent(ComplexFormComponent.FromEntries(entry, other, target));
                        Log.Add($"{who} links {Name(entry.Id)}>{Name(target ?? other.Id)}");
                        return;
                    case 10 when entry != other:
                        var main = other.Senses.Count == 0 ? (Guid?)null : Pick(other.Senses).Id;
                        await app.CreateVariant(Variant.FromEntries(entry, other, main));
                        Log.Add($"{who} links {Name(entry.Id)}~{Name(main ?? other.Id)}");
                        return;
                    case 11 or 12:
                        await api.MarkReviewed([.. (await api.GetEntryReviews([entry.Id])).Select(r => new CheckedEntry(r.EntryId, r.Seen))]);
                        Log.Add($"{who} marks {Name(entry.Id)}");
                        return;
                    case 13 when entry.Senses.Count > 0:
                        await Restore(device, who, Pick(entry.Senses).Id);
                        return;
                    case 14 or 15 when entry.Senses.Count > 0:
                        var deleted = Pick(entry.Senses).Id;
                        await app.DeleteSense(entry.Id, deleted);
                        Log.Add($"{who} deletes {Name(deleted)}");
                        return;
                    case 16 when entries.Length > 3:
                        await app.DeleteEntry(entry.Id);
                        Log.Add($"{who} deletes {Name(entry.Id)}");
                        return;
                    case 17:
                        var words = _names.Where(n => n.Value[0] == 'W' && entries.All(e => e.Id != n.Key)).Select(n => n.Key).ToArray();
                        if (words.Length == 0) return;
                        var word = Pick(words);
                        await device.Get<EntryRestoreService>().RestoreEntry(word);
                        Log.Add($"{who} restores {Name(word)}");
                        return;
                }
            }
            catch (Exception e) when (e is ValidationException or InvalidOperationException or NotFoundException)
            {
                Log.Add($"{who} is refused: {e.Message}");
            }
        }

        private async Task Restore(SwapSyncFixture.Device device, string who, Guid id)
        {
            var versions = await device.Get<HistoryService>().GetHistory(id);
            var first = versions[0].CommitId;
            var service = device.Get<VersionRestoreService>();
            if ((await service.GetVersionRestores(first, id)).Restore is not { } restore) return;
            (await service.RestoreVersion(first, id, undo: false, restore.CurrentSnapshotId)).Should().BeTrue();
            // The dialog shows which texts the version doesn't have, and the user agreed. Any other text still has to be there
            var (shown, kept) = (CustomText(restore.Current), CustomText(restore.Restored));
            string[] taken = [.. _texts.Union(_newTexts).Where(t => shown.Contains(t) && !kept.Contains(t))];
            _texts.ExceptWith(taken);
            _newTexts.ExceptWith(taken);
            Log.Add($"{who} restores the first version of {Name(id)}{(taken.Length == 0 ? "" : ", without " + string.Join(' ', taken))}");

            static string CustomText(IObjectWithId obj) => string.Join(' ', ((IHasCustomFields)obj).CustomFields!.Texts.Values.SelectMany(t => t.Values).Select(t => t.GetPlainText()));
        }

        private static BetweenPosition Below(Entry entry, Guid senseId, Guid moved)
        {
            var senses = entry.Senses.Select(s => s.Id).Where(id => id != moved).ToList();
            var index = senses.IndexOf(senseId);
            return new BetweenPosition(senseId, index + 1 < senses.Count ? senses[index + 1] : null);
        }

        private async Task<Guid[]> MergedWords(SwapSyncFixture.Device device)
        {
            List<Guid> merged = [];
            foreach (var (id, name) in _names.Where(n => n.Value[0] == 'W').ToArray())
            {
                if (await device.Model.GetLatest<Entry>(id) is { DeletedAt: not null, Merged: not null }) merged.Add(id);
            }
            return [.. merged];
        }

        public async ValueTask DisposeAsync() => await _project.DisposeAsync();
    }
}
