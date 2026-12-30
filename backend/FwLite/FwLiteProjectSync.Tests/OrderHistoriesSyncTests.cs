using FwDataMiniLcmBridge.Api;
using FwLiteProjectSync.Tests.Fixtures;
using LcmCrdt;
using LcmCrdt.Changes;
using LcmCrdt.Harmony;
using LexCore.Sync;
using Microsoft.Extensions.DependencyInjection;
using MiniLcm;
using MiniLcm.Media;
using MiniLcm.Models;
using MiniLcm.SyncHelpers;
using SIL.Harmony;
using SIL.Harmony.Changes;

namespace FwLiteProjectSync.Tests;

/// <summary>
/// Every pair of one step in FW Lite and one in FieldWorks on three items of a list, from several positions, each in an entry of its own.
/// After the sync a second pair follows, on what the first one left.
/// Nothing fits between two items that share a position, so one that is put there can end up behind them. All others have to stay.
/// </summary>
public class OrderHistoriesSyncTests : IAsyncLifetime
{
    private readonly SyncFixture _fixture = new();
    private CrdtMiniLcmApi Crdt => _fixture.CrdtApi;
    private FwDataMiniLcmApi FwData => _fixture.FwDataApi;

    public Task InitializeAsync() => _fixture.InitializeAsync();
    public Task DisposeAsync() => _fixture.DisposeAsync();

    public enum ItemKind { Pictures, Senses, Examples, Components }

    /// <summary>What data can have already: items got the same position when two devices each added one</summary>
    private static readonly double[][] Positions = [[1, 2, 3], [1, 1.5, 1.75], [1, 2, 2], [1, 1, 2], [1, 1, 1]];

    private enum StepKind { None, Delete, Leave, Add, Move }

    /// <param name="From">the item that is deleted or moved. One that leaves goes to another sense or word.</param>
    /// <param name="To">where it is afterwards</param>
    private record Step(StepKind Kind, int From = 0, int To = 0)
    {
        /// <summary>When two neighbours change places, the sync can't know which of them was moved</summary>
        public bool Moves(int index) => Kind is StepKind.Move && (From == index || (To == index && Math.Abs(To - From) == 1));
        public bool KeepsOrder => Kind is StepKind.None or StepKind.Delete or StepKind.Leave;
        public override string ToString() => Kind switch { StepKind.None => "nothing", StepKind.Delete => $"delete {From}", StepKind.Leave => $"move {From} elsewhere", StepKind.Add => $"add at {To}", _ => $"move {From} to {To}" };
    }

    private class History(double[] positions, Guid[] items)
    {
        public Guid EntryId { get; } = Guid.NewGuid();
        public Guid SenseId { get; } = Guid.NewGuid();
        /// <summary>Where items go that leave, in the same entry or in another one</summary>
        public Guid OtherEntryId { get; } = Guid.NewGuid();
        public Guid OtherSenseId { get; } = Guid.NewGuid();
        /// <summary>The order that all have, or had at the last sync. Those with the same position are ordered by id.</summary>
        public List<Guid> Items { get; set; } = [.. items.Order()];
        public double[] Positions => positions;
        public Step CrdtStep { get; set; } = new(StepKind.None);
        public Step FwDataStep { get; set; } = new(StepKind.None);
        public bool SharesPositions { get; set; }
        public List<Guid> CrdtOrder { get; set; } = [];
        public List<Guid> FwDataOrder { get; set; } = [];
        public string Log { get; set; } = $"[{string.Join(" ", positions)}]";
    }

    private static List<Step> Steps(ItemKind kind, int count) =>
    [
        new(StepKind.None),
        .. Enumerable.Range(0, count).Select(i => new Step(StepKind.Delete, i)),
        .. Enumerable.Range(0, kind is ItemKind.Components ? 0 : count).Select(i => new Step(StepKind.Leave, i)),
        .. Enumerable.Range(0, count + 1).Select(i => new Step(StepKind.Add, To: i)),
        .. from i in Enumerable.Range(0, count) from j in Enumerable.Range(0, count) where i != j select new Step(StepKind.Move, i, j),
    ];

    private ItemKind _kind;
    /// <summary>The words that are components. Those that are added later come after the first three.</summary>
    private readonly Guid[] _components = [.. Enumerable.Range(0, 7).Select(_ => Guid.NewGuid())];
    private int _round;

