using LcmCrdt.Changes;
using Microsoft.EntityFrameworkCore;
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
        // the next sense was deleted, so the first pick is 1 + 1, which is taken
        var between = new BetweenPosition(_senseIds[0], Guid.NewGuid());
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

    /// <summary>
    /// The other side moved one item to the far end, so "previous + 1" or "next - 1" is no longer the end of the list.
    /// The moved item still goes to the end where it was put, past siblings that weren't there on the other side.
    /// </summary>
    [Theory]
    [InlineData(new double[] { 1, 2, 3, 0 }, 1, 3, null, "3,0,2,1")] // b is put last, after d
    [InlineData(new double[] { 5, 2, 3, 4 }, 2, null, 0, "2,1,3,0")] // c is put first, before a
    public async Task PuttingASenseLastOrFirst_PutsItLastOrFirst(double[] orders, int moved, int? previous, int? next, string expected)
    {
        await AddSenses(orders);

        await _fixture.Api.SubmitMoveSense(_entryId, _senseIds[moved], new BetweenPosition(Id(previous), Id(next)));

        var senses = (await _fixture.Api.GetEntry(_entryId))!.Senses;
        string.Join(",", senses.Select(s => Array.IndexOf(_senseIds, s.Id))).Should().Be(expected);
        senses.Select(s => s.Order).Should().OnlyHaveUniqueItems();

        Guid? Id(int? index) => index is null ? null : _senseIds[index.Value];
    }

    /// <summary>One of the neighbours is gone (-1), or on the other side by now. It goes directly beside the other one, also when more are nearer than 1.</summary>
    [Theory]
    [InlineData(new[] { 1, 1.5, 1.75, 3 }, 0, -1, "0,3,1,2")]
    [InlineData(new[] { 1, 1.5, 1.75, 3 }, -1, 2, "0,1,3,2")]
    [InlineData(new[] { 1, 1.5, 0, 3 }, 0, 2, "2,0,3,1")]
    public async Task PuttingASenseBesideOne_DoesNotPutItPastOthers(double[] orders, int previous, int next, string expected)
    {
        await AddSenses(orders);

        await _fixture.Api.SubmitMoveSense(_entryId, _senseIds[3], new BetweenPosition(Id(previous), Id(next)));

        var senses = (await _fixture.Api.GetEntry(_entryId))!.Senses;
        string.Join(",", senses.Select(s => Array.IndexOf(_senseIds, s.Id))).Should().Be(expected);

        Guid Id(int index) => index < 0 ? Guid.NewGuid() : _senseIds[index];
    }

    /// <summary>FieldWorks puts several senses before the first one, which is in another entry by now, or deleted. The orders are stored, so every device has the same.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task TheFirstSenseLeaves_AndOthersArePutBeforeIt(bool isDeleted)
    {
        await AddSenses(1, 2, 3, 4);
        var other = await _fixture.Api.CreateEntry(new Entry { LexemeForm = { ["en"] = "other" } });
        if (isDeleted) await _fixture.Api.DeleteSense(_entryId, _senseIds[0]);
        else await _fixture.Api.MoveSense(other.Id, _senseIds[0], new BetweenPosition(null, null), MoveKind.Reparent);
        Guid[] added = [Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid()];

        for (var i = 0; i < added.Length; i++)
            await _fixture.Api.SubmitCreateSense(_entryId, new Sense { Id = added[i] }, new BetweenPosition(i == 0 ? null : added[i - 1], _senseIds[0]));
        await _fixture.Api.SubmitMoveSense(_entryId, _senseIds[3], new BetweenPosition(added[^1], _senseIds[0]));

        await AssertOrder();
        await _fixture.DataModel.RegenerateSnapshots();
        await AssertOrder();

        async Task AssertOrder() => (await _fixture.Api.GetEntry(_entryId))!.Senses.Select(s => s.Id).Should().Equal([.. added, _senseIds[3], _senseIds[1], _senseIds[2]]);
    }

    /// <summary>FieldWorks puts many beside a sense that is in another entry by now. If each took half of what is left, about 50 would use up all numbers.</summary>
    [Theory]
    [InlineData(0, -1, "after the previous one")]
    [InlineData(-1, 1, "before the next one")]
    [InlineData(null, -1, "first")]
    public async Task ManySensesBesideOneThatIsGone_KeepTheirOrder(int? previous, int next, string where)
    {
        await AddSenses(1, 2, 3, 4);
        List<Guid> expected = [.. _senseIds];
        var added = Enumerable.Range(0, 70).Select(_ => Guid.NewGuid()).ToArray();
        expected.InsertRange(previous is null ? 0 : 1, added);

        for (var i = 0; i < added.Length; i++)
        {
            var between = new BetweenPosition(i == 0 ? Id(previous) : added[i - 1], Id(next)) { MoreToCome = added.Length - 1 - i };
            await _fixture.Api.SubmitCreateSense(_entryId, new Sense { Id = added[i] }, between);
        }

        var senses = (await _fixture.Api.GetEntry(_entryId))!.Senses;
        senses.Select(s => s.Order).Should().OnlyHaveUniqueItems();
        senses.Select(s => s.Id).Should().Equal(expected, where);

        Guid? Id(int? index) => index is null ? null : index < 0 ? Guid.NewGuid() : _senseIds[index.Value];
    }

    /// <summary>FieldWorks puts d and e beside a component that was removed here. That one is gone, which doesn't mean that they were put first or last.</summary>
    [Theory]
    [InlineData(1, 0, 1, "a,d,e,c")] // between a and b, b is gone
    [InlineData(1, 1, 2, "a,d,e,c")] // between b and c, b is gone
    [InlineData(0, null, 0, "d,e,b,c")] // before a, which is gone
    [InlineData(2, 2, null, "a,b,d,e")] // after c, which is gone
    public async Task PuttingAComponentBesideOneThatWasRemoved(int removed, int? previous, int? next, string expected)
    {
        var complexForm = await _fixture.Api.CreateEntry(new Entry { LexemeForm = { ["en"] = "complex form" } });
        List<Entry> entries = [];
        foreach (var name in "abcde") entries.Add(await _fixture.Api.CreateEntry(new Entry { LexemeForm = { ["en"] = $"{name}" } }));
        foreach (var entry in entries[..3]) await _fixture.Api.CreateComplexFormComponent(Component(entry));
        await _fixture.Api.DeleteComplexFormComponent(Component(entries[removed]));
        BetweenPosition<ComplexFormComponent> forD = new(Neighbour(previous), Neighbour(next)), forE = new(Component(entries[3]), Neighbour(next));

        await _fixture.Api.SubmitCreateComplexFormComponent(Component(entries[3]), forD);
        await _fixture.Api.SubmitCreateComplexFormComponent(Component(entries[4]), forE);
        (await Order()).Should().Be(expected);

        await _fixture.Api.SubmitMoveComplexFormComponent(Component(entries[4]), forE);
        (await Order()).Should().Be(expected, "the same again changes nothing");

        // as FieldWorks has it, without an id
        ComplexFormComponent Component(Entry entry) => new() { ComplexFormEntryId = complexForm.Id, ComponentEntryId = entry.Id };
        ComplexFormComponent? Neighbour(int? index) => index is null ? null : Component(entries[index.Value]);
        async Task<string> Order() =>
            string.Join(",", (await _fixture.Api.GetEntry(complexForm.Id))!.Components.Select(c => entries.Single(e => e.Id == c.ComponentEntryId).LexemeForm["en"]));
    }

    /// <summary>The same for pictures, which are placed by code of their own</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task TheFirstPictureLeaves_AndOthersArePutBeforeIt(bool atTheStart)
    {
        await AddSenses(1);
        var pictures = await AddPictures(5);
        var kept = atTheStart ? (Guid?)null : pictures[0];
        var gone = atTheStart ? pictures[0] : pictures[1];
        // others are nearer than 1 to the one before
        if (!atTheStart) await _fixture.Api.MovePicture(_entryId, _senseIds[0], pictures[2], new BetweenPosition(pictures[0], pictures[1]));
        await _fixture.Api.DeletePicture(_entryId, _senseIds[0], gone);
        Guid[] added = [Guid.NewGuid(), Guid.NewGuid()];

        for (var i = 0; i < added.Length; i++)
            await _fixture.Api.SubmitCreatePicture(_entryId, _senseIds[0], new Picture { Id = added[i] }, new BetweenPosition(i == 0 ? kept : added[i - 1], gone));
        await _fixture.Api.SubmitMovePicture(_entryId, _senseIds[0], pictures[4], new BetweenPosition(added[^1], gone));

        await AssertOrder();
        await _fixture.DataModel.RegenerateSnapshots();
        await AssertOrder();

        async Task AssertOrder() => (await GetPictures()).Select(p => p.Id).Should()
            .Equal(atTheStart ? [.. added, pictures[4], pictures[1], pictures[2], pictures[3]] : [pictures[0], .. added, pictures[4], pictures[2], pictures[3]]);
    }

    private async Task<Guid[]> AddPictures(int count)
    {
        var ids = new Guid[count];
        for (var i = 0; i < count; i++) ids[i] = (await _fixture.Api.CreatePicture(_entryId, _senseIds[0], new Picture { Id = Guid.NewGuid() })).Id;
        return ids;
    }

    private async Task<List<Picture>> GetPictures() => (await _fixture.Api.GetSense(_entryId, _senseIds[0]))!.Pictures;

    /// <summary>Both sides can have the same new picture, as after a sync that was interrupted. It isn't created again, so it stays where it is.</summary>
    [Fact]
    public async Task CreatingAPictureThatIsThereAlready_KeepsItsOrder()
    {
        await AddSenses(1);
        var ids = new Guid[3];
        for (var i = 0; i < ids.Length; i++) ids[i] = (await _fixture.Api.CreatePicture(_entryId, _senseIds[0], new Picture { Id = Guid.NewGuid() })).Id;

        // 1 + 1 is taken, so a new one would get another position
        await _fixture.Api.SubmitCreatePicture(_entryId, _senseIds[0], new Picture { Id = ids[2] }, new BetweenPosition(ids[0], Guid.NewGuid()));

        (await _fixture.Api.GetSense(_entryId, _senseIds[0]))!.Pictures.Select(p => (p.Id, p.Order)).Should().Equal((ids[0], 1), (ids[1], 2), (ids[2], 3));
    }

    /// <summary>Both sides can make the same move. The item's own order isn't taken, so the sync leaves it where it is.</summary>
    [Fact]
    public async Task MovingAnItemToWhereItIs_KeepsItsOrder()
    {
        await AddSenses(1, 2, 1.5);
        var betweenSenses = new BetweenPosition(_senseIds[0], _senseIds[1]);
        foreach (var kind in Enum.GetValues<MoveKind>())
        {
            await _fixture.Api.MoveSense(_entryId, _senseIds[2], betweenSenses, kind);
            (await Orders())[_senseIds[2]].Should().Be(1.5);
            await _fixture.Api.SubmitMoveSense(_entryId, _senseIds[2], betweenSenses, kind);
            (await Orders())[_senseIds[2]].Should().Be(1.5);
        }

        var examples = new List<ExampleSentence>();
        for (var i = 0; i < 3; i++) examples.Add(await _fixture.Api.CreateExampleSentence(_entryId, _senseIds[0], new ExampleSentence { Id = Guid.NewGuid() }));
        var betweenExamples = new BetweenPosition(examples[0].Id, examples[1].Id);
        foreach (var kind in Enum.GetValues<MoveKind>())
        {
            await MoveTwice(() => _fixture.Api.MoveExampleSentence(_entryId, _senseIds[0], examples[2].Id, betweenExamples, kind), GetExampleOrder);
            await MoveTwice(() => _fixture.Api.SubmitMoveExampleSentence(_entryId, _senseIds[0], examples[2].Id, betweenExamples, kind), GetExampleOrder);
        }
        async Task<double> GetExampleOrder() => (await _fixture.Api.GetExampleSentence(_entryId, _senseIds[0], examples[2].Id))!.Order;

        var components = new List<ComplexFormComponent>();
        var complexForm = await _fixture.Api.CreateEntry(new Entry { LexemeForm = { ["en"] = "complex form" } });
        for (var i = 0; i < 3; i++)
        {
            var component = await _fixture.Api.CreateEntry(new Entry { LexemeForm = { ["en"] = $"component {i}" } });
            components.Add(await _fixture.Api.CreateComplexFormComponent(ComplexFormComponent.FromEntries(complexForm, component)));
        }
        await MoveTwice(() => _fixture.Api.SubmitMoveComplexFormComponent(components[2], new(components[0], components[1])),
            async () => (await _fixture.Api.GetEntry(complexForm.Id))!.Components.Single(c => c.Id == components[2].Id).Order);

        string[] codes = ["de", "fr", "es"];
        foreach (var code in codes)
            await _fixture.Api.CreateWritingSystem(new WritingSystem { Id = Guid.NewGuid(), WsId = code, Type = WritingSystemType.Analysis, Name = code, Abbreviation = code, Font = "Arial" });
        await MoveTwice(() => _fixture.Api.MoveWritingSystem("es", WritingSystemType.Analysis, new("de", "fr")),
            async () => (await _fixture.DbContext.Set<WritingSystem>().AsNoTracking().SingleAsync(ws => ws.WsId == "es")).Order);

        async Task MoveTwice(Func<Task> move, Func<Task<double>> getOrder)
        {
            await move();
            var order = await getOrder();
            await move();
            (await getOrder()).Should().Be(order);
        }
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
