using FwDataMiniLcmBridge.Api;
using FwLiteProjectSync.Tests.Fixtures;
using MiniLcm;
using MiniLcm.Media;
using MiniLcm.Models;
using MiniLcm.SyncHelpers;

namespace FwLiteProjectSync.Tests;

/// <summary>Two pictures get the same position when FW Lite and FieldWorks each add one. A third still has to fit in between.</summary>
public class PicturesInOnePlaceSyncTests : IAsyncLifetime
{
    private readonly SyncFixture _fixture = new();
    private readonly Guid _entryId = Guid.NewGuid();
    private readonly Guid _senseId = Guid.NewGuid();
    private IMiniLcmApi Crdt => _fixture.CrdtApi;
    private FwDataMiniLcmApi FwData => _fixture.FwDataApi;

    public Task InitializeAsync() => _fixture.InitializeAsync();
    public Task DisposeAsync() => _fixture.DisposeAsync();

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task PictureThatFieldWorksPutsBetweenThem_GoesThere(bool isNew)
    {
        await FwData.CreateEntry(new Entry { Id = _entryId, LexemeForm = { ["en"] = "word" }, Senses = [new() { Id = _senseId, Gloss = { ["en"] = "sense" } }] });
        var first = await AddPicture(FwData);
        await _fixture.SyncService.Import(Crdt, FwData);
        var snapshot = await _fixture.RegenerateAndGetSnapshot();
        await AddPicture(Crdt);
        await AddPicture(FwData);
        snapshot = (await Sync(snapshot)).Snapshot;
        var pictures = await Order(FwData);
        pictures.Should().HaveCount(3).And.StartWith(first);

        var between = new BetweenPosition(pictures[1], pictures[2]);
        if (isNew) await AddPicture(FwData, between);
        else await FwData.MovePicture(_entryId, _senseId, first, between);
        var order = await Order(FwData);
        snapshot = (await Sync(snapshot)).Snapshot;

        (await Order(FwData)).Should().Equal(order, "a sync doesn't change the order in FieldWorks");
        (await Order(Crdt)).Should().Equal(order);
        (await Sync(snapshot)).Changes.Should().Be((0, 0));
    }

    private async Task<((int, int) Changes, ProjectSnapshot Snapshot)> Sync(ProjectSnapshot snapshot)
    {
        var result = await _fixture.SyncService.Sync(Crdt, FwData, snapshot);
        return ((result.CrdtChanges, result.FwdataChanges), await _fixture.RegenerateAndGetSnapshot());
    }

    private async Task<Guid> AddPicture(IMiniLcmApi api, BetweenPosition? between = null)
    {
        var id = Guid.NewGuid();
        await api.CreatePicture(_entryId, _senseId, new Picture { Id = id, MediaUri = MediaUri.NotFound }, between);
        return id;
    }

    private async Task<Guid[]> Order(IMiniLcmApi api) =>
        [.. (await api.GetSense(_entryId, _senseId))!.Pictures.Select(p => p.Id)];
}
