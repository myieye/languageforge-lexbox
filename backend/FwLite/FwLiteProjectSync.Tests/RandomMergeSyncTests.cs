using System.Reflection;
using FluentValidation;
using FwDataMiniLcmBridge;
using FwDataMiniLcmBridge.Tests.MiniLcmTests;
using FwLiteProjectSync.Tests.Fixtures;
using LcmCrdt;
using LcmCrdt.Changes;
using LcmCrdt.Changes.Merging;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MiniLcm;
using MiniLcm.Models;
using MiniLcm.SyncHelpers;
using MiniLcm.Tests;
using MiniLcm.Validators;
using SIL.Harmony;
using SIL.Harmony.Core;
using SIL.LCModel;
using SIL.LCModel.Core.Cellar;
using Xunit.Abstractions;

namespace FwLiteProjectSync.Tests;

/// <summary>Random merges, undos and edits on both sides, with syncs in between</summary>
[Trait("Category", "Integration")]
public class RandomMergeSyncTests(SyncFixture fixture, ITestOutputHelper output) : RandomMergeSyncTestsBase(fixture, output)
{
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public Task NothingIsLost(int seed) => Run(seed, withKills: false, withDeletes: false);

    // Until December 30 the snapshot stayed old after a sync that had saved FieldWorks, and the next sync took what was saved for edits made there.
    // Seed 5 history 7 lost 3 meanings then, whose merge Lite had undone since. See KilledSync for why no program gets there.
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

    /// <summary>The same, and Lite moves meanings and examples too, also into and out of the words that FieldWorks merges</summary>
    [Theory]
    [InlineData(15, true)]
    [InlineData(16, true)]
    [InlineData(17, false)]
    public Task WhenLiteMovesPartsToo_NothingIsLost(int seed, bool isOff) => Run(seed, withKills: false, withDeletes: false, isOff: isOff, onlyAddsTexts: true, liteMoves: true);
}

/// <summary>
/// Random merges, undos and edits on both sides, with syncs in between, some of which are killed halfway.
/// After each round both sides are the same and the next sync has nothing to do. As long as nobody deletes anything, nothing is lost.
/// </summary>
public abstract class RandomMergeSyncTestsBase(SyncFixture fixture, ITestOutputHelper output) : MergeSyncTestsBase(fixture)
{
    private static readonly int Histories = int.TryParse(Environment.GetEnvironmentVariable("MERGE_SYNC_HISTORIES"), out var count) ? count : 4;
    private const int Rounds = 5;

    protected Random Random { get; set; } = null!;
    private int _count;
    private readonly List<string> _log = [];
    private readonly HashSet<string> _undoable = [];
    /// <summary>What FieldWorks combined, which leaves no trace of its own</summary>
    private readonly Dictionary<string, string> _combinedInFieldWorks = [];
    private HashSet<string> _synced = [];
    private ILookup<string, Guid> _syncedSensesOf = null!;
    /// <summary>What was written in custom fields in FieldWorks, which wins when both sides change the same text</summary>
    private readonly Dictionary<string, (Guid Object, Guid Field)> _fieldWorksTexts = [];
    /// <summary>The citation forms that were typed since the last round, by word</summary>
    private readonly Dictionary<string, List<(string Who, string Text)>> _edits = [];
    private readonly HashSet<string> _mergedSinceLastRound = [];

    /// <summary>Merges made in FieldWorks reach Lite as moves and a delete</summary>
    protected bool IsOff { get; set; }
    private bool _onlyAddsTexts;
    private bool _liteMoves;
    private readonly List<string> _typed = [];
    private readonly Dictionary<Guid, string> _typedBy = [];

    protected async Task Run(int seed, bool withKills, bool withDeletes, bool isSwitched = false, bool isOff = false, bool onlyAddsTexts = false, bool liteMoves = false)
    {
        (IsOff, _onlyAddsTexts, _liteMoves) = (isOff, onlyAddsTexts, liteMoves);
        if (isOff) Fixture.SyncConfig.RepeatFieldWorksMergesInCrdt = false;
        List<string> failures = [];
        for (var i = 0; i < Histories; i++)
        {
            try
            {
                await RunHistory(seed * 10_000 + i, withKills, withDeletes, isSwitched);
            }
            catch (Exception e)
            {
                output.WriteLine($"seed {seed}, history {i}:\n{History}\n{e}\n");
                failures.Add($"history {i}: {e.Message}");
            }
            await DisposeAsync();
        }
        failures.Should().BeEmpty();
    }

