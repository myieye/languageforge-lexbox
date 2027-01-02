using FwLiteProjectSync.Tests.Fixtures;
using LcmCrdt.Harmony;
using LcmCrdt.Tests.Utils;
using LexCore.Sync;
using Microsoft.Extensions.DependencyInjection;
using MiniLcm.Models;
using MiniLcm.SyncHelpers;
using SIL.Harmony;
using SIL.LCModel;
using SIL.LCModel.Infrastructure;

namespace FwLiteProjectSync.Tests;

public class ConcurrentSenseMoveSyncTests : IAsyncLifetime
{
    private readonly SyncFixture _fixture = new();

    public Task InitializeAsync() => _fixture.InitializeAsync();
    public Task DisposeAsync() => _fixture.DisposeAsync();

    /// <summary>
    /// Both sides put a sense last, and the first sync used to give the two the same order in the CRDT. FieldWorks keeps subsenses with their parent,
    /// so the second sync moves the subsense in the CRDT. It found no place between the two, and FieldWorks then lost the nesting.
    /// </summary>
    [Fact]
    [Trait("Category", "Integration")]
    public async Task SensesMovedOnBothSides_KeepASubsenseThatNobodyMoved()
    {
        var fwDataApi = _fixture.FwDataApi;
        var crdtApi = _fixture.CrdtApi;
        // senses with the same order are sorted by id
        var parent = new Sense { Id = new("10000000-0000-0000-0000-000000000000"), Gloss = { ["en"] = "parent" } };
        var subsense = new Sense { Id = new("00000000-0000-0000-0000-000000000001"), Gloss = { ["en"] = "subsense" } };
        var other = new Sense { Id = new("20000000-0000-0000-0000-000000000000"), Gloss = { ["en"] = "other" } };
        var last = new Sense { Id = new("30000000-0000-0000-0000-000000000000"), Gloss = { ["en"] = "last" } };
        var entry = await fwDataApi.CreateEntry(new Entry { LexemeForm = { ["en"] = "entry" }, Senses = [parent, subsense, other, last] });
        var lexEntry = fwDataApi.EntriesRepository.GetObject(entry.Id);
        ILexSense LexSense(Sense sense) => lexEntry.AllSenses.Single(s => s.Guid == sense.Id);
        void EditFwData(Action edit) => UndoableUnitOfWorkHelper.DoUsingNewOrCurrentUOW(
            "Move sense", "Move sense back", fwDataApi.Cache.ServiceLocator.ActionHandler, edit);
        EditFwData(() => LexSense(parent).SensesOS.Insert(0, LexSense(subsense)));
        await _fixture.SyncService.Import(crdtApi, fwDataApi);
        var snapshot = await _fixture.RegenerateAndGetSnapshot();

        await crdtApi.MoveSense(entry.Id, parent.Id, new BetweenPosition(last.Id, null));
        EditFwData(() => lexEntry.SensesOS.Insert(lexEntry.SensesOS.Count, LexSense(other)));
        await _fixture.SyncService.Sync(crdtApi, fwDataApi, snapshot);
        snapshot = await _fixture.RegenerateAndGetSnapshot();
        LexSense(subsense).Owner.Guid.Should().Be(parent.Id);

        (await _fixture.SyncService.Sync(crdtApi, fwDataApi, snapshot)).FwdataChanges.Should().Be(0);
        snapshot = await _fixture.RegenerateAndGetSnapshot();

        LexSense(subsense).Owner.Guid.Should().Be(parent.Id);
        lexEntry.AllSenses.Select(s => s.Guid).Should().Equal(last.Id, parent.Id, subsense.Id, other.Id);
        (await crdtApi.GetEntry(entry.Id))!.Senses.Select(s => s.Id).Should().Equal(lexEntry.AllSenses.Select(s => s.Guid));
        (await _fixture.SyncService.Sync(crdtApi, fwDataApi, snapshot)).Should().Be(new SyncResult(0, 0));
    }

