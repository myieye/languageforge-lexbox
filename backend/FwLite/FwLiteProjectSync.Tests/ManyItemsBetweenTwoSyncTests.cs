using FwDataMiniLcmBridge.Api;
using FwLiteProjectSync.Tests.Fixtures;
using MiniLcm;
using MiniLcm.Media;
using MiniLcm.Models;
using MiniLcm.SyncHelpers;

namespace FwLiteProjectSync.Tests;

/// <summary>
/// A position in the CRDT is a number between those of the neighbours. Many items that come in between in one sync must not use up the space,
/// or some get the same position and the order is gone.
/// </summary>
public class ManyItemsBetweenTwoSyncTests : IAsyncLifetime
{
    private const int Many = 120;
    private readonly SyncFixture _fixture = new();
    private readonly Guid _entryId = Guid.NewGuid();
    private readonly Guid _senseId = Guid.NewGuid();
    private IMiniLcmApi Crdt => _fixture.CrdtApi;
    private FwDataMiniLcmApi FwData => _fixture.FwDataApi;

    public Task InitializeAsync() => _fixture.InitializeAsync();
    public Task DisposeAsync() => _fixture.DisposeAsync();

    [Theory]
    [InlineData("senses", false)]
    [InlineData("senses", true)]
    [InlineData("examples", false)]
    [InlineData("examples", true)]
    [InlineData("components", false)]
    [InlineData("components", true)]
    [InlineData("pictures", false)]
    [InlineData("pictures", true)]
    public async Task ItemsAddedInFieldWorks_KeepTheirOrder(string kind, bool atTheStart)
    {
        await FwData.CreateEntry(new Entry { Id = _entryId, LexemeForm = { ["en"] = "word" }, Senses = [new() { Id = _senseId, Gloss = { ["en"] = "sense" } }] });
        var last = kind == "senses" ? _senseId : await Add(kind, new BetweenPosition(null, null));
        var first = atTheStart ? (Guid?)null : await Add(kind, new BetweenPosition(null, last));
        await _fixture.SyncService.Import(Crdt, FwData);
        var snapshot = await _fixture.RegenerateAndGetSnapshot();

        // As when somebody types one after the other, each below the one before
        var previous = first ?? await Add(kind, new BetweenPosition(null, last));
        for (var i = 0; i < Many; i++) previous = await Add(kind, new BetweenPosition(previous, last));
        var order = await Order(FwData, kind);

        await _fixture.SyncService.Sync(Crdt, FwData, snapshot);

        (await Order(FwData, kind)).Should().Equal(order, "a sync doesn't change the order in FieldWorks");
        (await Order(Crdt, kind)).Should().Equal(order);
        var again = await _fixture.SyncService.Sync(Crdt, FwData, await _fixture.RegenerateAndGetSnapshot());
        (again.CrdtChanges, again.FwdataChanges).Should().Be((0, 0));
    }

    [Fact]
    public async Task SensesMovedInFieldWorks_KeepTheirOrder()
    {
        Sense[] senses = [.. Enumerable.Range(0, 140).Select(i => new Sense { Id = Guid.NewGuid(), Gloss = { ["en"] = $"sense {i}" } })];
        await FwData.CreateEntry(new Entry { Id = _entryId, LexemeForm = { ["en"] = "word" }, Senses = [.. senses] });
        await _fixture.SyncService.Import(Crdt, FwData);
        var snapshot = await _fixture.RegenerateAndGetSnapshot();

        var previous = senses[0].Id;
        foreach (var sense in senses[80..])
        {
            await FwData.MoveSense(_entryId, sense.Id, new BetweenPosition(previous, senses[1].Id));
            previous = sense.Id;
        }
        Guid[] order = [.. new[] { senses[0] }.Concat(senses[80..]).Concat(senses[1..80]).Select(s => s.Id)];
        (await Order(FwData, "senses")).Should().Equal(order);

        await _fixture.SyncService.Sync(Crdt, FwData, snapshot);

        (await Order(FwData, "senses")).Should().Equal(order, "a sync doesn't change the order in FieldWorks");
        (await Order(Crdt, "senses")).Should().Equal(order);
    }

    /// <summary>Those that move to another sense are created there, those in the same sense are only reordered</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task PicturesMovedInFieldWorks_KeepTheirOrder(bool fromAnotherSense)
    {
        var otherId = Guid.NewGuid();
        await FwData.CreateEntry(new Entry { Id = _entryId, LexemeForm = { ["en"] = "word" }, Senses = [new() { Id = _senseId, Gloss = { ["en"] = "sense" } }, new() { Id = otherId, Gloss = { ["en"] = "other" } }] });
        var first = await Add("pictures", new BetweenPosition(null, null));
        var last = await Add("pictures", new BetweenPosition(first, null));
        // more of them stay than move, or the diff moves the others instead
        var end = last;
        for (var i = 0; i < 80; i++) end = await AddPicture(_senseId, new BetweenPosition(end, null));
        List<Guid> moved = [];
        for (var i = 0; i < 60; i++) moved.Add(await AddPicture(fromAnotherSense ? otherId : _senseId, new BetweenPosition(moved.LastOrDefault(end), null)));
        await _fixture.SyncService.Import(Crdt, FwData);
        var snapshot = await _fixture.RegenerateAndGetSnapshot();

        var previous = first;
        foreach (var id in moved)
        {
            await FwData.MovePicture(_entryId, _senseId, id, new BetweenPosition(previous, last), fromAnotherSense ? MoveKind.Reparent : MoveKind.Reorder);
            previous = id;
        }
        var order = await Order(FwData, "pictures");
        order[..62].Should().Equal([first, .. moved, last]);

        await _fixture.SyncService.Sync(Crdt, FwData, snapshot);

        (await Order(FwData, "pictures")).Should().Equal(order, "a sync doesn't change the order in FieldWorks");
        (await Order(Crdt, "pictures")).Should().Equal(order);
    }