    /// <summary>Whether every round has syncs that are killed, and the program itself recovers from them</summary>
    protected virtual bool RecoversKilledSyncs => false;

    /// <summary>Lite has a part of a merge that FieldWorks doesn't have. The next sync can take that for newer edits.</summary>
    private bool _isKilledHalfway;

    /// <summary>A merge has read this from FieldWorks, and Lite doesn't have it yet. So what Lite writes now is newer.</summary>
    protected virtual bool IsOnlyInAMerge(string fieldWorksText) => false;

    protected IEnumerable<string> FieldWorksTexts => _fieldWorksTexts.Keys;

    protected virtual Task StartHistory() => Task.CompletedTask;

    protected async Task RunHistory(int randomSeed, bool withKills, bool withDeletes, bool isSwitched = false)
    {
        Random = new Random(randomSeed);
        foreach (var collection in new ICollection<string>[] { _log, _undoable, _synced, _typed }) collection.Clear();
        _combinedInFieldWorks.Clear();
        _edits.Clear();
        _mergedSinceLastRound.Clear();
        _fieldWorksTexts.Clear();
        Names.Clear();
        await StartHistory();
        CreateCustomFields(CellarPropertyType.String, CellarPropertyType.MultiUnicode);
        for (var i = 0; i < 4; i++) await CreateEntry(FwData, NextName("W"), Sense(NextName("s"), NextName("e")), Sense(NextName("s"), NextName("e")));
        await Import();
        await Synced();
        for (var round = 0; round < Rounds; round++)
        {
            _typedBy.Clear();
            for (var i = Random.Next(2, 7); i > 0; i--)
            {
                if (Random.Next(2) == 0) await LiteDoesSomething(withDeletes);
                else await FieldWorksDoesSomething(withDeletes);
            }
            _isKilledHalfway = false;
            if (isSwitched) Switch();
            if (withKills && (RecoversKilledSyncs || Random.Next(2) == 0)) await KilledSync(withDeletes);
            if (isSwitched) Switch();
            if (withKills && Random.Next(3) == 0)
            {
                await LiteDoesSomething(withDeletes);
                await FieldWorksDoesSomething(withDeletes);
            }
            Log("sync");
            await Sync();
            // Syncs aren't always done at once: FieldWorks gives a word with a new component a type
            await Sync();
            Log("  " + await ShouldBeInSync());
            if (!withDeletes) await ShouldHaveEverything();
            if (!_isKilledHalfway) await ShouldHaveNewestEdits();
            _edits.Clear();
            _mergedSinceLastRound.Clear();
            await Synced();
        }
    }

    private void Switch()
    {
        var isOn = Fixture.SyncConfig.RepeatFieldWorksMergesInCrdt = Random.Next(2) == 0;
        Log($"  merges in FieldWorks are {(isOn ? "" : "not ")}repeated");
    }

    protected override Guid NewId()
    {
        var id = new byte[16];
        Random.NextBytes(id);
        return new Guid(id);
    }

    protected string History => string.Join('\n', _log);
    protected void Log(string what) => _log.Add(what);
    private string NextName(string prefix) => prefix + ++_count;
    protected T Pick<T>(IReadOnlyList<T> items) => items[Random.Next(items.Count)];

    private async Task Synced()
    {
        var entries = await FwData.GetAllEntries().ToArrayAsync();
        _syncedSensesOf = entries.SelectMany(e => e.Senses.Select(s => (Entry: Names[e.Id], s.Id))).ToLookup(s => s.Entry, s => s.Id);
        _synced = [.. entries.Select(e => Names[e.Id]), .. entries.SelectMany(e => e.Senses).Where(s => s.ExampleSentences.Count > 0).Select(s => Names[s.Id])];
    }

    protected async Task<Entry[]> Entries(IMiniLcmApi api) =>
        [.. (await api.GetAllEntries().ToArrayAsync()).Where(e => MayEdit(api, e)).OrderBy(e => Names[e.Id], StringComparer.Ordinal)];

    protected virtual bool MayEdit(IMiniLcmApi api, Entry entry) => true;