    /// <summary>
    /// A sense put first or last mustn't land between a parent and its subsense, because FieldWorks would then make it a subsense too.
    /// The far end of the list has moved in FW Lite, so the first position that the sync tries belongs to the subsense or the parent.
    /// </summary>
    [Theory]
    [Trait("Category", "Integration")]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ASensePutFirstOrLast_DoesNotBecomeASubsense(bool first)
    {
        var fwDataApi = _fixture.FwDataApi;
        var crdtApi = _fixture.CrdtApi;
        Sense NewSense(string gloss) => new() { Id = Guid.NewGuid(), Gloss = { ["en"] = gloss } };
        var (parent, subsense, moved, other, end) = (NewSense("parent"), NewSense("subsense"), NewSense("moved"), NewSense("other"), NewSense("end"));
        var entry = await fwDataApi.CreateEntry(new Entry
        {
            LexemeForm = { ["en"] = "entry" },
            Senses = first ? [end, other, moved, parent, subsense] : [parent, subsense, moved, other, end],
        });
        var lexEntry = fwDataApi.EntriesRepository.GetObject(entry.Id);
        ILexSense LexSense(Sense sense) => lexEntry.AllSenses.Single(s => s.Guid == sense.Id);
        void EditFwData(Action edit) => UndoableUnitOfWorkHelper.DoUsingNewOrCurrentUOW(
            "Move sense", "Move sense back", fwDataApi.Cache.ServiceLocator.ActionHandler, edit);
        EditFwData(() => LexSense(parent).SensesOS.Insert(0, LexSense(subsense)));
        await _fixture.SyncService.Import(crdtApi, fwDataApi);
        var snapshot = await _fixture.RegenerateAndGetSnapshot();

        await crdtApi.MoveSense(entry.Id, end.Id, first ? new BetweenPosition(subsense.Id, null) : new BetweenPosition(null, parent.Id));
        EditFwData(() => lexEntry.SensesOS.Insert(first ? 0 : lexEntry.SensesOS.Count, LexSense(moved)));
        await _fixture.SyncService.Sync(crdtApi, fwDataApi, snapshot);

        LexSense(moved).Owner.Should().Be(lexEntry);
        LexSense(subsense).Owner.Guid.Should().Be(parent.Id);
        lexEntry.AllSenses.Select(s => s.Guid).Should().Equal(first
            ? [moved.Id, other.Id, parent.Id, subsense.Id, end.Id]
            : [end.Id, parent.Id, subsense.Id, other.Id, moved.Id]);
    }

    /// <summary>
    /// Two devices that each add a sense while offline give both the same position. FieldWorks then puts a subsense between the two, where nothing fits,
    /// so FW Lite could keep another order after the sync.
    /// </summary>
    [Theory]
    [Trait("Category", "Integration")]
    [InlineData(2, 0)]
    [InlineData(3, 0)]
    [InlineData(3, 1)]
    [InlineData(3, 2)]
    public async Task ASubsenseFitsBetweenSensesWithTheSamePosition(int count, int parentIndex)
    {
        var fwDataApi = _fixture.FwDataApi;
        var crdtApi = _fixture.CrdtApi;
        // senses with the same order are sorted by id
        var senses = Enumerable.Range(1, count).Select(i => new Sense { Id = new($"{i}0000000-0000-0000-0000-000000000000"), Gloss = { ["en"] = $"{i}" } }).ToList();
        var end = new Sense { Id = Guid.NewGuid(), Gloss = { ["en"] = "end" } };
        var subsense = new Sense { Id = new("90000000-0000-0000-0000-000000000000"), Gloss = { ["en"] = "subsense" } };
        var entry = await fwDataApi.CreateEntry(new Entry { LexemeForm = { ["en"] = "entry" }, Senses = [.. senses, end] });
        var lexEntry = fwDataApi.EntriesRepository.GetObject(entry.Id);
        ILexSense LexSense(Sense sense) => lexEntry.AllSenses.Single(s => s.Guid == sense.Id);
        await _fixture.SyncService.Import(crdtApi, fwDataApi);
        var changes = _fixture.Services.GetRequiredService<HarmonyChangeWriter>();
        foreach (var sense in senses) await changes.AddChange(new LcmCrdt.Changes.SetOrderChange<Sense>(sense.Id, 1));
        var snapshot = await _fixture.RegenerateAndGetSnapshot();

        await fwDataApi.CreateSense(entry.Id, subsense);
        UndoableUnitOfWorkHelper.DoUsingNewOrCurrentUOW("Move sense", "Move sense back", fwDataApi.Cache.ServiceLocator.ActionHandler,
            () => LexSense(senses[parentIndex]).SensesOS.Insert(0, LexSense(subsense)));
        await _fixture.SyncService.Sync(crdtApi, fwDataApi, snapshot);

        List<Guid> expected = [.. senses.Select(s => s.Id), end.Id];
        expected.Insert(parentIndex + 1, subsense.Id);
        LexSense(subsense).Owner.Guid.Should().Be(senses[parentIndex].Id);
        lexEntry.AllSenses.Select(s => s.Guid).Should().Equal(expected);
        (await crdtApi.GetEntry(entry.Id))!.Senses.Select(s => s.Id).Should().Equal(expected);
        (await _fixture.SyncService.Sync(crdtApi, fwDataApi, await _fixture.RegenerateAndGetSnapshot())).Should().Be(new SyncResult(0, 0));
    }

