using FluentValidation;
using FwDataMiniLcmBridge.Tests.MiniLcmTests;
using FwLiteProjectSync.Tests.Fixtures;
using LcmCrdt;
using LexCore.Sync;
using MiniLcm;
using MiniLcm.Exceptions;
using MiniLcm.Models;
using MiniLcm.SyncHelpers;
using SIL.LCModel;
using SIL.LCModel.Core.Cellar;
using Xunit.Abstractions;

namespace FwLiteProjectSync.Tests;

/// <summary>
/// Words with subsenses and custom texts that FW Lite merges, undoes, moves and adds to, while FieldWorks changes the tree and merges too.
/// After two syncs both sides are the same and the next one has nothing to do. Nothing is gone unless somebody merged or deleted it.
/// </summary>
[Trait("Category", "Integration")]
public class RandomSubsenseMergeTests(SyncFixture fixture, ITestOutputHelper output) : MergeSyncTestsBase(fixture)
{
    private static readonly int Histories = int.TryParse(Environment.GetEnvironmentVariable("SUBSENSE_MERGE_HISTORIES"), out var count) ? count : 3;
    private static readonly int First = int.TryParse(Environment.GetEnvironmentVariable("SUBSENSE_MERGE_FIRST"), out var first) ? first : 0;
    private const int Rounds = 5;

    private Random _random = null!;
    private int _count;
    private readonly List<string> _log = [];
    private readonly HashSet<string> _gone = [];
    private readonly HashSet<string> _undoable = [];
    private readonly HashSet<string> _texts = [];

    [Theory]
    [InlineData(1, false, false)]
    [InlineData(2, true, false)]
    [InlineData(3, false, true)]
    public async Task NothingIsLost(int seed, bool isRepeatedInCrdt, bool withDeletes)
    {
        Fixture.SyncConfig.RepeatFieldWorksMergesInCrdt = isRepeatedInCrdt;
        CreateCustomFields(CellarPropertyType.String);
        List<string> failures = [];
        for (var i = First; i < First + Histories; i++)
        {
            try
            {
                await RunHistory(seed * 10_000 + i, withDeletes);
            }
            catch (Exception e)
            {
                output.WriteLine($"history {i}:\n{string.Join('\n', _log)}\n{e}\n");
                failures.Add($"history {i}: {e.Message}");
            }
            await DisposeAsync();
        }
        failures.Should().BeEmpty();
    }

    private async Task RunHistory(int seed, bool withDeletes)
    {
        _random = new Random(seed);
        _log.Clear();
        _gone.Clear();
        _undoable.Clear();
        _texts.Clear();
        Names.Clear();
        for (var i = 0; i < 4; i++)
        {
            var word = $"W{++_count}";
            string[] senses = [.. Enumerable.Range(0, _random.Next(2, 6)).Select(_ => $"s{++_count}")];
            await CreateEntry(FwData, word, [.. senses.Select(s => Sense(s, "x" + s))]);
            for (var s = 1; s < senses.Length; s++)
                if (_random.Next(3) > 0) Nest(senses[s], senses[_random.Next(s)]);
        }
        await Import();
        _log.Add(Trees());
        for (var round = 0; round < Rounds; round++)
        {
            for (var i = _random.Next(2, 7); i > 0; i--)
            {
                try
                {
                    await (_random.Next(5) < 3 ? InLite(withDeletes) : InFieldWorks(withDeletes));
                }
                catch (Exception e) when (e is ValidationException or InvalidOperationException or NotFoundException)
                {
                    _log.Add($"refused: {e.Message}");
                }
            }
            var result = await Sync();
            _log.Add($"sync {result}: {Trees()}");
            // FieldWorks can put a meaning below another one because of where FW Lite moved it, and FW Lite only gets that order now
            await Sync();
            await ShouldBeInSync();
            await NothingShouldBeLost(withDeletes);
        }
    }

    private async Task NothingShouldBeLost(bool withDeletes)
    {
        if (withDeletes) return;
        foreach (var api in new IMiniLcmApi[] { Crdt, FwData })
        {
            var entries = await api.GetAllEntries().ToArrayAsync();
            var there = entries.SelectMany(e => e.Senses).SelectMany(s => s.ExampleSentences.Select(x => Names[x.Id]).Append(Names[s.Id])).ToHashSet();
            Names.Values.Where(n => n[0] is 's' or 'x' && !_gone.Contains(n) && !there.Contains(n)).Should().BeEmpty();
            var texts = string.Join(' ', entries.SelectMany(e => e.Senses.Select(s => s.CustomFields).Append(e.CustomFields)).SelectMany(c => c?.Texts.Values ?? Enumerable.Empty<RichMultiString>())
                .SelectMany(t => t.Values).Select(t => t.GetPlainText()));
            _texts.Where(t => !texts.Contains(t)).Should().BeEmpty();
        }
    }