    private async Task<(string Source, string Into, (string, string)[] Combine)?> PickMerge(IMiniLcmApi api)
    {
        var entries = await Entries(api);
        if (entries.Length < 3) return null;
        var (source, into) = (Pick(entries), Pick(entries));
        if (source == into) return null;
        List<(string, string)> combine = [];
        foreach (var sense in source.Senses)
        {
            if (into.Senses.Count > 0 && Random.Next(3) == 0) combine.Add((Names[sense.Id], Names[Pick(into.Senses).Id]));
        }
        return (Names[source.Id], Names[into.Id], [.. combine]);
    }

    /// <summary>As an app does it, which refuses some merges</summary>
    private IMiniLcmApi LiteApp => TestMiniLcmWrappers.CreateValidationFactory().Create(Crdt);

    /// <returns>The word that is gone</returns>
    protected async Task<string?> MergeAnyInLite()
    {
        if (await PickMerge(Crdt) is not var (source, into, combine)) return null;
        var target = await Entry(Crdt, into);
        var result = target.Copy();
        if (Random.Next(3) == 0) result.LexemeForm["en"] = (await Entry(Crdt, source)).LexemeForm["en"];
        if (Random.Next(3) == 0) result.Note["en"] = new RichString(NextName("note"), "en");
        try
        {
            await LiteApp.MergeEntries(await Entry(Crdt, source), target, result, combine.ToDictionary(c => Id(c.Item1), c => Id(c.Item2)));
        }
        catch (ValidationException)
        {
            return null;
        }
        await ForgetTextsItReplaced();
        _undoable.Add(source);
        _mergedSinceLastRound.UnionWith([source, into]);
        Log($"Lite merges {source} into {into} [{string.Join(", ", combine)}]{(result.LexemeForm["en"] == target.LexemeForm["en"] ? "" : " with its headword")}");
        return source;
    }

    protected async Task LiteDoesSomething(bool withDeletes)
    {
        var action = Random.Next(withDeletes ? 12 : 10);
        if (_liteMoves && action < 3) await MoveAnyInLite();
        else if (_onlyAddsTexts && action < 5) await Edit(Crdt, LiteApp, "Lite", delete: false);
        else if (action < 4)
        {
            await MergeAnyInLite();
        }
        else if (action == 4 && _undoable.Count > 0) await UndoMerge(Pick(_undoable.Order().ToArray()));
        else if (action == 5)
        {
            var entries = await Entries(Crdt);
            if (entries.Length == 0) return;
            var entry = Pick(entries);
            var subject = Names[entry.Senses.Count > 0 && Random.Next(2) == 0 ? Pick(entry.Senses).Id : entry.Id];
            var name = NextName("t");
            await Comment(subject, name);
            Log($"Lite comments {name} on {subject}");
        }
        else await Edit(Crdt, LiteApp, "Lite", withDeletes && action > 9);
    }

    private async Task MoveAnyInLite()
    {
        var entries = await Entries(Crdt);
        if (entries.Length < 2) return;
        var (from, to) = (Pick(entries), Pick(entries));
        if (from == to || from.Senses.Count == 0) return;
        var sense = Pick(from.Senses);
        if (Random.Next(2) == 0)
        {
            await Crdt.MoveSense(to.Id, sense.Id, new BetweenPosition(null, null), MoveKind.Reparent);
            Log($"Lite moves {Names[sense.Id]} to {Names[to.Id]}");
        }
        else if (sense.ExampleSentences.Count > 0 && to.Senses.Count > 0)
        {
            var (example, toSense) = (Pick(sense.ExampleSentences), Pick(to.Senses));
            await Crdt.MoveExampleSentence(to.Id, toSense.Id, example.Id, new BetweenPosition(null, null), MoveKind.Reparent);
            Log($"Lite moves {Names[example.Id]} to {Names[toSense.Id]}");
        }
    }

    protected async Task UndoMerge(string name)
    {
        _undoable.Remove(name);
        if (await MergedInto(name) is not { } into) return;
        _mergedSinceLastRound.UnionWith([name, into]);
        await Crdt.UndoMergeEntries(Id(name));
        await ForgetTextsItReplaced();
        Log($"Lite undoes the merge of {name}");
    }