    [Theory]
    [InlineData(ItemKind.Pictures)]
    [InlineData(ItemKind.Senses)]
    [InlineData(ItemKind.Examples)]
    [InlineData(ItemKind.Components)]
    public async Task EveryPairOfSteps_EndsWithOneOrder(ItemKind kind)
    {
        _kind = kind;
        var steps = Steps(kind, 3);
        // links with the same position are ordered by an id that this test doesn't know
        var allPositions = kind switch { ItemKind.Pictures => Positions, ItemKind.Components => Positions[..2], _ => Positions[..3] };
        History[] histories = [.. from positions in allPositions from crdt in steps from fwData in steps select new History(positions, FirstItems()) { CrdtStep = crdt, FwDataStep = fwData }];
        if (kind is ItemKind.Components)
            foreach (var id in _components) await FwData.CreateEntry(new Entry { Id = id, LexemeForm = { ["en"] = $"component {id}" } });
        foreach (var history in histories)
        {
            await FwData.CreateEntry(new Entry { Id = history.EntryId, LexemeForm = { ["en"] = "word" }, Senses = [.. SensesOf(history)] });
            if (kind is ItemKind.Senses)
                await FwData.CreateEntry(new Entry { Id = history.OtherEntryId, LexemeForm = { ["en"] = "other" }, Senses = [NewSense(history.OtherSenseId)] });
            if (kind is ItemKind.Components)
                foreach (var id in history.Items) await FwData.CreateComplexFormComponent(Component(history, id));
        }
        await _fixture.SyncService.Import(Crdt, FwData);
        List<IChange> changes = [];
        foreach (var history in histories)
        {
            var links = kind is ItemKind.Components ? (await Crdt.GetEntry(history.EntryId))!.Components.ToDictionary(c => c.ComponentEntryId, c => c.Id) : [];
            changes.AddRange(history.Items.Select((id, i) => SetPosition(history, links.GetValueOrDefault(id, id), history.Positions[i])));
        }
        await _fixture.Services.GetRequiredService<HarmonyChangeWriter>().AddChanges(changes);
        var snapshot = await _fixture.RegenerateAndGetSnapshot();
        (await _fixture.SyncService.Sync(Crdt, FwData, snapshot)).Should().Match<SyncResult>(r => r.CrdtChanges == 0 && r.FwdataChanges == 0, "nobody did anything yet");

        List<string> faults = [];
        snapshot = await SyncAndCheck(histories, snapshot, faults);
        AssertNone(faults);

        _round++;
        foreach (var (history, i) in histories.Select((h, i) => (h, i)))
        {
            var next = Steps(kind, history.Items.Count);
            (history.CrdtStep, history.FwDataStep) = (next[i * 5 % next.Count], next[i * 7 / 3 % next.Count]);
        }
        await SyncAndCheck(histories, snapshot, faults);
        AssertNone(faults);

        await _fixture.Services.GetRequiredService<DataModel>().RegenerateSnapshots();
        foreach (var history in histories)
            if (!(await Order(Crdt, history)).SequenceEqual(history.Items)) faults.Add($"{history.Log}: another order after the replay");
        AssertNone(faults);
    }

    private static void AssertNone(List<string> faults) =>
        faults.Should().BeEmpty($"there were {faults.Count}, first:\n{string.Join('\n', faults.Take(20))}\n");

