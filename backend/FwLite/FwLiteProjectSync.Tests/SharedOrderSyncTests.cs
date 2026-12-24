using FwLiteProjectSync.Tests.Fixtures;
using LcmCrdt;
using LcmCrdt.Changes;
using LexCore.Sync;
using Microsoft.Extensions.DependencyInjection;
using MiniLcm;
using MiniLcm.Models;
using MiniLcm.SyncHelpers;
using SIL.Harmony;

namespace FwLiteProjectSync.Tests;

/// <summary>
/// Two people who each add an item while offline give it the same order. Such siblings are shown by order, then id.
/// </summary>
public class SharedOrderSyncTests : IAsyncLifetime
{
    private readonly SyncFixture _fixture = new();
    private readonly Guid _entryId = Guid.NewGuid();
    private readonly Guid _senseA = new("a0000000-0000-0000-0000-000000000000");
    private readonly Guid _senseB = new("b0000000-0000-0000-0000-000000000000");
    private readonly Guid _senseC = new("c0000000-0000-0000-0000-000000000000");
    private ProjectSnapshot? _snapshot;

    public async Task InitializeAsync()
    {
        await _fixture.InitializeAsync();
        await _fixture.FwDataApi.CreateEntry(new Entry { Id = _entryId, LexemeForm = { ["en"] = "apple" } });
        await _fixture.SyncService.Import(_fixture.CrdtApi, _fixture.FwDataApi);
        _snapshot = await _fixture.RegenerateAndGetSnapshot();

        var dataModel = _fixture.Services.GetRequiredService<DataModel>();
        foreach (var id in new[] { _senseA, _senseB })
        {
            await dataModel.AddChange(Guid.NewGuid(), new CreateSenseChange(new Sense { Id = id, Order = 1 }, _entryId));
        }
        await Sync();
        (await FwDataSenses()).Should().Equal(_senseA, _senseB);
    }

    public Task DisposeAsync() => _fixture.DisposeAsync();

    [Fact]
    public async Task ASenseAddedBetweenThemInFieldWorksStaysThere()
    {
        await _fixture.FwDataApi.CreateSense(_entryId, new Sense { Id = _senseC }, new BetweenPosition(_senseA, _senseB));

        await Sync();

        (await FwDataSenses()).Should().Equal(_senseA, _senseC, _senseB);
        (await CrdtSenses()).Should().Equal(_senseA, _senseC, _senseB);
        var quiet = await Sync();
        quiet.CrdtChanges.Should().Be(0);
        quiet.FwdataChanges.Should().Be(0);
    }

    [Fact]
    public async Task SwappingThemInFieldWorksSticks()
    {
        await _fixture.FwDataApi.MoveSense(_entryId, _senseB, new BetweenPosition(null, _senseA));

        await Sync();

        (await FwDataSenses()).Should().Equal(_senseB, _senseA);
        (await CrdtSenses()).Should().Equal(_senseB, _senseA);
    }

    private async Task<SyncResult> Sync()
    {
        var result = await _fixture.SyncService.Sync(_fixture.CrdtApi, _fixture.FwDataApi, _snapshot!);
        _snapshot = await _fixture.RegenerateAndGetSnapshot();
        return result;
    }

    private async Task<Guid[]> FwDataSenses() => await Senses(_fixture.FwDataApi);
    private async Task<Guid[]> CrdtSenses() => await Senses(_fixture.CrdtApi);
    private async Task<Guid[]> Senses(IMiniLcmApi api) => [.. (await api.GetEntry(_entryId))!.Senses.Select(s => s.Id)];
}
