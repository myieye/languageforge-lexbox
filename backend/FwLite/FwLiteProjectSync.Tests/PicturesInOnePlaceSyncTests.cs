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

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public async Task PicturesChangedInBothAtRandom_GetTheSameOrder(int seed)
    {
        var random = new Random(seed);
        await FwData.CreateEntry(new Entry { Id = _entryId, LexemeForm = { ["en"] = "word" }, Senses = [new() { Id = _senseId, Gloss = { ["en"] = "sense" } }] });
        await _fixture.SyncService.Import(Crdt, FwData);
        var snapshot = await _fixture.RegenerateAndGetSnapshot();
        for (var round = 1; round <= 8; round++)
        {
            await ChangeAtRandom(FwData, random);
            var changedHere = random.Next(3) > 0;
            if (changedHere) await ChangeAtRandom(Crdt, random);
            var order = await Order(FwData);

            snapshot = (await Sync(snapshot)).Snapshot;

            (await Order(Crdt)).Should().Equal(await Order(FwData), "both have the same order after round {0}", round);
            if (!changedHere) (await Order(FwData)).Should().Equal(order, "only FieldWorks was changed in round {0}", round);
            (await Sync(snapshot)).Changes.Should().Be((0, 0), "nothing is left to sync after round {0}", round);
        }
    }

    private async Task ChangeAtRandom(IMiniLcmApi api, Random random)
    {
        for (var i = random.Next(4); i > 0; i--)
        {
            var order = (await Order(api)).ToList();
            var moved = order.Count > 1 && random.Next(2) == 0 ? order[random.Next(order.Count)] : (Guid?)null;
            if (moved is not null) order.Remove(moved.Value);
            var place = random.Next(order.Count + 1);
            var between = new BetweenPosition(place > 0 ? order[place - 1] : null, place < order.Count ? order[place] : null);
            if (moved is null) await AddPicture(api, between);
            else if (random.Next(4) == 0) await api.DeletePicture(_entryId, _senseId, moved.Value);
            else await api.MovePicture(_entryId, _senseId, moved.Value, between);
        }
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
