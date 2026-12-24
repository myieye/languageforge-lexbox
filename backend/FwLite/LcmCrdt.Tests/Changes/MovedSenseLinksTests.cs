using LcmCrdt.Changes;
using MiniLcm.SyncHelpers;

namespace LcmCrdt.Tests.Changes;

/// <summary>A sense moves on one device, while the other device edits the links to it</summary>
public class MovedSenseLinksTests : IAsyncLifetime
{
    private TwoDevices _devices = null!;
    private IMiniLcmApi First => _devices.First.Api;
    private IMiniLcmApi Second => _devices.Second.Api;
    private Entry _linked = null!, _oldOwner = null!, _entryA = null!, _entryB = null!;
    private Guid _senseId, _type;

    public async Task InitializeAsync()
    {
        _devices = await TwoDevices.Create();
        _linked = await First.CreateEntry(new() { LexemeForm = { { "en", "linked" } } });
        _oldOwner = await First.CreateEntry(new() { LexemeForm = { { "en", "old owner" } }, Senses = [new Sense { Gloss = { { "en", "s" } } }] });
        _entryA = await First.CreateEntry(new() { LexemeForm = { { "en", "a" } } });
        _entryB = await First.CreateEntry(new() { LexemeForm = { { "en", "b" } } });
        _senseId = _oldOwner.Senses.Single().Id;
        _type = (await First.CreateVariantType(new() { Id = Guid.NewGuid(), Name = new() { { "en", "type" } } })).Id;
        await First.CreateVariant(Variant.FromEntries(_linked, _oldOwner, _senseId));
        await First.CreateComplexFormComponent(ComplexFormComponent.FromEntries(_linked, _oldOwner, _senseId));
        await _devices.Sync();
    }

    public async Task DisposeAsync() => await _devices.DisposeAsync();

    private Task Move(IMiniLcmApi api, Entry to) => api.MoveSense(to.Id, _senseId, new BetweenPosition(null, null), MoveKind.Reparent);
    private async Task<Variant> Link(IMiniLcmApi api) => (await api.GetEntry(_linked.Id))!.VariantOf.Single();

    private Task ShouldBothHaveLinksTo(params Entry[] mains) => _devices.ShouldBothHave(
        async device =>
        {
            var entry = (await device.Api.GetEntry(_linked.Id))!;
            return entry.VariantOf.Select(v => ("variant", v.MainEntryId, v.MainSenseId))
                .Concat(entry.Components.Select(c => ("component", c.ComponentEntryId, c.ComponentSenseId))).ToArray();
        },
        [.. mains.SelectMany(m => new[] { ("variant", m.Id, (Guid?)_senseId), ("component", m.Id, (Guid?)_senseId) })]);

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ALinkEditedMeanwhile_KeepsTheEdit(bool moveFirst)
    {
        if (moveFirst) await Move(First, _entryA);
        var link = await Link(Second);
        await Second.AddVariantType(link, _type);
        await Second.UpdateVariant(link, link with { Comment = new() { { "en", new RichString("edited", "en") } } });
        if (!moveFirst) await Move(First, _entryA);

        await _devices.Sync();

        await ShouldBothHaveLinksTo(_entryA);
        foreach (var api in new[] { First, Second })
        {
            var synced = await Link(api);
            synced.Types.Select(t => t.Id).Should().Equal(_type);
            synced.Comment["en"].GetPlainText().Should().Be("edited");
        }
    }

    [Fact]
    public async Task ASenseMovedOnBothDevices_KeepsOneLinkWhereTheSenseIs()
    {
        await Move(First, _entryA);
        await Move(Second, _entryB);

        await _devices.Sync();

        (await First.GetEntry(_entryB.Id))!.Senses.Should().ContainSingle();
        await ShouldBothHaveLinksTo(_entryB);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ALinkDeletedMeanwhile_StaysDeleted(bool moveFirst)
    {
        if (moveFirst) await Move(First, _entryA);
        await Second.DeleteVariant(await Link(Second));
        await Second.DeleteComplexFormComponent((await Second.GetEntry(_linked.Id))!.Components.Single());
        if (!moveFirst) await Move(First, _entryA);

        await _devices.Sync();

        await ShouldBothHaveLinksTo();
    }

    /// <summary>What a device leaves behind that moved the sense without knowing its links</summary>
    private async Task MoveOnlyTheSense(Entry to)
    {
        await _devices.First.DataModel.AddChange(Guid.NewGuid(), new MoveSenseToEntryChange(_senseId, to.Id, 1));
    }

    [Fact]
    public async Task LinksLeftBehind_AreMovedOnce()
    {
        await MoveOnlyTheSense(_entryA);

        (await _devices.First.Api.MoveLinksToTheirSensesEntry()).Should().Be(2);
        (await _devices.First.Api.MoveLinksToTheirSensesEntry()).Should().Be(0);

        await _devices.Sync();
        await ShouldBothHaveLinksTo(_entryA);
    }

    [Fact]
    public async Task LinksLeftBehind_NextToTheSameLinkWithTheRightEntry_AreDropped()
    {
        await MoveOnlyTheSense(_entryA);
        await First.CreateVariant(Variant.FromEntries(_linked, _entryA, _senseId));
        await First.CreateComplexFormComponent(ComplexFormComponent.FromEntries(_linked, _entryA, _senseId));

        await _devices.First.Api.MoveLinksToTheirSensesEntry();

        await _devices.Sync();
        await ShouldBothHaveLinksTo(_entryA);
        (await _devices.First.Api.MoveLinksToTheirSensesEntry()).Should().Be(0);
    }

    [Fact]
    public async Task ASenseThatMovesIntoTheLinkedEntry_LeavesTheLinksToTheSync()
    {
        await Move(First, _linked);

        (await _devices.First.Api.MoveLinksToTheirSensesEntry()).Should().Be(0);

        await _devices.Sync();
        await ShouldBothHaveLinksTo(_oldOwner);
    }
}
