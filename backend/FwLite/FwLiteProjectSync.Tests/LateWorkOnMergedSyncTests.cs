using FwLiteProjectSync.Tests.Fixtures;
using LcmCrdt;
using LcmCrdt.Data;
using LcmCrdt.Merging;
using LcmCrdt.Tests;
using Microsoft.Extensions.DependencyInjection;
using MiniLcm;
using MiniLcm.Models;
using SIL.Harmony;
using Xunit.Abstractions;

namespace FwLiteProjectSync.Tests;

/// <summary>
/// Three people with a device each, and one with FieldWorks, write in the same words, merge them and undo that, and sync now and then.
/// Everybody writes in a language of their own, so that no two people write the same text at once.
/// </summary>
[Trait("Category", "Integration")]
public class LateWorkOnMergedSyncTests(SyncFixture fixture, ITestOutputHelper output) : MergeSyncTestsBase(fixture)
{
    private const int Steps = 40;
    private static readonly int Histories = int.TryParse(Environment.GetEnvironmentVariable("LATE_HISTORIES"), out var count) ? count : 5;
    private static readonly string[] Languages = ["es", "fr", "de"];
    private readonly List<MiniLcmApiFixture> _devices = [];
    private readonly List<string> _log = [];
    /// <summary>What was typed, and in which entry</summary>
    private readonly Dictionary<string, Guid> _typed = [];
    private readonly HashSet<Guid> _merged = [];
    private readonly HashSet<string> _deleted = [];
    private Random _random = null!;
    private bool _takesAlong = true;

    public override async Task InitializeAsync()
    {
        await base.InitializeAsync();
        Fixture.SyncConfig.RepeatFieldWorksMergesInCrdt = false;
        // The tests share the project
        if ((await FwData.GetWritingSystems()).Analysis.All(ws => ws.WsId != Languages[0]))
        {
            foreach (var ws in Languages)
                await FwData.CreateWritingSystem(new() { Id = Guid.NewGuid(), WsId = ws, Name = ws, Abbreviation = ws, Font = "Arial", Type = WritingSystemType.Analysis });
            await Import();
        }
        else await Fixture.RegenerateAndGetSnapshot();
        foreach (var _ in Languages)
        {
            var device = MiniLcmApiFixture.Create(seedWs: false);
            _devices.Add(device);
            await device.InitializeAsync();
            await SyncDevice(device);
        }
    }

    public override async Task DisposeAsync()
    {
        foreach (var device in _devices) await device.DisposeAsync();
        await base.DisposeAsync();
    }

    [Theory]
    [InlineData(1, false)]
    [InlineData(2, false)]
    [InlineData(3, true)]
    public async Task NothingStaysInAMergedWord(int seed, bool withDeletes) => (await Run(seed, withDeletes)).Should().Be(0);

    /// <summary>So the check can see a loss</summary>
    [Fact]
    public async Task WithoutTakingAlong_SomethingStays()
    {
        _takesAlong = false;
        (await Run(2, withDeletes: false)).Should().BePositive();
    }

    /// <returns>how many texts stayed in a merged word</returns>
    private async Task<int> Run(int seed, bool withDeletes)
    {
        var (hidden, lost) = (0, 0);
        for (var i = 0; i < Histories; i++)
        {
            _random = new Random(seed * 10_000 + i);
            _log.Clear();
            _typed.Clear();
            _merged.Clear();
            _deleted.Clear();
            await RunHistory(withDeletes);
            var (hiddenNow, lostNow) = await FindMissing();
            hidden += hiddenNow.Length;
            lost += lostNow.Length;
            if (hiddenNow.Length + lostNow.Length > 0) output.WriteLine($"history {i}: in a merged word {string.Join(", ", hiddenNow)}, overwritten {string.Join(", ", lostNow)}\n{string.Join('\n', _log)}\n");
        }
        output.WriteLine($"{hidden} stayed in a merged word, {lost} overwritten");
        return hidden;
    }

