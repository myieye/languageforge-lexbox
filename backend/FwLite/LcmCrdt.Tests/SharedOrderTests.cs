using LcmCrdt.Changes;
using MiniLcm.SyncHelpers;
using IChange = SIL.Harmony.Changes.IChange;

namespace LcmCrdt.Tests;

public class SharedOrderTests : IAsyncLifetime
{
    private readonly Guid _projectId = Guid.NewGuid();
    private readonly MiniLcmApiFixture _fixture;
    private readonly Guid _entryId = Guid.NewGuid();
    private readonly Guid _senseId = Guid.NewGuid();

    public SharedOrderTests() => _fixture = MiniLcmApiFixture.Create(projectId: _projectId);

    public async Task InitializeAsync()
    {
        await _fixture.InitializeAsync();
        await _fixture.Api.CreateEntry(new Entry { Id = _entryId, LexemeForm = { ["en"] = "apple" }, Senses = [new Sense { Id = _senseId }] });
    }

    public Task DisposeAsync() => _fixture.DisposeAsync();

    [Fact]
    public async Task TwoOfflineDevicesPickTheSameOrder_AndAThirdSenseStillFitsBetween()
    {
        await using var other = MiniLcmApiFixture.Create(seedWs: false, _projectId);
        await other.InitializeAsync("other-device", _projectId);
        await _fixture.DataModel.SyncWith(other.DataModel);
        await _fixture.Api.CreateSense(_entryId, new Sense { Id = Guid.NewGuid() });
        await other.Api.CreateSense(_entryId, new Sense { Id = Guid.NewGuid() });
        await _fixture.DataModel.SyncWith(other.DataModel);

        var senses = (await _fixture.Api.GetEntry(_entryId))!.Senses;
        senses.Should().HaveCount(3);
        senses[1].Order.Should().Be(senses[2].Order);

        var added = Guid.NewGuid();
        await _fixture.Api.CreateSense(_entryId, new Sense { Id = added }, new BetweenPosition(senses[1].Id, senses[2].Id));
        await _fixture.DataModel.SyncWith(other.DataModel);

        Guid[] expected = [_senseId, senses[1].Id, added, senses[2].Id];
        (await _fixture.Api.GetEntry(_entryId))!.Senses.Select(s => s.Id).Should().Equal(expected);
        (await other.Api.GetEntry(_entryId))!.Senses.Select(s => s.Id).Should().Equal(expected);
    }

    // All senses start with one order. '+' marks a new sense, without one d is dragged there
    [Theory]
    [InlineData("a+xbcd", "abc+yd", "axbcyd")]
    [InlineData("a+xbcd", "abcd+y", "axbcdy")]
    [InlineData("a+xbcdef", "abcde+yf", "axbcdeyf")]
    [InlineData("abc+xd", "a+ybcd", "aybcxd")]
    [InlineData("adbc", "a+ybcd", "adybc")]
    [InlineData("adbc", "abc+yd", "adbcy")]
    public async Task TwoOfflineDevicesMakeRoomInOneGroup_AndNothingElseMoves(string first, string second, string expected)
    {
        await using var other = MiniLcmApiFixture.Create(seedWs: false, _projectId);
        await other.InitializeAsync("other-device", _projectId);
        var entryId = (await _fixture.Api.CreateEntry(new Entry { LexemeForm = { ["en"] = "pear" } })).Id;
        foreach (var letter in first.Replace("+x", "").Order())
        {
            await _fixture.DataModel.AddChange(Guid.NewGuid(), new CreateSenseChange(new Sense { Id = SenseId(letter), Order = 1 }, entryId));
        }
        await _fixture.DataModel.SyncWith(other.DataModel);

        // if both give d an order, the later one wins
        await Edit(other.Api, second);
        await Edit(_fixture.Api, first);
        await _fixture.DataModel.SyncWith(other.DataModel);

        (await Letters(_fixture.Api)).Should().Be(expected);
        (await Letters(other.Api)).Should().Be(expected);

        async Task Edit(IMiniLcmApi api, string result)
        {
            var isNew = result.Contains('+');
            var sequence = result.Replace("+", "");
            var index = isNew ? result.IndexOf('+') : sequence.IndexOf('d');
            Guid? Neighbour(int i) => i >= 0 && i < sequence.Length ? SenseId(sequence[i]) : null;
            var between = new BetweenPosition(Neighbour(index - 1), Neighbour(index + 1));
            if (isNew) await api.CreateSense(entryId, new Sense { Id = SenseId(sequence[index]) }, between);
            else await api.MoveSense(entryId, SenseId(sequence[index]), between);
        }

        async Task<string> Letters(IMiniLcmApi api) =>
            string.Concat((await api.GetEntry(entryId))!.Senses.Select(s => (char)s.Id.ToByteArray()[^1]));

        static Guid SenseId(char letter) => new(0, 0, 0, 0, 0, 0, 0, 0, 0, 0, (byte)letter);
    }

