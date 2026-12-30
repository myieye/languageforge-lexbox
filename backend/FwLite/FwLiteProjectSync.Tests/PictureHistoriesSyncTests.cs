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

namespace FwLiteProjectSync.Tests;

/// <summary>
/// Every pair of one step in FW Lite and one in FieldWorks on three pictures, from several positions, each in an entry of its own.
/// After the sync a second pair follows, on what the first one left.
/// Nothing fits between two pictures that share a position, so one that is put there can end up behind them. All others have to stay.
/// </summary>
public class PictureHistoriesSyncTests : IAsyncLifetime
{
    private readonly SyncFixture _fixture = new();
    private CrdtMiniLcmApi Crdt => _fixture.CrdtApi;
    private FwDataMiniLcmApi FwData => _fixture.FwDataApi;

    public Task InitializeAsync() => _fixture.InitializeAsync();
    public Task DisposeAsync() => _fixture.DisposeAsync();

    /// <summary>What data can have already: pictures got the same position when two devices each added one</summary>
    private static readonly double[][] Positions = [[1, 2, 3], [1, 1.5, 1.75], [1, 2, 2], [1, 1, 2], [1, 1, 1]];

    private enum StepKind { None, Delete, Add, Move }

    /// <param name="From">the picture that is deleted or moved</param>
    /// <param name="To">where it is afterwards</param>
    private record Step(StepKind Kind, int From = 0, int To = 0)
    {
        /// <summary>When two neighbours change places, the sync can't know which of them was moved</summary>
        public bool Moves(int index) => Kind is StepKind.Move && (From == index || (To == index && Math.Abs(To - From) == 1));
        public bool KeepsOrder => Kind is StepKind.None or StepKind.Delete;
        public override string ToString() => Kind switch { StepKind.None => "nothing", StepKind.Delete => $"delete {From}", StepKind.Add => $"add at {To}", _ => $"move {From} to {To}" };
    }

    private class History(double[] positions)
    {
        public Guid EntryId { get; } = Guid.NewGuid();
        public Guid SenseId { get; } = Guid.NewGuid();
        /// <summary>The order that all have, or had at the last sync. Those with the same position are ordered by id.</summary>
        public List<Guid> Pictures { get; set; } = [.. positions.Select(_ => Guid.NewGuid()).Order()];
        public double[] Positions => positions;
        public Step CrdtStep { get; set; } = new(StepKind.None);
        public Step FwDataStep { get; set; } = new(StepKind.None);
        public bool SharesPositions { get; set; }
        public List<Guid> CrdtOrder { get; set; } = [];
        public List<Guid> FwDataOrder { get; set; } = [];
        public string Log { get; set; } = $"[{string.Join(" ", positions)}]";
    }

    private static List<Step> Steps(int count) =>
    [
        new(StepKind.None),
        .. Enumerable.Range(0, count).Select(i => new Step(StepKind.Delete, i)),
        .. Enumerable.Range(0, count + 1).Select(i => new Step(StepKind.Add, To: i)),
        .. from i in Enumerable.Range(0, count) from j in Enumerable.Range(0, count) where i != j select new Step(StepKind.Move, i, j),
    ];

    [Fact]
    public async Task EveryPairOfSteps_EndsWithOneOrder()
    {
        var steps = Steps(3);
        History[] histories = [.. from positions in Positions from crdt in steps from fwData in steps select new History(positions) { CrdtStep = crdt, FwDataStep = fwData }];
        foreach (var history in histories)
        {
            await FwData.CreateEntry(new Entry
            {
                Id = history.EntryId,
                LexemeForm = { ["en"] = "word" },
                Senses = [new() { Id = history.SenseId, Gloss = { ["en"] = "sense" }, Pictures = [.. history.Pictures.Select(NewPicture)] }],
            });
        }
        await _fixture.SyncService.Import(Crdt, FwData);
        await _fixture.Services.GetRequiredService<HarmonyChangeWriter>().AddChanges(histories.SelectMany(h =>
            h.Pictures.Select((id, i) => new ReorderSensePictureChange(id, h.SenseId, h.Positions[i]))));
        var snapshot = await _fixture.RegenerateAndGetSnapshot();
        (await _fixture.SyncService.Sync(Crdt, FwData, snapshot)).Should().Match<SyncResult>(r => r.CrdtChanges == 0 && r.FwdataChanges == 0, "nobody did anything yet");

        List<string> faults = [];
        snapshot = await SyncAndCheck(histories, snapshot, faults);
        AssertNone(faults);

        foreach (var (history, i) in histories.Select((h, i) => (h, i)))
        {
            var next = Steps(history.Pictures.Count);
            (history.CrdtStep, history.FwDataStep) = (next[i * 5 % next.Count], next[i * 7 / 3 % next.Count]);
        }
        await SyncAndCheck(histories, snapshot, faults);
        AssertNone(faults);

        await _fixture.Services.GetRequiredService<DataModel>().RegenerateSnapshots();
        foreach (var history in histories)
            if (!(await Order(Crdt, history)).SequenceEqual(history.Pictures)) faults.Add($"{history.Log}: another order after the replay");
        AssertNone(faults);
    }