    private T Pick<T>(IReadOnlyList<T> items) => items[_random.Next(items.Count)];

    private async Task RunHistory(bool withDeletes)
    {
        List<Guid> words = [];
        foreach (var name in new[] { "A", "B", "C", "D" })
        {
            var entry = await FwData.CreateEntry(new() { LexemeForm = { ["en"] = name }, Senses = [new() { Id = Guid.NewGuid(), Gloss = { ["en"] = name.ToLowerInvariant() } }] });
            Names[entry.Id] = name;
            words.Add(entry.Id);
        }
        await Sync();
        foreach (var device in _devices) await SyncDevice(device);
        for (var i = 0; i < Steps; i++)
        {
            var who = _random.Next(4);
            if (who == 3)
            {
                if (_random.Next(3) == 0) await SyncFieldWorks();
                else await Write(FwData, "en", "FieldWorks", words);
                continue;
            }
            var device = _devices[who];
            var name = Languages[who];
            switch (_random.Next(withDeletes ? 21 : 20))
            {
                case < 11: await Write(device.Api, name, name, words); break;
                case < 16: await Merge(device.Api, name, words); break;
                case 16: await Undo(device.Api, name); break;
                case < 20:
                    await SyncDevice(device);
                    _log.Add($"{name} syncs");
                    break;
                default: await Delete(device.Api, name, words); break;
            }
        }
        // What is taken along has to reach FieldWorks and everybody else
        for (var i = 0; i < 2; i++)
        {
            foreach (var device in _devices) await SyncDevice(device);
            await SyncFieldWorks();
        }
        foreach (var device in _devices) await SyncDevice(device);
        var expected = await Texts(Crdt, words);
        IMiniLcmApi[] all = [FwData, .. _devices.Select(d => d.Api)];
        foreach (var api in all) (await Texts(api, words)).Should().BeEquivalentTo(expected, string.Join('\n', _log));
    }

    private static string Join(string own, string other) => own == "" ? other : other == "" || $"; {own}; ".Contains($"; {other}; ") ? own : $"{own}; {other}";

    private async Task Write(IMiniLcmApi api, string ws, string who, List<Guid> words)
    {
        if (await api.GetEntry(Pick(words)) is not { } entry) return;
        var text = "t" + _typed.Count;
        var after = entry.Copy();
        var field = _random.Next(entry.Senses.Count > 0 ? 3 : 2);
        if (field == 0) after.Note[ws] = new RichString(Join(entry.Note[ws].GetPlainText(), text), ws);
        else if (field == 1) after.LiteralMeaning[ws] = new RichString(Join(entry.LiteralMeaning[ws].GetPlainText(), text), ws);
        else
        {
            var sense = Pick(after.Senses);
            sense.Gloss[ws] = Join(sense.Gloss.Values.TryGetValue(ws, out var gloss) ? gloss : "", text);
        }
        await api.UpdateEntry(entry, after);
        _typed[text] = entry.Id;
        _log.Add($"{who} writes {text} in {(field == 0 ? "the note" : field == 1 ? "the literal meaning" : "a gloss")} of {Names[entry.Id]}");
    }

    /// <summary>With both texts, as the page suggests</summary>
    private async Task Merge(IMiniLcmApi api, string who, List<Guid> words)
    {
        var (a, b) = (Pick(words), Pick(words));
        if (a == b || await api.GetEntry(a) is not { } source || await api.GetEntry(b) is not { } target) return;
        var result = target.Copy();
        Add(result.Note, source.Note);
        Add(result.LiteralMeaning, source.LiteralMeaning);
        Dictionary<Guid, Guid> combined = [];
        if (_random.Next(2) == 0 && source.Senses.Count > 0 && result.Senses.Count > 0)
        {
            var (sense, into) = (Pick(source.Senses), Pick(result.Senses));
            combined[sense.Id] = into.Id;
            foreach (var (ws, text) in sense.Gloss.Values) into.Gloss[ws] = Join(into.Gloss.Values.TryGetValue(ws, out var own) ? own : "", text);
        }
        await api.MergeEntries(source, target, result, combined);
        _merged.Add(a);
        _log.Add($"{who} merges {Names[a]} into {Names[b]}{(combined.Count > 0 ? " and combines two meanings" : "")}");

        static void Add(RichMultiString own, RichMultiString other)
        {
            foreach (var (ws, text) in other) own[ws] = new RichString(Join(own[ws].GetPlainText(), text.GetPlainText()), ws);
        }
    }