    /// <summary>
    /// A merge and an undo write the texts that they change as their author has them, so they win over a text from FieldWorks that is older and that Lite didn't have.
    /// Known limit, the same with every other text edit in Lite.
    /// </summary>
    private async Task ForgetTextsItReplaced()
    {
        if (!_fieldWorksTexts.Keys.Any(IsOnlyInAMerge)) return;
        await using var db = await CrdtServices.GetRequiredService<IDbContextFactory<LcmCrdtDbContext>>().CreateDbContextAsync();
        var commit = await db.Set<Commit>().AsNoTracking().Include(c => c.ChangeEntities)
            .OrderByDescending(c => c.HybridDateTime.DateTime).ThenByDescending(c => c.HybridDateTime.Counter).FirstAsync();
        var written = commit.ChangeEntities.SelectMany(c => c.Change switch
        {
            MergeChange<Entry> merge => merge.Edits,
            UndoMergeChange<Entry> undo => undo.Edits,
            _ => null,
        } ?? []).Select(edit => (edit.EntityId, (edit as ISetCustomFieldTextChange)?.FieldId ?? default)).ToHashSet();
        foreach (var text in _fieldWorksTexts.Where(t => written.Contains(t.Value) && IsOnlyInAMerge(t.Key)).Select(t => t.Key).ToArray())
        {
            Log($"  which replaces {text}, not seen yet");
            _fieldWorksTexts.Remove(text);
        }
    }

    protected async Task FieldWorksDoesSomething(bool withDeletes)
    {
        var action = Random.Next(withDeletes ? 12 : 10);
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
            _mergedSinceLastRound.UnionWith([source, into]);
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
            // It came with a merge that the sync hasn't seen, and wouldn't take for one if this went to a third word
            if (_syncedSensesOf.Any(s => s.Contains(sense.Id) && !FwData.EntriesRepository.TryGetObject(Id(s.Key), out _))
                || _combinedInFieldWorks.Any(c => c.Value == Names[sense.Id] && _synced.Contains(c.Key))) return;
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
            if (entry.Senses.Count > 0 && Random.Next(2) == 0)
            {
                var sense = Pick(entry.Senses).Id;
                await api.DeleteSense(entry.Id, sense);
                Log($"{who} deletes {Names[sense]}");
                return;
            }
            await api.DeleteEntry(entry.Id);
            // Its own edits go with it, before any sync saw them. The word can still come back, with what the other side did
            if (_edits.TryGetValue(name, out var edits) && edits.RemoveAll(e => e.Who == who) > 0 && edits.Count == 0) _edits.Remove(name);
            Log($"{who} deletes {name}");
            return;
        }
        switch (Random.Next(8))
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
                if (_onlyAddsTexts) await AddTexts(entry, api, who);
                else await EditTexts(api, who, name);
                break;
            case 6 or 7:
                await AddCustomText(api, who, entry);
                break;
            case 4 or 5:
                var other = Pick(entries);
                if (other == entry) return;
                var toSense = other.Senses.Count > 0 && Random.Next(2) == 0 ? Names[Pick(other.Senses).Id] : null;
                var isVariant = Random.Next(2) == 0;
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
        var note = Random.Next(2) == 0;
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

    protected async Task EditTexts(IMiniLcmApi api, string who, string name)
    {
        var text = NextName("edit");
        await Edit(api, name, e =>
        {
            e.CitationForm["en"] = text;
            if (e.Senses.Count > 0) e.Senses[0].Gloss["en"] = text;
        });
        if (!_edits.TryGetValue(name, out var edits)) _edits[name] = edits = [];
        edits.Add((who, text));
        Log($"{who} edits {name}: {text}");
    }

    /// <summary>After the one that is there, as people do</summary>
    private async Task AddCustomText(IMiniLcmApi api, string who, Entry entry)
    {
        var sense = entry.Senses.Count > 0 && Random.Next(2) == 0 ? Pick(entry.Senses) : null;
        var field = Field(Random.Next(2) == 0 ? CellarPropertyType.String : CellarPropertyType.MultiUnicode, sense is not null);
        var word = NextName("c") + ".";
        var before = (sense is null ? entry.CustomFields : sense.CustomFields)!.Texts.GetValueOrDefault(field)?["en"].GetPlainText();
        CustomFieldText[] texts = [new(field, "en", new RichString(before is null ? word : $"{before}{(Random.Next(2) == 0 ? "; " : " ")}{word}", "en"))];
        if (sense is null) await api.SetCustomFieldTexts<Entry>(entry.Id, entry.Id, texts);
        else await api.SetCustomFieldTexts<Sense>(entry.Id, sense.Id, texts);
        var place = (sense?.Id ?? entry.Id, field);
        if (who == "FieldWorks") _fieldWorksTexts[word] = place;
        else
        {
            // Then this is simply the newer text of the two
            foreach (var text in _fieldWorksTexts.Where(t => t.Value == place && before?.Contains(t.Key) is not true && IsOnlyInAMerge(t.Key)).Select(t => t.Key).ToArray()) _fieldWorksTexts.Remove(text);
        }
        Log($"{who} adds {word} to a custom text of {Names[sense?.Id ?? entry.Id]}");
    }

