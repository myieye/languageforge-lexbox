using LcmCrdt.Changes;
using MiniLcm.Media;
using MiniLcm.SyncHelpers;
using SIL.Harmony.Changes;
using SIL.Harmony.Core;

namespace LcmCrdt.Tests;

public class TakenOrderTests : IAsyncLifetime
{
    private readonly MiniLcmApiFixture _fixture = new();
    private readonly Guid _entryId = Guid.NewGuid();
    private readonly Guid[] _senseIds = [Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid()];

    public async Task InitializeAsync()
    {
        await _fixture.InitializeAsync();
        await _fixture.Api.CreateEntry(new Entry { Id = _entryId, LexemeForm = { ["en"] = "test" } });
    }

    public Task DisposeAsync() => _fixture.DisposeAsync();

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task PlacingASense_WritesNoOrderButItsOwn(bool newSense)
    {
        await AddSenses(1, 2, 3, 4);
        var moved = newSense ? Guid.NewGuid() : _senseIds[3];
        // without the next sense, the first pick is 1 + 1, which is taken
        var between = new BetweenPosition(_senseIds[0], null);
        var before = await Orders();
        var changesBefore = _fixture.DbContext.Set<ChangeEntity<IChange>>().Count();

        if (newSense) await _fixture.Api.SubmitCreateSense(_entryId, new Sense { Id = moved }, between);
        else await _fixture.Api.SubmitMoveSense(_entryId, moved, between);

        var after = await Orders();
        after[moved].Should().Be(1.5);
        after.Remove(moved);
        before.Remove(moved);
        after.Should().Equal(before);
        _fixture.DbContext.Set<ChangeEntity<IChange>>().Count().Should().Be(changesBefore + 1);
    }

    /// <summary>Every version has to get the same orders from the same history, also the shared ones that older versions picked.</summary>
    [Fact]
    public async Task ReplayingHistory_KeepsOrdersThatSiblingsShare()
    {
        await AddSenses(1, 2, 2, 3);
        await Add(new LcmCrdt.Changes.SetOrderChange<Sense>(_senseIds[3], 2));
        var pictures = new[] { Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid() };
        await Add(new CreateSensePictureChange(NewPicture(pictures[0]), _senseIds[0]));
        await Add(new CreateSensePictureChange(NewPicture(pictures[1]), _senseIds[0]));
        // the only change that picks its order while it is applied
        await Add(new CreateSensePictureChange(NewPicture(pictures[2]), _senseIds[0], new BetweenPosition(pictures[0], null)));
        await AssertOrders();

        await _fixture.DataModel.RegenerateSnapshots();

        await AssertOrders();

        async Task AssertOrders()
        {
            var senses = await Orders();
            _senseIds.Select(id => senses[id]).Should().Equal(1, 2, 2, 2);
            var sense = await _fixture.Api.GetSense(_entryId, _senseIds[0]);
            pictures.Select(id => sense!.Pictures.Single(p => p.Id == id).Order).Should().Equal(1, 2, 2);
        }
    }

    private static Picture NewPicture(Guid id) => new() { Id = id, MediaUri = MediaUri.NotFound };

    private Task Add(IChange change) => _fixture.DataModel.AddChange(Guid.NewGuid(), change);

    private async Task AddSenses(params double[] orders)
    {
        for (var i = 0; i < orders.Length; i++)
            await Add(new CreateSenseChange(new Sense { Id = _senseIds[i], Order = orders[i] }, _entryId));
    }

    private async Task<Dictionary<Guid, double>> Orders() =>
        (await _fixture.Api.GetEntry(_entryId))!.Senses.ToDictionary(s => s.Id, s => s.Order);
}