    [Fact]
    public async Task ASenseAddedAfterAGroupWithOneOrder_StaysAfterIt_WhenAnotherDeviceMakesRoomInTheGroup()
    {
        await using var other = MiniLcmApiFixture.Create(seedWs: false, _projectId);
        await other.InitializeAsync("other-device", _projectId);
        var entryId = (await _fixture.Api.CreateEntry(new Entry { LexemeForm = { ["en"] = "pear" } })).Id;
        // y has the lowest id, so it would come first if it shared an order
        Guid[] ids = [.. Enumerable.Range(1, 5).Select(i => new Guid(i, 0, 0, new byte[8]))];
        var (y, a, b, c, x) = (ids[0], ids[1], ids[2], ids[3], ids[4]);
        foreach (var (id, order) in new[] { (a, 1), (b, 1), (c, 2) })
        {
            await _fixture.DataModel.AddChange(Guid.NewGuid(), new CreateSenseChange(new Sense { Id = id, Order = order }, entryId));
        }
        await _fixture.DataModel.SyncWith(other.DataModel);

        await _fixture.Api.CreateSense(entryId, new Sense { Id = x }, new BetweenPosition(a, b));
        await other.Api.CreateSense(entryId, new Sense { Id = y }, new BetweenPosition(b, c));
        await _fixture.DataModel.SyncWith(other.DataModel);

        (await _fixture.Api.GetEntry(entryId))!.Senses.Select(s => s.Id).Should().Equal(a, x, b, y, c);
    }

    public enum Ordered { Sense, SenseFromOtherEntry, ExampleSentence, ExampleSentenceFromOtherSense, Component, WritingSystem, Picture }

    [Theory]
    [InlineData(Ordered.Sense)]
    [InlineData(Ordered.SenseFromOtherEntry)]
    [InlineData(Ordered.ExampleSentence)]
    [InlineData(Ordered.ExampleSentenceFromOtherSense)]
    [InlineData(Ordered.Component)]
    [InlineData(Ordered.WritingSystem)]
    [InlineData(Ordered.Picture)]
    public async Task ItemsMoveAndAreAddedBetweenSiblingsWithOneOrder(Ordered type)
    {
        foreach (var name in new[] { "de", "es", "fr" }) await Add(type, name, null);
        foreach (var id in await Ids(type)) await SetSameOrder(type, id);
        var before = await Names(type);

        await Add(type, "pt", (before[0], before[1]));
        (await Names(type)).Should().Equal(before[0], "pt", before[1], before[2]);

        await Move(type, before[2], (before[0], "pt"));
        (await Names(type)).Should().Equal(before[0], before[2], "pt", before[1]);
    }

    private readonly Dictionary<string, Guid> _ids = [];
    private string Name(Guid id) => _ids.Single(kvp => kvp.Value == id).Key;
    private BetweenPosition? Position((string Previous, string Next)? between) =>
        between is null ? null : new BetweenPosition(_ids[between.Value.Previous], _ids[between.Value.Next]);

    private ComplexFormComponent Component(string name) =>
        new() { ComplexFormEntryId = _entryId, ComponentEntryId = _ids[name] };

