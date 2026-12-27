using MiniLcm.SyncHelpers;

namespace LcmCrdt.Tests;

public class OrderPickerTests : IAsyncLifetime
{
    private readonly MiniLcmApiFixture _fixture = new();
    private readonly Guid _entryId = Guid.NewGuid();

    public async Task InitializeAsync()
    {
        await _fixture.InitializeAsync();
        // A parent entry must exist to satisfy Sense.EntryId when we seed senses directly.
        await _fixture.Api.CreateEntry(new Entry { Id = _entryId, LexemeForm = { ["en"] = "test" } });
    }

    public Task DisposeAsync() => _fixture.DisposeAsync();

    public enum Variant
    {
        // OrderPicker.PickOrder — picks while a change is replayed, so its results may never change
        Replay,
        // OrderPicker.Place — against real SQLite
        Place
    }

    // Sentinel for a between reference whose id is not present among the siblings
    // (i.e. the referenced item was deleted by another user in the meantime).
    private const int Missing = -1;

    // Offset by 1 so index 0 does not map to Guid.Empty (which EF will not round-trip as a key).
    private static Guid ItemId(int index) => Guid.Parse($"00000000-0000-0000-0000-{index + 1:D12}");
    private static readonly Guid MissingId = Guid.Parse("ffffffff-ffff-ffff-ffff-ffffffffffff");
    private static readonly Guid NewItemId = Guid.Parse("eeeeeeee-eeee-eeee-eeee-eeeeeeeeeeee");

    private static Guid? Ref(int? r) => r switch
    {
        null => null,
        Missing => MissingId,
        _ => ItemId(r.Value)
    };

    // Builds a between position from sibling indices. Missing means the referenced item is
    // not among the siblings (deleted by another user); null means that end is unspecified.
    private static BetweenPosition Between(int? previous = null, int? next = null) =>
        new(Ref(previous), Ref(next));

    public record OrderScenario(string Name, double[] ExistingOrders, BetweenPosition? Between, double Expected, double? ExpectedPlace = null)
    {
        public override string ToString() => Name;
    }

    private static IEnumerable<OrderScenario> AllScenarios()
    {
        // 1. No siblings, no between → first order is 1 (0 + 1)
        yield return new("empty, no between", [], null, 1);
        // 2. between is null → append after max (async optimized MaxAsync path)
        yield return new("no between → append", [1, 2, 3], null, 4);
        // 3. between {null,null} → append after max (async ToListAsync path, distinct from #2)
        yield return new("between {null,null} → append", [1, 2, 3], Between(), 4);
        // 4. previous only → just after previous (Place: put last)
        yield return new("previous only", [10, 20], Between(previous: 0), 11, ExpectedPlace: 21);
        // 5. next only → just before next (Place: put first)
        yield return new("next only", [10, 20], Between(next: 1), 19, ExpectedPlace: 9);
        // 6. previous < next → midpoint
        yield return new("previous < next → midpoint", [10, 20], Between(previous: 0, next: 1), 15);
        // 7. previous > next (shifted past each other) → revert to previous + 1
        yield return new("inverted previous > next", [20, 10], Between(previous: 0, next: 1), 21);
        // 8. previous == next order (distinct items, equal order) → previous + 1 (not strictly <)
        yield return new("equal orders", [10, 10], Between(previous: 0, next: 1), 11, ExpectedPlace: 10.25);
        // 9. deleted references
        yield return new("both refs deleted → append", [1, 2, 3], Between(previous: Missing, next: Missing), 4);
        yield return new("previous deleted, next present", [10, 20], Between(previous: Missing, next: 1), 19, ExpectedPlace: 15);
        yield return new("next deleted, previous present", [10, 20], Between(previous: 0, next: Missing), 11, ExpectedPlace: 15);
        // 10. siblings supplied out of Order sequence → result unaffected by list ordering
        yield return new("unordered siblings → midpoint", [30, 10, 20], Between(previous: 1, next: 2), 15);
    }

    public static IEnumerable<object[]> Scenarios()
    {
        foreach (var scenario in AllScenarios())
        {
            yield return [Variant.Replay, scenario];
            yield return [Variant.Place, scenario];
        }
    }

