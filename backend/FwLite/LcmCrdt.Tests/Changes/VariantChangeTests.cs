using LcmCrdt.Changes;
using LcmCrdt.Changes.Entries;
using Microsoft.EntityFrameworkCore;
using MiniLcm.SyncHelpers;
using SIL.Harmony.Changes;
using SystemTextJsonPatch;

namespace LcmCrdt.Tests.Changes;

public class VariantChangeTests(MiniLcmApiFixture fixture) : IClassFixture<MiniLcmApiFixture>
{
    private static async Task<(Guid EntryId, Guid SenseId)> CreateEntry(MiniLcmApiFixture device, string headword)
    {
        var entry = await device.Api.CreateEntry(new()
        {
            LexemeForm = { { "en", headword } },
            Senses = [new Sense { Id = Guid.NewGuid(), Gloss = { { "en", headword } } }]
        });
        return (entry.Id, entry.Senses.Single().Id);
    }

    private static async Task<Guid> CreateType(MiniLcmApiFixture device, string name)
    {
        var id = Guid.NewGuid();
        await Apply(device, new CreateVariantTypeChange(id, new() { { "en", name } }));
        return id;
    }

    private static async Task Apply(MiniLcmApiFixture device, params IChange[] changes)
    {
        foreach (var change in changes) await device.DataModel.AddChange(Guid.NewGuid(), change);
    }

    private Task Apply(params IChange[] changes) => Apply(fixture, changes);

    private static AddVariantChange Link(Guid variantId, Guid mainId, Guid? senseId = null, params Guid[] types) =>
        new(Guid.NewGuid(), variantId, mainId, senseId, [..types.Select(t => new VariantTypeRef { Id = t })]);

    private static AddEntryComponentChange Component(Guid complexFormId, Guid componentId, Guid? senseId = null) =>
        new(Guid.NewGuid(), 1, complexFormId, componentId, senseId);

    private static Task<Variant?> Find(MiniLcmApiFixture device, Guid id) =>
        device.DbContext.Variants.SingleOrDefaultAsync(v => v.Id == id);

    private async Task<Variant> Get(Guid id) => (await Find(fixture, id)).Should().NotBeNull().And.Subject.As<Variant>();

    private static async Task<(Guid, Guid, Guid?)[]> Links(MiniLcmApiFixture device) =>
        [.. (await device.DbContext.Variants.ToArrayAsync()).Select(v => v.Key())];

    private static Func<MiniLcmApiFixture, Task<string[]>> TypesOf(Guid linkId) => async device =>
        [string.Join(',', (await Find(device, linkId))?.Types.Select(t => t.Id) ?? [])];

    [Fact]
    public async Task AddVariant_StoresTheWholeLink()
    {
        var variant = await CreateEntry(fixture, "colour");
        var main = await CreateEntry(fixture, "color");
        var type = await CreateType(fixture, "spelling");
        var change = new AddVariantChange(Guid.NewGuid(), variant.EntryId, main.EntryId, main.SenseId,
            [new VariantTypeRef { Id = type, Order = 3 }], true, new() { { "en", new RichString("British") } });

        await Apply(change);

        (await Get(change.EntityId)).Should().BeEquivalentTo(new Variant
        {
            Id = change.EntityId,
            VariantEntryId = variant.EntryId,
            VariantHeadword = "colour",
            MainEntryId = main.EntryId,
            MainSenseId = main.SenseId,
            MainHeadword = "color",
            Types = [new VariantTypeRef { Id = type, Order = 3 }],
            HideMinorEntry = true,
            Comment = new() { { "en", new RichString("British", "en") } }
        });
    }

    [Fact]
    public async Task AddVariant_SenseOfAnotherEntry_UsesTheSensesEntry()
    {
        var variant = await CreateEntry(fixture, "variant");
        var main = await CreateEntry(fixture, "main");
        var other = await CreateEntry(fixture, "other");
        var link = Link(variant.EntryId, other.EntryId, main.SenseId);

        await Apply(link);

        (await Get(link.EntityId)).MainEntryId.Should().Be(main.EntryId);
    }