    private async Task Undo(IMiniLcmApi api, string who)
    {
        if (_merged.Count == 0) return;
        var id = Pick([.. _merged]);
        try
        {
            if (await api.GetEntry(id) is not null) return;
            await api.UndoMergeEntries(id);
            _log.Add($"{who} undoes the merge of {Names[id]}");
        }
        catch (MiniLcm.Exceptions.NotFoundException)
        {
            // This device doesn't know the merge
        }
    }

    private async Task Delete(IMiniLcmApi api, string who, List<Guid> words)
    {
        if (await api.GetEntry(Pick(words)) is not { } entry) return;
        _deleted.UnionWith(_typed.Keys.Where(t => TextsOf(entry).Contains(t) || _typed[t] == entry.Id));
        await api.DeleteEntry(entry.Id);
        _log.Add($"{who} deletes {Names[entry.Id]}");
    }

    private async Task SyncFieldWorks()
    {
        await Sync();
        await Sync();
        _log.Add("FieldWorks syncs");
    }

    private async Task SyncDevice(MiniLcmApiFixture device)
    {
        var server = CrdtServices.GetRequiredService<DataModel>();
        var results = await device.DataModel.SyncWith(server);
        if (!_takesAlong) return;
        var late = await device.GetService<LateEditsOfMerged>().TakeAlong(results.MissingFromLocal, results.MissingFromRemote);
        foreach (var l in late.Edits) _log.Add($"  taken along from {Names.GetValueOrDefault(l.MergedEntryId)}: {l.TakenAlong}");
        if (late.ChangedEntryIds.Length > 0) await device.DataModel.SyncWith(server);
    }

    private static HashSet<string> TextsOf(Entry entry) =>
    [
        .. entry.Note.Select(t => t.Value.GetPlainText()).Concat(entry.LiteralMeaning.Select(t => t.Value.GetPlainText())).Concat(entry.Senses.SelectMany(s => s.Gloss.Values.Values))
            .SelectMany(t => t.Split("; "))
    ];

    private static async Task<Dictionary<Guid, HashSet<string>>> Texts(IMiniLcmApi api, List<Guid> words) =>
        await api.GetAllEntries().Where(e => words.Contains(e.Id)).ToDictionaryAsync(e => e.Id, TextsOf);

    private async Task<(string[] Hidden, string[] Overwritten)> FindMissing()
    {
        var shown = (await Crdt.GetAllEntries().ToArrayAsync()).SelectMany(TextsOf).ToHashSet();
        var missing = _typed.Keys.Where(t => !shown.Contains(t) && !_deleted.Contains(t)).ToArray();
        // Only of words that are part of one that exists. What went with a deleted one was deleted too
        HashSet<string> inMerged = [];
        var objects = await CrdtServices.GetRequiredService<DataModel>().GetLatestSnapshots().Select(s => s.Entity.DbObject).OfType<IMergeable>().ToDictionaryAsync(o => o.Id);
        foreach (var merged in objects.Values.Where(o => o.Merged is not null))
        {
            var end = merged;
            while (end.Merged is { } next) end = objects[next.IntoId];
            if (end.DeletedAt is not null) continue;
            if (merged is Entry entry) inMerged.UnionWith(TextsOf(entry));
            if (merged is Sense sense) inMerged.UnionWith(sense.Gloss.Values.Values.SelectMany(t => t.Split("; ")));
        }
        return ([.. missing.Where(inMerged.Contains)], [.. missing.Where(t => !inMerged.Contains(t))]);
    }
}
