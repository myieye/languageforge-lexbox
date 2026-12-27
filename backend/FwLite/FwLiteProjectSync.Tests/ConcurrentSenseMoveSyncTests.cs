using FwLiteProjectSync.Tests.Fixtures;
using LexCore.Sync;
using MiniLcm.Models;
using MiniLcm.SyncHelpers;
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
}