    [Fact]
    public async Task AddVariant_WithoutOrders_KeepsTheOrderOfTheList()
    {
        var variant = await CreateEntry(fixture, "variant");
        var main = await CreateEntry(fixture, "main");
        Guid[] types = [await CreateType(fixture, "a"), await CreateType(fixture, "b"), await CreateType(fixture, "c")];
        var link = Link(variant.EntryId, main.EntryId, null, [..types, types[0]]);

        await Apply(link);

        (await Get(link.EntityId)).Types.Select(t => (t.Id, t.Order)).Should().Equal((types[0], 1), (types[1], 2), (types[2], 3));
    }

    [Fact]
    public async Task AddVariant_DropsDeletedTypesButKeepsUnknownOnes()
    {
        var variant = await CreateEntry(fixture, "variant");
        var main = await CreateEntry(fixture, "main");
        var deleted = await CreateType(fixture, "deleted");
        await Apply(new DeleteChange<VariantType>(deleted));
        var (unknown, unknown2) = (Guid.NewGuid(), Guid.NewGuid());
        var link = Link(variant.EntryId, main.EntryId, null, deleted, unknown);

        await Apply(link, new AddVariantTypeChange(link.EntityId, deleted), new AddVariantTypeChange(link.EntityId, unknown2));

        (await Get(link.EntityId)).Types.Select(t => t.Id).Should().Equal(unknown, unknown2);
        await fixture.DataModel.RegenerateSnapshots();
        (await Get(link.EntityId)).Types.Select(t => t.Id).Should().Equal(unknown, unknown2);
    }

    [Fact]
    public async Task ChangeTypes_AddBetweenReorderAndRemove()
    {
        var variant = await CreateEntry(fixture, "variant");
        var main = await CreateEntry(fixture, "main");
        var (a, b, c) = (await CreateType(fixture, "a"), await CreateType(fixture, "b"), await CreateType(fixture, "c"));
        var link = Link(variant.EntryId, main.EntryId, null, a, b);
        await Apply(link);

        await Apply(new AddVariantTypeChange(link.EntityId, c, new BetweenPosition(a, b)), new AddVariantTypeChange(link.EntityId, c));
        (await Get(link.EntityId)).Types.Select(t => t.Id).Should().Equal(a, c, b);

        await Apply(new ReorderVariantTypeChange(link.EntityId, a, 5));
        (await Get(link.EntityId)).Types.Select(t => t.Id).Should().Equal(c, b, a);

        await Apply(new RemoveVariantTypeChange(link.EntityId, b), new ReorderVariantTypeChange(link.EntityId, b, 9));
        (await Get(link.EntityId)).Types.Select(t => t.Id).Should().Equal(c, a);
    }

    [Fact]
    public async Task CreateVariantType_AgainDoesNothing_AndRevivesADeletedOne()
    {
        var type = await CreateType(fixture, "first");
        await Apply(new CreateVariantTypeChange(type, new() { { "en", "second" } }));
        (await fixture.DbContext.VariantTypes.SingleAsync(t => t.Id == type)).Name["en"].Should().Be("first");

        await Apply(new DeleteChange<VariantType>(type));
        (await fixture.DbContext.VariantTypes.AnyAsync(t => t.Id == type)).Should().BeFalse();
        await Apply(new CreateVariantTypeChange(type, new() { { "en", "third" } }));
        (await fixture.DbContext.VariantTypes.SingleAsync(t => t.Id == type)).Name["en"].Should().Be("third");
    }