    private static void AssertNone(List<string> faults) =>
        faults.Should().BeEmpty($"there were {faults.Count}, first:\n{string.Join('\n', faults.Take(20))}\n");

    private async Task<ProjectSnapshot> SyncAndCheck(History[] histories, ProjectSnapshot snapshot, List<string> faults)
    {
        foreach (var history in histories)
        {
            history.SharesPositions = (await Crdt.GetSense(history.EntryId, history.SenseId))!.Pictures.GroupBy(p => p.Order).Any(g => g.Count() > 1);
            history.CrdtOrder = await Do(Crdt, history, history.CrdtStep);
            history.FwDataOrder = await Do(FwData, history, history.FwDataStep);
            history.Log += $", FW Lite: {history.CrdtStep}, FieldWorks: {history.FwDataStep}";
            if (!history.SharesPositions && !(await Order(Crdt, history)).SequenceEqual(history.CrdtOrder)) faults.Add($"{history.Log}: not where FW Lite put it, before the sync");
        }

        await _fixture.SyncService.Sync(Crdt, FwData, snapshot);

        foreach (var history in histories)
        {
            var (crdt, fwData) = (history.CrdtOrder, history.FwDataOrder);
            var before = history.Pictures;
            var order = await Order(FwData, history);
            history.Pictures = order;
            var result = $"{history.Log}: before {Names(before)}, FW Lite {Names(crdt)}, FieldWorks {Names(fwData)}, now {Names(order)}";

            var deleted = before.Where(id => !crdt.Contains(id) || !fwData.Contains(id)).ToList();
            if (!(await Order(Crdt, history)).SequenceEqual(order)) faults.Add($"{result}: another order in FW Lite");
            if (!order.ToHashSet().SetEquals(crdt.Union(fwData).Except(deleted))) faults.Add($"{result}: not the right pictures");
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
    private static bool CanHaveBoth(List<Guid> before, List<Guid> crdt, List<Guid> fwData, List<Guid> pictures)
    {
        // For every pair, the side that changed it. A circle is what leaves two pictures with equally many others before them.
        return pictures.Select(a => pictures.Count(b => a != b && IsBefore(b, a))).Distinct().Count() == pictures.Count;

        bool IsBefore(Guid a, Guid b)
        {
            var was = before.IndexOf(a) < before.IndexOf(b);
            return (crdt.IndexOf(a) < crdt.IndexOf(b) != was) || (fwData.IndexOf(a) < fwData.IndexOf(b) != was) ? !was : was;
        }
    }

    /// <returns>the order that the step should lead to</returns>
    private static async Task<List<Guid>> Do(IMiniLcmApi api, History history, Step step)
    {
        List<Guid> order = [.. history.Pictures];
        if (step.Kind is StepKind.None) return order;
        var id = step.Kind is StepKind.Add ? Guid.NewGuid() : order[step.From];
        order.Remove(id);
        if (step.Kind is StepKind.Delete)
        {
            await api.DeletePicture(history.EntryId, history.SenseId, id);
            return order;
        }
        var between = new BetweenPosition(order.Take(step.To).Cast<Guid?>().LastOrDefault(), order.Skip(step.To).Cast<Guid?>().FirstOrDefault());
        order.Insert(step.To, id);
        if (step.Kind is StepKind.Add) await api.CreatePicture(history.EntryId, history.SenseId, NewPicture(id), between);
        else await api.MovePicture(history.EntryId, history.SenseId, id, between);
        return order;
    }

    private static Picture NewPicture(Guid id) => new() { Id = id, MediaUri = MediaUri.NotFound };

    private static async Task<List<Guid>> Order(IMiniLcmApi api, History history) =>
        [.. (await api.GetSense(history.EntryId, history.SenseId))!.Pictures.Select(p => p.Id)];
}