    private async Task<ProjectSnapshot> SyncAndCheck(History[] histories, ProjectSnapshot snapshot, List<string> faults)
    {
        foreach (var history in histories)
        {
            history.SharesPositions = (await GetItems(Crdt, history)).GroupBy(i => i.Order).Any(g => g.Count() > 1);
            history.CrdtOrder = await Do(Crdt, history, history.CrdtStep);
            history.FwDataOrder = await Do(FwData, history, history.FwDataStep);
            history.Log += $", FW Lite: {history.CrdtStep}, FieldWorks: {history.FwDataStep}";
            if (!history.SharesPositions && !(await Order(Crdt, history)).SequenceEqual(history.CrdtOrder)) faults.Add($"{history.Log}: not where FW Lite put it, before the sync");
        }

        await _fixture.SyncService.Sync(Crdt, FwData, snapshot);

        foreach (var history in histories)
        {
            var (crdt, fwData) = (history.CrdtOrder, history.FwDataOrder);
            var before = history.Items;
            var order = await Order(FwData, history);
            history.Items = order;
            var result = $"{history.Log}: before {Names(before)}, FW Lite {Names(crdt)}, FieldWorks {Names(fwData)}, now {Names(order)}";

            var deleted = before.Where(id => !crdt.Contains(id) || !fwData.Contains(id)).ToList();
            if (!(await Order(Crdt, history)).SequenceEqual(order)) faults.Add($"{result}: another order in FW Lite");
            if (!order.ToHashSet().SetEquals(crdt.Union(fwData).Except(deleted))) faults.Add($"{result}: not the right items");
            if (history.SharesPositions)
            {
                List<Guid> untouched = [.. before.Where((_, i) => !history.CrdtStep.Moves(i) && !history.FwDataStep.Moves(i)).Except(deleted)];
                if (!order.Where(untouched.Contains).SequenceEqual(untouched)) faults.Add($"{result}: one that nobody moved is elsewhere");
                continue;
            }
            if (history.CrdtStep.KeepsOrder && !order.SequenceEqual(fwData.Except(deleted))) faults.Add($"{result}: not the order of FieldWorks");
            if (history.FwDataStep.KeepsOrder && !order.SequenceEqual(crdt.Except(deleted))) faults.Add($"{result}: not the order of FW Lite");
            var both = crdt.Intersect(fwData).ToList();
            if (!CanHaveBoth(before, crdt, fwData, both)) continue;
            foreach (var a in both)
                foreach (var b in both)
                    if (crdt.IndexOf(a) < crdt.IndexOf(b) && fwData.IndexOf(a) < fwData.IndexOf(b) && order.IndexOf(a) > order.IndexOf(b))
                        faults.Add($"{result}: {Name(a)} was before {Name(b)} on both sides");

            string Name(Guid id) => before.Contains(id) ? $"{before.IndexOf(id)}" : crdt.Contains(id) ? "L" : "F";
            string Names(IEnumerable<Guid> ids) => $"[{string.Join(" ", ids.Select(Name))}]";
        }

        snapshot = await _fixture.RegenerateAndGetSnapshot();
        var second = await _fixture.SyncService.Sync(Crdt, FwData, snapshot);
        if ((second.CrdtChanges, second.FwdataChanges) != (0, 0)) faults.Add($"The second sync made {second.CrdtChanges} changes in FW Lite and {second.FwdataChanges} in FieldWorks");
        return snapshot;
    }

    /// <summary>
    /// Two moves can want what no order has: one puts 1 behind 2, the other one 0 behind 1, and both still have 0 before 2.
    /// </summary>
    private static bool CanHaveBoth(List<Guid> before, List<Guid> crdt, List<Guid> fwData, List<Guid> items)
    {
        // For every pair, the side that changed it. A circle is what leaves two items with equally many others before them.
        return items.Select(a => items.Count(b => a != b && IsBefore(b, a))).Distinct().Count() == items.Count;

        bool IsBefore(Guid a, Guid b)
        {
            var was = before.IndexOf(a) < before.IndexOf(b);
            return (crdt.IndexOf(a) < crdt.IndexOf(b) != was) || (fwData.IndexOf(a) < fwData.IndexOf(b) != was) ? !was : was;
        }
    }

    /// <returns>the order that the step should lead to</returns>
    private async Task<List<Guid>> Do(IMiniLcmApi api, History history, Step step)
    {
        List<Guid> order = [.. history.Items];
        if (step.Kind is StepKind.None) return order;
        var id = step.Kind is StepKind.Add ? NewItem(api) : order[step.From];
        order.Remove(id);
        if (step.Kind is StepKind.Delete or StepKind.Leave)
        {
            await (step.Kind is StepKind.Delete ? Delete(api, history, id) : Leave(api, history, id));
            return order;
        }
        var between = new BetweenPosition(order.Take(step.To).Cast<Guid?>().LastOrDefault(), order.Skip(step.To).Cast<Guid?>().FirstOrDefault());
        order.Insert(step.To, id);
        await (step.Kind is StepKind.Add ? Add(api, history, id, between) : Move(api, history, id, between));
        return order;
    }

    private Guid[] FirstItems() => _kind is ItemKind.Components ? _components[..3] : [Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid()];

    /// <summary>A component has to be a word that both sides have</summary>
    private Guid NewItem(IMiniLcmApi api) => _kind is ItemKind.Components ? _components[3 + (2 * _round) + (api == FwData ? 1 : 0)] : Guid.NewGuid();