    private async Task Add(Ordered type, string name, (string Previous, string Next)? between)
    {
        var api = _fixture.Api;
        var id = _ids[name] = Guid.NewGuid();
        switch (type)
        {
            case Ordered.Sense or Ordered.SenseFromOtherEntry:
                if (between is null || type == Ordered.Sense) await api.CreateSense(await SenseParent(type), new Sense { Id = id }, Position(between));
                else
                {
                    await api.CreateSense(_entryId, new Sense { Id = id });
                    await api.MoveSense(await SenseParent(type), id, Position(between)!, MoveKind.Reparent);
                }
                break;
            case Ordered.ExampleSentence:
                await api.CreateExampleSentence(_entryId, _senseId, new ExampleSentence { Id = id }, Position(between));
                break;
            case Ordered.ExampleSentenceFromOtherSense:
                if (between is null) goto case Ordered.ExampleSentence;
                var otherSense = await api.CreateSense(_entryId, new Sense { Id = Guid.NewGuid() });
                await api.CreateExampleSentence(_entryId, otherSense.Id, new ExampleSentence { Id = id });
                await api.MoveExampleSentence(_entryId, _senseId, id, Position(between)!, MoveKind.Reparent);
                break;
            case Ordered.Component:
                await api.CreateEntry(new Entry { Id = id, LexemeForm = { ["en"] = name } });
                await api.CreateComplexFormComponent(Component(name),
                    between is null ? null : new(Component(between.Value.Previous), Component(between.Value.Next)));
                break;
            case Ordered.WritingSystem:
                await api.CreateWritingSystem(
                    new WritingSystem { Id = id, WsId = name, Name = name, Abbreviation = name, Font = "Arial", Type = WritingSystemType.Analysis },
                    between is null ? null : new(between.Value.Previous, between.Value.Next));
                break;
            case Ordered.Picture:
                await api.CreatePicture(_entryId, _senseId, new Picture { Id = id, MediaUri = new(Guid.NewGuid(), "test") }, Position(between));
                break;
        }
    }

    private async Task Move(Ordered type, string name, (string Previous, string Next) between)
    {
        var api = _fixture.Api;
        var position = Position(between)!;
        await (type switch
        {
            Ordered.Sense or Ordered.SenseFromOtherEntry => api.MoveSense(await SenseParent(type), _ids[name], position),
            Ordered.ExampleSentence or Ordered.ExampleSentenceFromOtherSense => api.MoveExampleSentence(_entryId, _senseId, _ids[name], position),
            Ordered.Component => api.MoveComplexFormComponent(Component(name), new(Component(between.Previous), Component(between.Next))),
            Ordered.WritingSystem => api.MoveWritingSystem(name, WritingSystemType.Analysis, new(between.Previous, between.Next)),
            Ordered.Picture => api.MovePicture(_entryId, _senseId, _ids[name], position),
            _ => throw new ArgumentOutOfRangeException(nameof(type)),
        });
    }

    private Guid? _emptyEntryId;
    private async Task<Guid> SenseParent(Ordered type) =>
        _emptyEntryId ??= (await _fixture.Api.CreateEntry(new Entry { Id = Guid.NewGuid(), LexemeForm = { ["en"] = type.ToString() } })).Id;

    private async Task<Guid[]> Ids(Ordered type)
    {
        var api = _fixture.Api;
        return type switch
        {
            Ordered.Sense or Ordered.SenseFromOtherEntry => [.. (await api.GetEntry(await SenseParent(type)))!.Senses.Select(s => s.Id)],
            Ordered.ExampleSentence or Ordered.ExampleSentenceFromOtherSense => [.. (await api.GetSense(_entryId, _senseId))!.ExampleSentences.Select(e => e.Id)],
            Ordered.Component => [.. (await api.GetEntry(_entryId))!.Components.Select(c => c.Id)],
            // the fixture already added English
            Ordered.WritingSystem => [.. (await api.GetWritingSystems()).Analysis.Where(ws => ws.WsId.Code != "en").Select(ws => ws.Id)],
            Ordered.Picture => [.. (await api.GetSense(_entryId, _senseId))!.Pictures.Select(p => p.Id)],
            _ => throw new ArgumentOutOfRangeException(nameof(type)),
        };
    }

    private async Task<string[]> Names(Ordered type)
    {
        if (type == Ordered.Component) return [.. (await _fixture.Api.GetEntry(_entryId))!.Components.Select(c => Name(c.ComponentEntryId))];
        return [.. (await Ids(type)).Select(Name)];
    }

    private async Task SetSameOrder(Ordered type, Guid id)
    {
        const double order = 5;
        IChange change = type switch
        {
            Ordered.Sense or Ordered.SenseFromOtherEntry => new SetOrderChange<Sense>(id, order),
            Ordered.ExampleSentence or Ordered.ExampleSentenceFromOtherSense => new SetOrderChange<ExampleSentence>(id, order),
            Ordered.Component => new SetOrderChange<ComplexFormComponent>(id, order),
            Ordered.WritingSystem => new SetOrderChange<WritingSystem>(id, order),
            Ordered.Picture => new ReorderSensePictureChange(id, _senseId, order),
            _ => throw new ArgumentOutOfRangeException(nameof(type)),
        };
        await _fixture.DataModel.AddChange(Guid.NewGuid(), change);
    }
}