    /// <summary>
    /// Stops at a random write to either side. FieldWorks wasn't saved then, so it is as before. Or after saving it.
    /// </summary>
    /// <remarks>
    /// After saving, the snapshot is saved here too. Only FwHeadless syncs a project with FieldWorks, and it records a merge with its snapshot
    /// before it saves FieldWorks, and finishes a recorded merge before it does anything else. So no sync ever starts with a merge in FieldWorks
    /// that the snapshot lacks (OrderOfWritesTests, NoAppSyncsWithFieldWorks). RandomMergeRecoveryTests kills the real thing at every step.
    /// Halfway, this is harsher than FwHeadless: that merges in a copy, so nothing of such a merge stays in Lite.
    /// </remarks>
    protected virtual async Task KilledSync(bool withDeletes)
    {
        var undo = FwData.Cache.ActionHandlerAccessor;
        var before = undo.UndoableSequenceCount;
        var writes = Random.Next(1, 30);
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
            await Fixture.RegenerateAndGetSnapshot();
            await Synced();
            Log("sync, killed after saving FieldWorks, and finished");
        }
        catch (Exception e) when (e is KilledException or { InnerException: KilledException } or { InnerException.InnerException: KilledException })
        {
            while (undo.UndoableSequenceCount > before) undo.Undo();
            _isKilledHalfway = true;
            Log("sync, killed halfway");
        }
    }

    protected class KilledException : Exception;

    protected class KillingFactory(MiniLcmValidators validators, Func<bool> isKilled) : MiniLcmApiValidationWrapperFactory(validators)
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

    /// <summary>Of words that only one side has edited, and nobody has merged</summary>
    private async Task ShouldHaveNewestEdits()
    {
        var entries = (await Crdt.GetAllEntries().ToArrayAsync()).ToDictionary(e => Names[e.Id]);
        foreach (var (name, edits) in _edits)
        {
            if (_mergedSinceLastRound.Contains(name) || edits.DistinctBy(e => e.Who).Count() > 1 || !entries.TryGetValue(name, out var entry)) continue;
            entry.CitationForm["en"].Should().Be(edits[^1].Text, "only {0} has edited {1}", edits[0].Who, name);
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
            if (name.StartsWith("text") || (name[0] == 't' && IsOff && await WentWithItsSubject(name))) continue;
            if (name[0] == 't' ? await SubjectOf(name) is { } subject && there.Contains(subject) : name[0] == 's' && await IsPartOfAnother(name)) continue;
            lost.Add(name);
        }
        var customTexts = string.Join(' ', entries.SelectMany(e => e.Senses.Select(s => s.CustomFields).Append(e.CustomFields)).SelectMany(c => c!.Texts.Values).Select(t => t["en"].GetPlainText()));
        lost.AddRange(_fieldWorksTexts.Keys.Where(t => !customTexts.Contains(t)));
        var texts = string.Join('\n', entries.SelectMany(e => e.Senses.Select(s => s.Gloss["en"]).Append(e.Note.TryGetValue("en", out var note) ? note.GetPlainText() : "")));
        lost.AddRange(_typed.Where(text => !texts.Contains(text, StringComparison.Ordinal)));
        lost.Should().BeEmpty();

        // The merge deleted that
        async Task<bool> WentWithItsSubject(string comment)
        {
            if (await Latest<CommentThread>(comment) is not { SubjectId: var id, DeletedAt: var deletedAt }) return false;
            var dataModel = CrdtServices.GetRequiredService<DataModel>();
            if (await dataModel.GetLatest<IObjectWithId>(id) is { DeletedAt: not null }) return true;
            // or it is back since
            return deletedAt is not null && await dataModel.GetAtTime<IObjectWithId>(deletedAt.Value, id) is { DeletedAt: not null };
        }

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