    private IEnumerable<Sense> SensesOf(History history)
    {
        if (_kind is ItemKind.Senses) return history.Items.Select(NewSense);
        if (_kind is ItemKind.Components) return [];
        var sense = NewSense(history.SenseId);
        if (_kind is ItemKind.Pictures) sense.Pictures = [.. history.Items.Select(NewPicture)];
        else sense.ExampleSentences = [.. history.Items.Select(id => new ExampleSentence { Id = id })];
        return [sense, NewSense(history.OtherSenseId)];
    }

    private IChange SetPosition(History history, Guid id, double position) => _kind switch
    {
        ItemKind.Pictures => new ReorderSensePictureChange(id, history.SenseId, position),
        ItemKind.Senses => new LcmCrdt.Changes.SetOrderChange<Sense>(id, position),
        ItemKind.Examples => new LcmCrdt.Changes.SetOrderChange<ExampleSentence>(id, position),
        _ => new LcmCrdt.Changes.SetOrderChange<ComplexFormComponent>(id, position),
    };

    private Task Add(IMiniLcmApi api, History history, Guid id, BetweenPosition between) => _kind switch
    {
        ItemKind.Pictures => api.CreatePicture(history.EntryId, history.SenseId, NewPicture(id), between),
        ItemKind.Senses => api.CreateSense(history.EntryId, NewSense(id), between),
        ItemKind.Examples => api.CreateExampleSentence(history.EntryId, history.SenseId, new ExampleSentence { Id = id }, between),
        _ => api.CreateComplexFormComponent(Component(history, id), Components(history, between)),
    };

    private Task Move(IMiniLcmApi api, History history, Guid id, BetweenPosition between) => _kind switch
    {
        ItemKind.Pictures => api.MovePicture(history.EntryId, history.SenseId, id, between),
        ItemKind.Senses => api.MoveSense(history.EntryId, id, between),
        ItemKind.Examples => api.MoveExampleSentence(history.EntryId, history.SenseId, id, between),
        _ => api.MoveComplexFormComponent(Component(history, id), Components(history, between)),
    };

    private Task Delete(IMiniLcmApi api, History history, Guid id) => _kind switch
    {
        ItemKind.Pictures => api.DeletePicture(history.EntryId, history.SenseId, id),
        ItemKind.Senses => api.DeleteSense(history.EntryId, id),
        ItemKind.Examples => api.DeleteExampleSentence(history.EntryId, history.SenseId, id),
        _ => api.DeleteComplexFormComponent(Component(history, id)),
    };

    private Task Leave(IMiniLcmApi api, History history, Guid id) => _kind switch
    {
        ItemKind.Pictures => api.MovePicture(history.EntryId, history.OtherSenseId, id, new BetweenPosition(null, null), MoveKind.Reparent),
        ItemKind.Senses => api.MoveSense(history.OtherEntryId, id, new BetweenPosition(history.OtherSenseId, null), MoveKind.Reparent),
        _ => api.MoveExampleSentence(history.EntryId, history.OtherSenseId, id, new BetweenPosition(null, null), MoveKind.Reparent),
    };

    private static Sense NewSense(Guid id) => new() { Id = id, Gloss = { ["en"] = "sense" } };
    private static Picture NewPicture(Guid id) => new() { Id = id, MediaUri = MediaUri.NotFound };
    private static ComplexFormComponent Component(History history, Guid id) => new() { ComplexFormEntryId = history.EntryId, ComponentEntryId = id };
    private static BetweenPosition<ComplexFormComponent> Components(History history, BetweenPosition between) =>
        new(between.Previous is { } previous ? Component(history, previous) : null, between.Next is { } next ? Component(history, next) : null);

    private async Task<List<(Guid Id, double Order)>> GetItems(IMiniLcmApi api, History history)
    {
        var entry = (await api.GetEntry(history.EntryId))!;
        return _kind switch
        {
            ItemKind.Senses => [.. entry.Senses.Select(s => (s.Id, s.Order))],
            ItemKind.Components => [.. entry.Components.Select(c => (c.ComponentEntryId, c.Order))],
            ItemKind.Pictures => [.. entry.Senses.Single(s => s.Id == history.SenseId).Pictures.Select(p => (p.Id, p.Order))],
            _ => [.. entry.Senses.Single(s => s.Id == history.SenseId).ExampleSentences.Select(e => (e.Id, e.Order))],
        };
    }

    private async Task<List<Guid>> Order(IMiniLcmApi api, History history) => [.. (await GetItems(api, history)).Select(i => i.Id)];
}