    /// <summary>What FieldWorks put them next to is gone in FW Lite. FieldWorks keeps the order that somebody chose there.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task PicturesPutBeforeOneThatWasDeletedInTheCrdt_KeepTheirOrder(bool atTheStart)
    {
        await FwData.CreateEntry(new Entry { Id = _entryId, LexemeForm = { ["en"] = "word" }, Senses = [new() { Id = _senseId, Gloss = { ["en"] = "sense" } }] });
        List<Guid> pictures = [await AddPicture(_senseId, new BetweenPosition(null, null))];
        while (pictures.Count < 5) pictures.Add(await AddPicture(_senseId, new BetweenPosition(pictures[^1], null)));
        await _fixture.SyncService.Import(Crdt, FwData);
        var snapshot = await _fixture.RegenerateAndGetSnapshot();
        var (before, gone) = atTheStart ? ((Guid?)null, pictures[0]) : (pictures[0], pictures[1]);

        await Crdt.DeletePicture(_entryId, _senseId, gone);
        var added = await AddPicture(_senseId, new BetweenPosition(before, gone));
        await FwData.MovePicture(_entryId, _senseId, pictures[4], new BetweenPosition(added, gone));
        var order = (await Order(FwData, "pictures")).Where(id => id != gone).ToArray();

        await _fixture.SyncService.Sync(Crdt, FwData, snapshot);

        (await Order(FwData, "pictures")).Should().Equal(order);
        (await Order(Crdt, "pictures")).Should().Equal(order);
    }

    [Fact]
    public async Task WritingSystemsAdded_KeepTheirOrder()
    {
        await FwData.CreateEntry(new Entry { Id = _entryId, LexemeForm = { ["en"] = "word" } });
        await _fixture.SyncService.Import(Crdt, FwData);
        await Crdt.CreateWritingSystem(NewWritingSystem("en-x-last"));
        var before = await Crdt.GetWritingSystems();
        var after = before with { Vernacular = [.. before.Vernacular[..^1], .. Enumerable.Range(0, Many).Select(i => NewWritingSystem($"en-x-n{i}")), before.Vernacular[^1]] };
        for (var i = 0; i < after.Vernacular.Length; i++) after.Vernacular[i] = after.Vernacular[i] with { Order = i };

        await WritingSystemSync.Sync(before, after, Crdt);

        (await Crdt.GetWritingSystems()).Vernacular.Select(ws => ws.WsId).Should().Equal(after.Vernacular.Select(ws => ws.WsId));

        static WritingSystem NewWritingSystem(string id) =>
            new() { Id = Guid.NewGuid(), Type = WritingSystemType.Vernacular, WsId = id, Name = id, Abbreviation = id, Font = "Arial" };
    }

    private async Task<Guid> Add(string kind, BetweenPosition between)
    {
        var id = Guid.NewGuid();
        switch (kind)
        {
            case "senses":
                await FwData.CreateSense(_entryId, new Sense { Id = id, Gloss = { ["en"] = "sense" } }, between);
                break;
            case "examples":
                await FwData.CreateExampleSentence(_entryId, _senseId, new ExampleSentence { Id = id }, between);
                break;
            case "pictures":
                return await AddPicture(_senseId, between);
            case "components":
                await FwData.CreateEntry(new Entry { Id = id, LexemeForm = { ["en"] = $"component {id}" } });
                await FwData.CreateComplexFormComponent(Component(id), new(Neighbour(between.Previous), Neighbour(between.Next)));
                break;
        }
        return id;

        ComplexFormComponent? Neighbour(Guid? component) => component is null ? null : Component(component.Value);
        ComplexFormComponent Component(Guid component) => new() { ComplexFormEntryId = _entryId, ComponentEntryId = component };
    }

    private async Task<Guid> AddPicture(Guid senseId, BetweenPosition between) =>
        (await FwData.CreatePicture(_entryId, senseId, new Picture { Id = Guid.NewGuid(), MediaUri = MediaUri.NotFound }, between)).Id;

    private async Task<Guid[]> Order(IMiniLcmApi api, string kind)
    {
        var entry = (await api.GetEntry(_entryId))!;
        return kind switch
        {
            "senses" => [.. entry.Senses.Select(s => s.Id)],
            "examples" => [.. entry.Senses.Single(s => s.Id == _senseId).ExampleSentences.Select(e => e.Id)],
            "pictures" => [.. entry.Senses.Single(s => s.Id == _senseId).Pictures.Select(p => p.Id)],
            _ => [.. entry.Components.Select(c => c.ComponentEntryId)],
        };
    }
}