    [Theory]
    [MemberData(nameof(Scenarios))]
    public async Task PickOrder_MatchesExpected(Variant variant, OrderScenario scenario)
    {
        var result = variant switch
        {
            Variant.Replay => OrderPicker.PickOrder(BuildList(scenario.ExistingOrders), scenario.Between),
            Variant.Place => (await OrderPicker.Place(await SeedAndQuery(scenario.ExistingOrders), NewItemId, scenario.Between)).Order,
            _ => throw new ArgumentOutOfRangeException(nameof(variant))
        };

        result.Should().Be(variant == Variant.Place ? scenario.ExpectedPlace ?? scenario.Expected : scenario.Expected);
    }

    public static TheoryData<string, double[], int?, int?, double> TakenOrders() => new()
    {
        // the first one is the previous, or without one the next sibling
        { "next is gone, previous + 1 is taken", [1, 2, 3], 0, Missing, 1.5 },
        { "next is gone, previous + 1 is taken, another sibling is nearer", [1, 2, 1.5], 0, Missing, 1.25 },
        { "previous is gone, next - 1 is taken", [3, 2, 1], Missing, 0, 2.5 },
        { "put last, previous + 1 is taken", [1, 2, 3], 0, null, 4 },
        { "put last, previous + 1 is taken by the last sibling", [1, 2], 0, null, 3 },
        { "next was moved above previous, previous + 1 is taken", [3, 1, 4], 0, 1, 3.5 },
        { "put first, next - 1 is taken", [3, 2, 1], null, 0, 0 },
        { "put first, next - 1 is taken by the first sibling", [2, 1], null, 0, 0 },
        { "put last, previous + 1 is free, but not the end", [1, 3, 1.5], 0, null, 4 },
        { "put first, next - 1 is free, but not the start", [3, 1, 2.5], null, 0, 0 },
        { "the middle is taken", [1, 3, 2], 0, 1, 1.5 },
    };

    [Theory]
    [MemberData(nameof(TakenOrders))]
    public async Task Place_NeverPicksTheOrderOfASibling(string name, double[] orders, int? previous, int? next, double expected)
    {
        var siblings = await SeedAndQuery(orders);

        var placement = await OrderPicker.Place(siblings, NewItemId, Between(previous, next));

        placement.Moved.Should().BeEmpty(name);
        orders.Should().NotContain(placement.Order, name);
        placement.Order.Should().Be(expected, name);
    }

    [Theory]
    [InlineData(Variant.Replay)]
    [InlineData(Variant.Place)]
    public async Task RepeatedInsertionIntoSameGap_StaysBetweenNeighborsAndDistinct(Variant variant)
    {
        // Two fixed neighbors at orders 0 and 1. We repeatedly insert between the lower
        // neighbor and the most-recently-inserted item, which is what happens when a user
        // keeps dropping items into the same spot — the gap halves each time.
        var lowerId = ItemId(0);
        var items = new List<Sense>
        {
            new() { Id = lowerId, EntryId = _entryId, Order = 0 },
            new() { Id = ItemId(1), EntryId = _entryId, Order = 1 },
        };
        if (variant == Variant.Place)
        {
            _fixture.DbContext.AddRange(items);
            await _fixture.DbContext.SaveChangesAsync();
        }

        var results = new List<double>();
        var upperId = ItemId(1);
        const int insertions = 18;
        for (var i = 2; i < 2 + insertions; i++)
        {
            var between = new BetweenPosition(lowerId, upperId);
            var order = variant switch
            {
                Variant.Replay => OrderPicker.PickOrder(items, between),
                Variant.Place => (await OrderPicker.Place(
                    _fixture.DbContext.Senses.Where(s => s.EntryId == _entryId), NewItemId, between)).Order,
                _ => throw new ArgumentOutOfRangeException(nameof(variant))
            };
            results.Add(order);

            var newId = ItemId(i);
            var sense = new Sense { Id = newId, EntryId = _entryId, Order = order };
            if (variant == Variant.Place)
            {
                _fixture.DbContext.Add(sense);
                await _fixture.DbContext.SaveChangesAsync();
            }
            else
            {
                items.Add(sense);
            }
            upperId = newId;
        }

        results.Should().OnlyContain(o => o > 0 && o < 1, "every insertion lands strictly between the two neighbors");
        results.Should().BeInDescendingOrder("each insertion bisects the shrinking gap above the lower neighbor");
        results.Distinct().Should().HaveCount(results.Count, "no two insertions collapse to the same order");
    }