    [Theory]
    [InlineData("main entry")]
    [InlineData("variant entry")]
    [InlineData("sense")]
    [InlineData("other sense")]
    public async Task DeletingAnEnd_DeletesOnlyTheLinksToIt(string deleted)
    {
        var variant = await CreateEntry(fixture, "variant");
        var main = await CreateEntry(fixture, "main");
        var otherSense = await fixture.Api.CreateSense(main.EntryId, new Sense { Id = Guid.NewGuid(), Gloss = { { "en", "other" } } });
        var toEntry = Link(variant.EntryId, main.EntryId);
        var toSense = Link(variant.EntryId, main.EntryId, main.SenseId);
        await Apply(toEntry, toSense);

        await Apply(deleted switch
        {
            "main entry" => new DeleteChange<Entry>(main.EntryId),
            "variant entry" => new DeleteChange<Entry>(variant.EntryId),
            "sense" => new DeleteChange<Sense>(main.SenseId),
            _ => new DeleteChange<Sense>(otherSense.Id)
        });

        (await Find(fixture, toEntry.EntityId) is not null).Should().Be(deleted is "sense" or "other sense");
        (await Find(fixture, toSense.EntityId) is not null).Should().Be(deleted is "other sense");
        (await fixture.Api.GetEntry(variant.EntryId) is not null).Should().Be(deleted is not "variant entry");
        (await fixture.Api.GetEntry(main.EntryId) is not null).Should().Be(deleted is not "main entry");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ALinkToTheEntryItself_IsDropped(bool toSense)
    {
        var entry = await CreateEntry(fixture, "entry");
        var link = Link(entry.EntryId, entry.EntryId, toSense ? entry.SenseId : null);

        await Apply(link);

        (await Find(fixture, link.EntityId)).Should().BeNull();
    }

    // Each pair of flags says whether the first and second link are variants, otherwise components
    [Theory]
    [InlineData(true, true, true)]
    [InlineData(true, false, true)]
    [InlineData(false, true, true)]
    [InlineData(true, true, false)]
    [InlineData(false, false, true)]
    public async Task ALoopOfEntries_DropsTheLinkThatClosesIt(params bool[] isVariant)
    {
        var (a, b, c) = (await CreateEntry(fixture, "a"), await CreateEntry(fixture, "b"), await CreateEntry(fixture, "c"));

        var links = await AddLinks(isVariant, (a.EntryId, b.EntryId, null), (b.EntryId, c.EntryId, null), (c.EntryId, a.EntryId, null));

        (await Exist(links)).Should().Equal(true, true, false);
    }

    [Theory]
    [InlineData(true, true, true)]
    [InlineData(true, false, true)]
    [InlineData(false, true, false)]
    public async Task ALoopThroughASense_KeepsAllLinks(params bool[] isVariant)
    {
        var (a, b, c) = (await CreateEntry(fixture, "a"), await CreateEntry(fixture, "b"), await CreateEntry(fixture, "c"));

        var links = await AddLinks(isVariant, (a.EntryId, b.EntryId, b.SenseId), (b.EntryId, c.EntryId, null), (c.EntryId, a.EntryId, null));

        (await Exist(links)).Should().Equal(true, true, true);
    }

    [Fact]
    public async Task AVariantAndAComponentWithTheSameEnds_BothLive()
    {
        var (a, b) = (await CreateEntry(fixture, "a"), await CreateEntry(fixture, "b"));

        var links = await AddLinks([true, false], (a.EntryId, b.EntryId, null), (a.EntryId, b.EntryId, null));

        (await Exist(links)).Should().Equal(true, true);
    }

    private async Task<Guid[]> AddLinks(bool[] isVariant, params (Guid From, Guid To, Guid? Sense)[] ends)
    {
        IChange[] links = [..ends.Select((l, i) => isVariant[i] ? (IChange)Link(l.From, l.To, l.Sense) : Component(l.From, l.To, l.Sense))];
        await Apply(links);
        return [..links.Select(l => l.EntityId)];
    }

    private async Task<bool[]> Exist(Guid[] links)
    {
        var existing = await fixture.DbContext.Variants.Select(v => v.Id).Concat(fixture.DbContext.ComplexFormComponents.Select(c => c.Id)).ToArrayAsync();
        return [..links.Select(l => existing.Contains(l))];
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task TheSameLinkAddedOnTwoDevices_KeepsTheEarlierOneWithItsTypes(bool firstDeviceSyncsFirst)
    {
        await using var devices = await TwoDevices.Create();
        var (variant, main) = (await CreateEntry(devices.First, "variant"), await CreateEntry(devices.First, "main"));
        var (type1, type2) = (await CreateType(devices.First, "1"), await CreateType(devices.First, "2"));
        await devices.Sync();
        var earlier = Link(variant.EntryId, main.EntryId, null, type1);
        var later = Link(variant.EntryId, main.EntryId, null, type2);

        await Apply(devices.First, earlier);
        await Apply(devices.Second, later);
        await devices.Sync(firstDeviceSyncsFirst);

        await devices.ShouldBothHave(Links, (variant.EntryId, main.EntryId, null));
        await devices.ShouldBothHave(TypesOf(earlier.EntityId), $"{type1}");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task TypesAddedOnTwoDevices_BothStay(bool firstDeviceSyncsFirst)
    {
        await using var devices = await TwoDevices.Create();
        var (link, types) = await LinkWithTypes(devices, 1);
        var (type1, type2) = (await CreateType(devices.First, "1"), await CreateType(devices.First, "2"));
        await devices.Sync();

        await Apply(devices.First, new AddVariantTypeChange(link, type1, new BetweenPosition(null, types[0])));
        await Apply(devices.Second, new AddVariantTypeChange(link, type2, new BetweenPosition(types[0], null)));
        await devices.Sync(firstDeviceSyncsFirst);

        await devices.ShouldBothHave(TypesOf(link), $"{type1},{types[0]},{type2}");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task TypesReorderedOnTwoDevices_EndInTheSameOrder(bool firstDeviceSyncsFirst)
    {
        await using var devices = await TwoDevices.Create();
        var (link, types) = await LinkWithTypes(devices, 3);

        await Apply(devices.First, new ReorderVariantTypeChange(link, types[2], 0));
        await Apply(devices.Second, new ReorderVariantTypeChange(link, types[1], 0));
        await devices.Sync(firstDeviceSyncsFirst);

        var sameOrder = new[] { types[1], types[2] }.Order();
        await devices.ShouldBothHave(TypesOf(link), $"{string.Join(',', sameOrder)},{types[0]}");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ATypeRemovedOnOneDeviceAndReorderedOnTheOther_IsRemoved(bool removeFirst)
    {
        await using var devices = await TwoDevices.Create();
        var (link, types) = await LinkWithTypes(devices, 2);
        IChange remove = new RemoveVariantTypeChange(link, types[1]);
        IChange reorder = new ReorderVariantTypeChange(link, types[1], 0);

        await Apply(devices.First, removeFirst ? remove : reorder);
        await Apply(devices.Second, removeFirst ? reorder : remove);
        await devices.Sync();

        await devices.ShouldBothHave(TypesOf(link), $"{types[0]}");
    }

    [Theory]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(false, false)]
    public async Task ATypeDeletedOnOneDeviceAndUsedOnTheOther_IsGoneFromAllLinks(bool deleteFirst, bool firstDeviceSyncsFirst)
    {
        await using var devices = await TwoDevices.Create();
        var (link, types) = await LinkWithTypes(devices, 2);
        var (variant, main) = (await CreateEntry(devices.First, "variant 2"), await CreateEntry(devices.First, "main 2"));
        var type = await CreateType(devices.First, "deleted");
        await devices.Sync();
        IChange[] delete = [new DeleteChange<VariantType>(type), new DeleteChange<VariantType>(types[0])];
        var newLink = Link(variant.EntryId, main.EntryId, null, type, types[1]);
        IChange[] use = [new AddVariantTypeChange(link, type), newLink];

        await Apply(devices.First, deleteFirst ? delete : use);
        await Apply(devices.Second, deleteFirst ? use : delete);
        await devices.Sync(firstDeviceSyncsFirst);

        await devices.ShouldBothHave(TypesOf(link), $"{types[1]}");
        await devices.ShouldBothHave(TypesOf(newLink.EntityId), $"{types[1]}");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ALinkDeletedOnOneDeviceAndEditedOnTheOther_IsDeleted(bool deleteFirst)
    {
        await using var devices = await TwoDevices.Create();
        var (link, types) = await LinkWithTypes(devices, 1);
        IChange[] delete = [new DeleteChange<Variant>(link)];
        IChange[] edit =
        [
            new JsonPatchChange<Variant>(link, new JsonPatchDocument<Variant>().Replace(v => v.HideMinorEntry, true)),
            new RemoveVariantTypeChange(link, types[0])
        ];

        await Apply(devices.First, deleteFirst ? delete : edit);
        await Apply(devices.Second, deleteFirst ? edit : delete);
        await devices.Sync();

        await devices.ShouldBothHave(Links);
    }

    [Theory]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(false, false)]
    public async Task AMainEntryDeletedOnOneDeviceAndLinkedOnTheOther_LeavesNoLink(bool deleteFirst, bool toSense)
    {
        await using var devices = await TwoDevices.Create();
        var (variant, main) = (await CreateEntry(devices.First, "variant"), await CreateEntry(devices.First, "main"));
        await devices.Sync();
        IChange delete = toSense ? new DeleteChange<Sense>(main.SenseId) : new DeleteChange<Entry>(main.EntryId);
        IChange link = Link(variant.EntryId, main.EntryId, toSense ? main.SenseId : null);

        await Apply(devices.First, deleteFirst ? delete : link);
        await Apply(devices.Second, deleteFirst ? link : delete);
        await devices.Sync();

        await devices.ShouldBothHave(Links);
        (await devices.Second.Api.GetEntry(variant.EntryId)).Should().NotBeNull();
    }

    [Theory]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(false, false)]
    public async Task ALoopClosedByTwoDevices_KeepsTheEarlierLink(bool variantFirst, bool firstDeviceSyncsFirst)
    {
        await using var devices = await TwoDevices.Create();
        var (a, b) = (await CreateEntry(devices.First, "a"), await CreateEntry(devices.First, "b"));
        await devices.Sync();
        IChange variant = Link(a.EntryId, b.EntryId);
        IChange component = Component(b.EntryId, a.EntryId);

        await Apply(devices.First, variantFirst ? variant : component);
        await Apply(devices.Second, variantFirst ? component : variant);
        await devices.Sync(firstDeviceSyncsFirst);

        await devices.ShouldBothHave(Links, variantFirst ? [(a.EntryId, b.EntryId, null)] : []);
        await devices.ShouldBothHave(d => d.DbContext.ComplexFormComponents.Select(c => c.Id).ToArrayAsync(),
            variantFirst ? [] : [component.EntityId]);
    }

    [Fact]
    public async Task ASenseMovedInAnEarlierCommitThatArrivesLater_DecidesTheLinksEntry()
    {
        await using var devices = await TwoDevices.Create();
        var variant = await CreateEntry(devices.First, "variant");
        var (from, to) = (await CreateEntry(devices.First, "from"), await CreateEntry(devices.First, "to"));
        await devices.Sync();

        await Apply(devices.Second, new MoveSenseToEntryChange(from.SenseId, to.EntryId, 2));
        await Apply(devices.First, Link(variant.EntryId, from.EntryId, from.SenseId));
        await devices.Sync();

        await devices.ShouldBothHave(Links, (variant.EntryId, to.EntryId, from.SenseId));
    }

    /// <summary>Random edits in random order: both devices end the same, and the same as a full replay</summary>
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public async Task RandomEditsOnTwoDevices_GiveTheSameLinks(int seed)
    {
        var random = new Random(seed);
        await using var devices = await TwoDevices.Create();
        List<Guid> entries = [], senses = [], types = [], links = [], components = [];
        for (var i = 0; i < 5; i++)
        {
            var (entryId, senseId) = await CreateEntry(devices.First, $"entry {i}");
            entries.Add(entryId);
            senses.Add(senseId);
            types.Add(await CreateType(devices.First, $"type {i}"));
        }
        await devices.Sync();

        T Pick<T>(List<T> items) => items[random.Next(items.Count)];
        Guid? MaybeSense() => random.Next(3) == 0 ? Pick(senses) : null;
        IChange RandomEdit()
        {
            var kind = links.Count == 0 ? random.Next(6) : random.Next(24);
            return kind switch
            {
                < 6 => Link(Pick(entries), Pick(entries), MaybeSense(), [Pick(types), Pick(types)]),
                < 9 => Component(Pick(entries), Pick(entries), MaybeSense()),
                < 13 => new AddVariantTypeChange(Pick(links), Pick(types), new BetweenPosition(Pick(types), Pick(types))),
                < 16 => new ReorderVariantTypeChange(Pick(links), Pick(types), random.Next(4)),
                < 18 => new RemoveVariantTypeChange(Pick(links), Pick(types)),
                18 => new MoveSenseToEntryChange(Pick(senses), Pick(entries), random.Next(4)),
                19 => new DeleteChange<Variant>(Pick(links)),
                20 => new DeleteChange<VariantType>(Pick(types)),
                21 => new CreateVariantTypeChange(Pick(types), new() { { "en", "again" } }),
                22 => new JsonPatchChange<Variant>(Pick(links), new JsonPatchDocument<Variant>().Replace(v => v.HideMinorEntry, random.Next(2) == 0)),
                _ => random.Next(4) == 0 ? new DeleteChange<Sense>(Pick(senses)) : new DeleteChange<ComplexFormComponent>(components.Count == 0 ? Guid.Empty : Pick(components))
            };
        }

        for (var round = 0; round < 8; round++)
        {
            List<IChange> added = [];
            for (var i = 0; i < 10; i++)
            {
                var edit = RandomEdit();
                if (edit is DeleteChange<ComplexFormComponent> && edit.EntityId == Guid.Empty) continue;
                await Apply(random.Next(2) == 0 ? devices.First : devices.Second, edit);
                added.Add(edit);
            }
            await devices.Sync(random.Next(2) == 0);
            // a device only edits links it has seen
            links.AddRange(added.OfType<AddVariantChange>().Select(c => c.EntityId));
            components.AddRange(added.OfType<AddEntryComponentChange>().Select(c => c.EntityId));

            var expected = await State(devices.First);
            (await State(devices.Second)).Should().Equal(expected);
        }

        var final = await State(devices.First);
        final.Should().NotBeEmpty();
        await devices.First.DataModel.RegenerateSnapshots();
        (await State(devices.First)).Should().Equal(final);
    }

    private static async Task<string[]> State(MiniLcmApiFixture device)
    {
        var variants = await device.DbContext.Variants.ToArrayAsync();
        var components = await device.DbContext.ComplexFormComponents.ToArrayAsync();
        return
        [
            ..variants.Select(v => $"{v.Id} {v} {v.HideMinorEntry} {string.Join(',', v.Types.Select(t => t.Order))}").Order(),
            ..components.Select(c => $"{c.Id} {c}").Order(),
        ];
    }

    private static async Task<(Guid LinkId, Guid[] Types)> LinkWithTypes(TwoDevices devices, int count)
    {
        var (variant, main) = (await CreateEntry(devices.First, "variant"), await CreateEntry(devices.First, "main"));
        var types = new Guid[count];
        for (var i = 0; i < count; i++) types[i] = await CreateType(devices.First, $"type {i}");
        var link = Link(variant.EntryId, main.EntryId, null, types);
        await Apply(devices.First, link);
        await devices.Sync();
        return (link.EntityId, types);
    }

    /// <summary>
    /// A link keeps the entry its sense had when it was added, so after a move someone may replace it by hand. If an older move
    /// of the sense arrives later, the replaced link names the right entry from the start.
    /// Known limit: a new link that was added before the old one was deleted is then a duplicate, so both are gone.
    /// A sync and an entry update always delete first.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ReplacingALinkWithTheWrongEntry_IsOnlySafeWhenTheOldOneIsDeletedFirst(bool deleteFirst)
    {
        await using var devices = await TwoDevices.Create();
        var variant = await CreateEntry(devices.First, "variant");
        var oldOwner = await CreateEntry(devices.First, "old owner");
        var newOwner = await CreateEntry(devices.First, "new owner");
        await devices.Sync();
        await devices.Second.Api.MoveSense(newOwner.EntryId, oldOwner.SenseId, new BetweenPosition(null, null), MoveKind.Reparent);

        var wrong = Link(variant.EntryId, oldOwner.EntryId, oldOwner.SenseId);
        var right = Link(variant.EntryId, newOwner.EntryId, oldOwner.SenseId);
        await Apply(devices.First, wrong);
        // from a device that didn't know the link, so it doesn't take it along
        await Apply(devices.First, new MoveSenseToEntryChange(oldOwner.SenseId, newOwner.EntryId, 1));
        IChange[] repair = [right, new DeleteChange<Variant>(wrong.EntityId)];
        await Apply(devices.First, deleteFirst ? [..repair.Reverse()] : repair);
        (Guid, Guid, Guid?) link = (variant.EntryId, newOwner.EntryId, oldOwner.SenseId);
        (await Links(devices.First)).Should().Equal(link);

        await devices.Sync();

        await devices.ShouldBothHave(Links, deleteFirst ? [link] : []);
    }
}