    /// <summary>
    /// An older app moves a sense without its subsenses. The sync then puts those behind it, and not the senses around it,
    /// whose places another device can have changed before that.
    /// </summary>
    [Fact]
    [Trait("Category", "Integration")]
    public async Task AMoveThatArrivesLate_KeepsItsPlaceAmongSensesThatNobodyMoved()
    {
        var fwDataApi = _fixture.FwDataApi;
        var crdtApi = _fixture.CrdtApi;
        Sense NewSense(string gloss) => new() { Id = Guid.NewGuid(), Gloss = { ["en"] = gloss } };
        var (parent, second, last) = (NewSense("parent"), NewSense("second"), NewSense("last"));
        Sense[] subsenses = [NewSense("a"), NewSense("b"), NewSense("c")];
        var entry = await fwDataApi.CreateEntry(new Entry { LexemeForm = { ["en"] = "entry" }, Senses = [parent, .. subsenses, second, last] });
        var lexEntry = fwDataApi.EntriesRepository.GetObject(entry.Id);
        UndoableUnitOfWorkHelper.DoUsingNewOrCurrentUOW("Move senses", "Move senses back", fwDataApi.Cache.ServiceLocator.ActionHandler, () =>
        {
            foreach (var (i, sense) in subsenses.Index()) lexEntry.SensesOS[0].SensesOS.Insert(i, lexEntry.AllSenses.Single(s => s.Guid == sense.Id));
        });
        await _fixture.SyncService.Import(crdtApi, fwDataApi);
        var snapshot = await _fixture.RegenerateAndGetSnapshot();
        var orders = (await crdtApi.GetEntry(entry.Id))!.Senses.ToDictionary(s => s.Id, s => s.Order);
        var offline = DateTimeOffset.UtcNow;
        await Task.Delay(20);

        await crdtApi.MoveSense(entry.Id, parent.Id, new BetweenPosition(second.Id, last.Id));
        await _fixture.SyncService.Sync(crdtApi, fwDataApi, snapshot);
        snapshot = await _fixture.RegenerateAndGetSnapshot();
        await ((ISyncable)_fixture.Services.GetRequiredService<DataModel>()).AddRangeFromSync([
            SyncedCommit.Create(offline, new LcmCrdt.Changes.SetOrderChange<Sense>(last.Id, (orders[subsenses[2].Id] + orders[second.Id]) / 2))
        ]);
        await _fixture.SyncService.Sync(crdtApi, fwDataApi, snapshot);

        Guid[] expected = [last.Id, second.Id, parent.Id, .. subsenses.Select(s => s.Id)];
        lexEntry.AllSenses.Select(s => s.Guid).Should().Equal(expected);
        subsenses.Should().OnlyContain(s => lexEntry.AllSenses.Single(l => l.Guid == s.Id).Owner.Guid == parent.Id);
        (await crdtApi.GetEntry(entry.Id))!.Senses.Select(s => s.Id).Should().Equal(expected);
        (await _fixture.SyncService.Sync(crdtApi, fwDataApi, await _fixture.RegenerateAndGetSnapshot())).Should().Be(new SyncResult(0, 0));
    }
}