    [Theory]
    // orders of the siblings, previous, next, then the siblings' orders after making room, with the new item's in brackets
    [InlineData("1,2,2,3", 1, 2, "1,2,[2.125],2.25,3")]
    [InlineData("1,2,2", 1, 2, "1,2,[2.25],2.5")]
    [InlineData("1,2,2,2", 1, 2, "1,2,[2.1667],2.3333,2.6667")]
    [InlineData("1,2,2,2", 2, 3, "1,2,2.3333,[2.5],2.6667")]
    [InlineData("1,1,5", 0, 1, "1,[1.25],1.5,5")] // below 2, which is where another device puts an item after them
    [InlineData("2,2", null, 0, "[1],2,2")]
    [InlineData("1,2,3", 0, 2, "1,[1.5],2,3")] // someone else added the middle one
    [InlineData("1,2,3", 0, null, "1,2,3,[4]")] // put last, and someone else added two
    [InlineData("1,1.0000000000000002,2", 0, 1, "1,[1.125],1.25,2")] // no number in between
    public void Place_MakesRoom(string siblings, int? previous, int? next, string expected)
    {
        var pictures = siblings.Split(',').Select((order, i) => new Picture { Id = ItemId(i), Order = double.Parse(order) }).ToList();

        Place(pictures, NewItemId, Between(previous, next));

        string.Join(",", pictures.Select(p => p.Id == NewItemId ? $"[{Math.Round(p.Order, 4)}]" : $"{Math.Round(p.Order, 4)}"))
            .Should().Be(expected);
    }

    [Theory]
    [InlineData(1, 0, 2)]
    [InlineData(2, 1, null)]
    [InlineData(0, null, 1)]
    [InlineData(2, null, null)]
    public void Place_WhereTheItemAlreadyIs_KeepsItsOrder(int item, int? previous, int? next)
    {
        var pictures = Enumerable.Range(0, 3).Select(i => new Picture { Id = ItemId(i), Order = i + 1 }).ToList();

        var placement = OrderPicker.Place(pictures, ItemId(item), Between(previous, next));

        placement.Order.Should().Be(item + 1);
        placement.Moved.Should().BeEmpty();
    }

    [Fact]
    public void Place_InTheSameGapForever_NeverSharesAnOrder()
    {
        var pictures = new List<Picture> { new() { Id = ItemId(0), Order = 1 }, new() { Id = ItemId(1), Order = 2 } };
        List<Guid> expected = [ItemId(0), ItemId(1)];
        var moved = 0;
        for (var i = 2; i < 300; i++)
        {
            moved += Place(pictures, ItemId(i), new BetweenPosition(expected[0], expected[1]));
            expected.Insert(1, ItemId(i));
        }

        pictures.Select(p => p.Id).Should().Equal(expected);
        pictures.Select(p => p.Order).Should().OnlyHaveUniqueItems();
        moved.Should().BeLessThan(2000, "making room leaves enough of it for the next items");
    }

    private static int Place(List<Picture> pictures, Guid id, BetweenPosition between)
    {
        var placement = OrderPicker.Place(pictures, id, between);
        foreach (var (movedId, order) in placement.Moved) pictures.Single(p => p.Id == movedId).Order = order;
        pictures.Add(new Picture { Id = id, Order = placement.Order });
        pictures.Sort(Picture.ComparePictures);
        return placement.Moved.Length;
    }

    private static List<Sense> BuildList(double[] orders) =>
        orders.Select((order, index) => new Sense { Id = ItemId(index), Order = order }).ToList();

    private async Task<IQueryable<Sense>> SeedAndQuery(double[] orders)
    {
        for (var index = 0; index < orders.Length; index++)
        {
            _fixture.DbContext.Add(new Sense { Id = ItemId(index), EntryId = _entryId, Order = orders[index] });
        }
        await _fixture.DbContext.SaveChangesAsync();
        return _fixture.DbContext.Senses.Where(s => s.EntryId == _entryId);
    }
}
