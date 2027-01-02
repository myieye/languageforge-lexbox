using FwLiteProjectSync.Tests.Fixtures;
using MiniLcm;
using MiniLcm.Models;
using SIL.LCModel;
using SIL.LCModel.Infrastructure;

namespace FwLiteProjectSync.Tests;

public class SenseListedTwiceSyncTests : IAsyncLifetime
{
    private readonly SyncFixture _fixture = SyncFixture.Create("sense-listed-twice", nameof(SenseListedTwiceSyncTests));

    public Task InitializeAsync() => _fixture.InitializeAsync();
    public Task DisposeAsync() => _fixture.DisposeAsync();

    [Fact]
    public async Task AFileThatListsASenseTwice_Syncs()
    {
        var (crdt, fwData) = (_fixture.CrdtApi, _fixture.FwDataApi);
        var entry = await fwData.CreateEntry(new Entry
        {
            LexemeForm = { ["en"] = "word" },
            Senses = [new Sense { Gloss = { ["en"] = "one" } }, new Sense { Gloss = { ["en"] = "two" } }]
        });
        await _fixture.SyncService.Import(crdt, fwData);
        var snapshot = await _fixture.RegenerateAndGetSnapshot();

        var lexEntry = fwData.Cache.ServiceLocator.GetInstance<ILexEntryRepository>().GetObject(entry.Id);
        // Liblcm lists one that is last already a second time
        NonUndoableUnitOfWorkHelper.Do(fwData.Cache.ActionHandlerAccessor, () => lexEntry.SensesOS.Add(lexEntry.SensesOS.Last()));
        await crdt.UpdateSense(entry.Id, entry.Senses[0].Id, new UpdateObjectInput<Sense>().Set(s => s.Gloss["en"], "edited"));

        await _fixture.SyncService.Sync(crdt, fwData, snapshot);
        var again = await _fixture.SyncService.Sync(crdt, fwData, await _fixture.RegenerateAndGetSnapshot());

        (again.CrdtChanges, again.FwdataChanges).Should().Be((0, 0));
        foreach (var api in new IMiniLcmApi[] { crdt, fwData })
            (await api.GetEntry(entry.Id))!.Senses.Select(s => s.Gloss["en"]).Should().Equal("edited", "two");
    }
}
