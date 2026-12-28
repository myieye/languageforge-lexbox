using LcmCrdt.Changes;
using LcmCrdt.Changes.Entries;
using LcmCrdt.Tests.Utils;
using MiniLcm.SyncHelpers;
using SIL.Harmony;
using SIL.Harmony.Changes;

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
            return entry.VariantOf.Select(v => ($"variant of {v.MainHeadword}", v.MainEntryId, v.MainSenseId))
                .Concat(entry.Components.Select(c => ($"component {c.ComponentHeadword}", c.ComponentEntryId, c.ComponentSenseId))).ToArray();
        },
        [.. mains.SelectMany(m => new[] { ($"variant of {m.Headword()}", m.Id, (Guid?)_senseId), ($"component {m.Headword()}", m.Id, (Guid?)_senseId) })]);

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

    /// <summary>A sync, or a screen that was opened before the move, still names the old entry</summary>
    [Fact]
    public async Task LinksNamedByTheirOldEntry_AreEditedAndDeleted()
    {
        var variant = await Link(First);
        var component = (await First.GetEntry(_linked.Id))!.Components.Single();
        await Move(First, _entryA);

        await First.AddVariantType(variant, _type);
        (await Link(First)).Types.Should().ContainSingle();
        await First.DeleteVariant(variant);
        await First.DeleteComplexFormComponent(component);

        await _devices.Sync();
        await ShouldBothHaveLinksTo();
    }

    [Fact]
    public async Task ComponentsPlacedNextToAnOldEntry_GoToTheirPlace()
    {
        // As FieldWorks names it: with the old entry and without an id
        var moved = ComplexFormComponent.FromEntries(_linked, _oldOwner, _senseId) with { Id = default };
        var last = await First.CreateComplexFormComponent(ComplexFormComponent.FromEntries(_linked, _entryB));
        await Move(First, _entryA);

        var added = await First.CreateComplexFormComponent(ComplexFormComponent.FromEntries(_linked, _oldOwner),
            new BetweenPosition<ComplexFormComponent>(moved, last));
        (await Order()).Should().Equal(_entryA.Id, _oldOwner.Id, _entryB.Id);

        await First.MoveComplexFormComponent(last, new BetweenPosition<ComplexFormComponent>(moved, added));
        (await Order()).Should().Equal(_entryA.Id, _entryB.Id, _oldOwner.Id);

        await First.MoveComplexFormComponent(moved, new BetweenPosition<ComplexFormComponent>(added, null));
        (await Order()).Should().Equal(_entryB.Id, _oldOwner.Id, _entryA.Id);

        async Task<Guid[]> Order() => [.. (await First.GetEntry(_linked.Id))!.Components.Select(c => c.ComponentEntryId)];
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

        (await _devices.First.Api.MoveLinksToTheirSensesEntry()).Should().Be(1, "a variant link needs no move");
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
        await _devices.ShouldBothHave(async d => (await d.Api.GetEntry(_linked.Id))!.Components.Select(c => c.ComponentEntryId).ToArray(), _oldOwner.Id);
        await _devices.ShouldBothHave(async d => (await d.Api.GetEntry(_linked.Id))!.VariantOf.ToArray());
    }

    /// <summary>
    /// An app or FwHeadless from before component links could move replaces a link whose sense moved, by adding one and deleting the old one.
    /// The only order that loses the link is a new app moving it before that, so FwHeadless has to be updated before the apps.
    /// </summary>
    [Theory]
    [InlineData("move, add, delete", false)]
    [InlineData("move, delete, add", true)]
    [InlineData("add, move, delete", true)]
    [InlineData("add, delete, move", true)]
    [InlineData("delete, move, add", true)]
    [InlineData("delete, add, move", true)]
    public async Task AComponentThatAnOldAppReplaces_IsLostOnlyWhenItMovedBefore(string order, bool survives)
    {
        const int newVersion = LcmCrdtKernel.ComponentLinksModelVersion;
        var component = (await First.GetEntry(_linked.Id))!.Components.Single();
        var time = DateTimeOffset.UtcNow;
        await _devices.First.DataModel.AddChange(Guid.NewGuid(), new MoveSenseToEntryChange(_senseId, _entryA.Id, 1));
        await _devices.Sync();
        var commits = order.Split(", ").Select((name, i) => name switch
        {
            "move" => Commit(i, newVersion, new MoveComponentWithSenseChange(component.Id)),
            "add" => Commit(i, newVersion - 1, new AddEntryComponentChange(Guid.NewGuid(), 1, _linked.Id, _entryA.Id, _senseId)),
            _ => Commit(i, newVersion - 1, new DeleteChange<ComplexFormComponent>(component.Id)),
        }).ToArray();

        foreach (var commit in commits) await Receive(_devices.First, commit);
        var copies = (await _devices.First.DataModel.GetChanges(await _devices.Second.DataModel.GetSyncState())).MissingFromClient;
        foreach (var commit in copies.OrderByDescending(c => c.HybridDateTime.DateTime)) await Receive(_devices.Second, commit);

        await _devices.ShouldBothHave(async device => (await device.Api.GetEntry(_linked.Id))!.Components.Select(c => c.ComponentEntryId).ToArray(),
            survives ? [_entryA.Id] : []);

        Commit Commit(int minute, int modelVersion, IChange change)
        {
            var commit = SyncedCommit.Create(time.AddMinutes(minute + 1), change);
            commit.ChangeEntities.Single().AuthoredModelVersion = modelVersion;
            return commit;
        }

        static Task Receive(MiniLcmApiFixture device, Commit commit) => ((ISyncable)device.DataModel).AddRangeFromSync([commit]);
    }
}