    private async Task InLite(bool withDeletes)
    {
        var entries = await Crdt.GetAllEntries().OrderBy(e => e.Id).ToArrayAsync();
        var (entry, other) = (Pick(entries), Pick(entries));
        switch (_random.Next(withDeletes ? 9 : 8))
        {
            case 0 or 1 or 2 when entry != other:
                var all = entry.Senses.Concat(other.Senses).Select(s => s.Id).ToArray();
                var remaining = all.Where(_ => _random.Next(5) > 1).ToArray();
                var combine = remaining.Length == 0 ? [] : all.Except(remaining).ToDictionary(id => id, _ => Pick(remaining));
                await Crdt.MergeEntries(entry, other, other.Copy(), combine);
                _gone.UnionWith(combine.Keys.Select(id => Names[id]));
                _undoable.Add(Names[entry.Id]);
                _log.Add($"Lite merges {Names[entry.Id]} into {Names[other.Id]} [{string.Join(' ', combine.Select(c => $"{Names[c.Key]}>{Names[c.Value]}"))}]");
                return;
            case 3 when _undoable.Count > 0:
                var undone = Pick([.. _undoable]);
                _undoable.Remove(undone);
                await Crdt.UndoMergeEntries(Id(undone));
                _log.Add($"Lite undoes the merge of {undone}");
                return;
            case 4 or 5 when entry.Senses.Count > 1:
                var moved = Pick(entry.Senses).Id;
                await Crdt.MoveSense(entry.Id, moved, Place(entry, moved));
                _log.Add($"Lite moves {Names[moved]} in {Names[entry.Id]}: {await Order(entry.Id)}");
                return;
            case 6 when entry != other && entry.Senses.Count > 0:
                var leaving = Pick(entry.Senses).Id;
                await Crdt.MoveSense(other.Id, leaving, Place(other, leaving), MoveKind.Reparent);
                _log.Add($"Lite moves {Names[leaving]} to {Names[other.Id]}: {await Order(other.Id)}");
                return;
            case 7:
                var added = $"s{++_count}";
                var sense = Sense(added, "x" + added);
                await Crdt.CreateSense(entry.Id, sense, Place(entry, sense.Id));
                await WriteText(Crdt, entry.Id, sense.Id);
                _log.Add($"Lite adds {added} to {Names[entry.Id]}: {await Order(entry.Id)}");
                return;
            case 8 when entry.Senses.Count > 0:
                var deleted = Pick(entry.Senses).Id;
                await Crdt.DeleteSense(entry.Id, deleted);
                _log.Add($"Lite deletes {Names[deleted]}");
                return;
        }
    }

    private async Task InFieldWorks(bool withDeletes)
    {
        var words = FwData.EntriesRepository.AllInstances().OrderBy(e => e.Guid).ToArray();
        var (entry, other) = (Pick(words), Pick(words));
        var senses = entry.AllSenses.ToArray();
        if (senses.Length == 0) return;
        var sense = Pick(senses);
        switch (_random.Next(withDeletes ? 6 : 5))
        {
            case 0 or 1:
                var parents = senses.Where(s => !sense.AllSenses.Contains(s)).ToArray();
                var parent = parents.Length == 0 || _random.Next(3) == 0 ? null : Pick(parents);
                var siblings = parent?.SensesOS ?? entry.SensesOS;
                FwData.Do(() => siblings.Insert(siblings.Count, sense));
                _log.Add($"FieldWorks puts {Names[sense.Guid]} below {(parent is null ? "nothing" : Names[parent.Guid])}");
                return;
            case 2:
                var added = $"s{++_count}";
                await FwData.CreateSense(entry.Guid, Sense(added, "x" + added));
                if (_random.Next(2) == 0) Nest(added, Names[sense.Guid]);
                await WriteText(FwData, entry.Guid, Id(added));
                _log.Add($"FieldWorks adds {added}: {Tree(entry)}");
                return;
            case 3 when Pick(senses) is var into && into != sense && !sense.AllSenses.Contains(into):
                _gone.Add(Names[sense.Guid]);
                _log.Add($"FieldWorks merges {Names[sense.Guid]} into {Names[into.Guid]}");
                FwData.Do(() => into.MergeObject(sense, true));
                return;
            case 4 when entry != other:
                _log.Add($"FieldWorks merges {Names[entry.Guid]} into {Names[other.Guid]}");
                FwData.Do(() => other.MergeObject(entry, true));
                return;
            case 5:
                _log.Add($"FieldWorks deletes {Names[sense.Guid]} with what is below it");
                FwData.Do(() => sense.Delete());
                return;
        }
    }

    /// <summary>In another meaning each time, because of two in one the later one wins</summary>
    private async Task WriteText(IMiniLcmApi api, Guid entryId, Guid senseId)
    {
        var text = $"c{++_count}.";
        await api.SetCustomFieldTexts<Sense>(entryId, senseId, [new(Field(CellarPropertyType.String, ofASense: true), "en", new RichString(text, "en"))]);
        _texts.Add(text);
    }

    private BetweenPosition Place(Entry entry, Guid moved)
    {
        var others = entry.Senses.Select(s => s.Id).Where(id => id != moved).ToArray();
        var index = _random.Next(others.Length + 1);
        return new(index == 0 ? null : others[index - 1], index == others.Length ? null : others[index]);
    }

    private T Pick<T>(IReadOnlyList<T> items) => items[_random.Next(items.Count)];

    private void Nest(string sense, string parent) => FwData.Do(() => LexSense(parent).SensesOS.Insert(LexSense(parent).SensesOS.Count, LexSense(sense)));

    private async Task<string> Order(Guid entryId) => string.Join(' ', (await Crdt.GetEntry(entryId))!.Senses.Select(s => Names[s.Id]));

    private string Trees() => string.Join(", ", FwData.EntriesRepository.AllInstances().OrderBy(e => e.Guid).Select(Tree));

    private string Tree(ILexEntry entry)
    {
        return $"{Names[entry.Guid]}: {Describe(entry.SensesOS)}";

        string Describe(IEnumerable<ILexSense> senses) => string.Join(' ', senses.Select(s => Names[s.Guid] + (s.SensesOS.Count > 0 ? $"({Describe(s.SensesOS)})" : "")));
    }
}
