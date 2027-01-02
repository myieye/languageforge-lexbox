using System.Text.Json;
using LcmCrdt.Changes;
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
        // OrderPicker.PickOrder(List<T>, ...) — synchronous, in-memory
        List,
        // OrderPicker.PickOrder(IQueryable<T>, ...) — async, against real SQLite
        Async
    }

    // Sentinel for a between reference whose id is not present among the siblings
    // (i.e. the referenced item was deleted by another user in the meantime).
    private const int Missing = -1;

    // Offset by 1 so index 0 does not map to Guid.Empty (which EF will not round-trip as a key).
    private static Guid ItemId(int index) => Guid.Parse($"00000000-0000-0000-0000-{index + 1:D12}");
    private static readonly Guid MissingId = Guid.Parse("ffffffff-ffff-ffff-ffff-ffffffffffff");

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

    public record OrderScenario(string Name, double[] ExistingOrders, BetweenPosition? Between, double Expected)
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
        // 4. previous only → just after previous
        yield return new("previous only", [10, 20], Between(previous: 0), 11);
        // 5. next only → just before next
        yield return new("next only", [10, 20], Between(next: 1), 19);
        // 6. previous < next → midpoint
        yield return new("previous < next → midpoint", [10, 20], Between(previous: 0, next: 1), 15);
        // 7. previous > next (shifted past each other) → revert to previous + 1
        yield return new("inverted previous > next", [20, 10], Between(previous: 0, next: 1), 21);
        // 8. previous == next order (distinct items, equal order) → previous + 1 (not strictly <)
        yield return new("equal orders", [10, 10], Between(previous: 0, next: 1), 11);
        // 9. deleted references
        yield return new("both refs deleted → append", [1, 2, 3], Between(previous: Missing, next: Missing), 4);
        yield return new("previous deleted, next present", [10, 20], Between(previous: Missing, next: 1), 19);
        yield return new("next deleted, previous present", [10, 20], Between(previous: 0, next: Missing), 11);
        // 10. siblings supplied out of Order sequence → result unaffected by list ordering
        yield return new("unordered siblings → midpoint", [30, 10, 20], Between(previous: 1, next: 2), 15);
    }

    public static IEnumerable<object[]> Scenarios()
    {
        foreach (var scenario in AllScenarios())
        {
            yield return [Variant.List, scenario];
            yield return [Variant.Async, scenario];
        }
    }

    [Theory]
    [MemberData(nameof(Scenarios))]
    public async Task PickOrder_MatchesExpected(Variant variant, OrderScenario scenario)
    {
        var result = variant switch
        {
            Variant.List => OrderPicker.PickOrder(BuildList(scenario.ExistingOrders), scenario.Between),
            Variant.Async => await OrderPicker.PickOrder(await SeedAndQuery(scenario.ExistingOrders), scenario.Between),
            _ => throw new ArgumentOutOfRangeException(nameof(variant))
        };

        result.Should().Be(scenario.Expected);
    }

    public static TheoryData<string, double[], int?, int?, double> TakenOrders() => new()
    {
        // the first one is the previous, or without one the next sibling
        { "next is gone, previous + 1 is taken", [1, 2, 3], 0, Missing, 1.5 },
        { "next is gone, previous + 1 is taken, another sibling is nearer", [1, 2, 1.5], 0, Missing, 1.25 },
        { "previous is gone, next - 1 is taken", [3, 2, 1], Missing, 0, 2.5 },
        { "next is gone, another sibling is nearer than previous + 1", [1, 1.5, 3], 0, Missing, 1.25 },
        { "put last, previous + 1 is taken", [1, 2, 3], 0, null, 4 },
        { "put last, previous + 1 is taken by the last sibling", [1, 2], 0, null, 3 },
        { "next was moved above previous, previous + 1 is taken", [3, 1, 4], 0, 1, 3.5 },
        { "put first, next - 1 is taken", [3, 2, 1], null, 0, 0 },
        { "put first, next - 1 is taken by the first sibling", [2, 1], null, 0, 0 },
        { "the middle is taken", [1, 3, 2], 0, 1, 1.5 },
    };

    // the List overload is used when changes are replayed, so it has to keep picking what it always did
    [Theory]
    [MemberData(nameof(TakenOrders))]
    public async Task PickOrder_NeverPicksTheOrderOfASibling(string name, double[] orders, int? previous, int? next, double expected)
    {
        var siblings = await SeedAndQuery(orders);

        var result = await OrderPicker.PickOrder(siblings, Between(previous, next));

        orders.Should().NotContain(result, name);
        result.Should().Be(expected, name);
    }

    /// <summary>Lists aren't here, because what is picked there while changes are replayed has to stay the same in every version</summary>
    [Theory]
    [InlineData(new double[] { 2, 3 }, 1)]
    [InlineData(new double[] { 1, 1 }, 0)]
    [InlineData(new double[] { 3, -1.5, 0 }, -2.5)]
    [InlineData(new double[] { }, 1)]
    public async Task PickOrder_StaysFirst_WhenTheNextOneIsGone(double[] orders, double expected)
    {
        (await OrderPicker.PickOrder(await SeedAndQuery(orders), Between(next: Missing))).Should().Be(expected);
    }

    /// <summary>Its own order doesn't count, so the same move again changes nothing</summary>
    [Fact]
    public async Task PickOrder_KeepsTheFirstOneWhereItIs_WhenTheNextOneIsGone()
    {
        (await OrderPicker.PickOrder(await SeedAndQuery([2, 1, 3]), Between(next: Missing), ItemId(1))).Should().Be(1);
    }

    [Theory]
    [InlineData(0, 15)]
    [InlineData(1, 40 / 3d)]
    [InlineData(4, 70 / 6d)]
    public async Task PickOrder_LeavesRoomForThoseThatCome(int more, double expected)
    {
        var order = await OrderPicker.PickOrder(await SeedAndQuery([10, 20]), Between(previous: 0, next: 1) with { MoreToCome = more });
        order.Should().Be(expected);
    }

    /// <summary>A change with one is applied by every version, so it must not hold what others don't know</summary>
    [Fact]
    public void MoreToCome_IsNotStored()
    {
        JsonSerializer.Serialize(new BetweenPosition(ItemId(0), ItemId(1)) { MoreToCome = 5 }).Should().NotContain("MoreToCome");
    }

    /// <summary>The author has the change with what it was made from, everybody else only what is stored</summary>
    [Fact]
    public void ANewPicture_IsPlacedByTheAuthorAsByEverybodyElse()
    {
        var change = new CreateSensePictureChange(new Picture { Id = Guid.NewGuid() }, Guid.NewGuid(), Between(previous: 0, next: 1) with { MoreToCome = 5 });
        change.Between!.MoreToCome.Should().Be(0);
        OrderPicker.PickOrder(BuildList([10, 20]), change.Between).Should().Be(15);
    }

    /// <summary>
    /// Every version of the app that ever replayed a new picture picked its position with this rule, copied here as it was in the first of them.
    /// Another answer for any of them would put pictures in another order on updated devices than on old ones. This copy must never change.
    /// </summary>
    [Fact]
    public void AReplayedPicture_IsPlacedAsInEveryOtherVersion()
    {
        var random = new Random(1);
        for (var i = 0; i < 100_000; i++)
        {
            // Often equal, next to each other, very close or very large
            var orders = Enumerable.Range(0, random.Next(6)).Select(_ => random.Next(5) switch
            {
                0 => random.NextDouble() * 4 - 2,
                1 => 1 + random.Next(3) * 1e-15,
                2 => (random.NextDouble() - 0.5) * 1e300,
                _ => random.Next(-3, 4) / 2d,
            }).ToArray();
            var between = random.Next(10) == 0 ? null : Between(Some(), Some()) with { MoreToCome = random.Next(4) };

            var picked = OrderPicker.PickOrder(BuildList(orders), between);

            BitConverter.DoubleToInt64Bits(picked).Should().Be(BitConverter.DoubleToInt64Bits(AsInTheFirstVersion(orders, between)),
                "[{0}] {1}", string.Join(", ", orders), between);

            int? Some() => random.Next(4) switch { 0 => null, 1 => Missing, _ => random.Next(orders.Length + 1) };
        }

        static double AsInTheFirstVersion(double[] orders, BetweenPosition? between)
        {
            var items = BuildList(orders);
            var previous = between?.Previous is { } previousId ? items.Find(item => item.Id == previousId) : null;
            var next = between?.Next is { } nextId ? items.Find(item => item.Id == nextId) : null;
            return (previous, next) switch
            {
                (null, null) => items.Select(s => s.Order).DefaultIfEmpty().Max() + 1,
                (_, null) => previous.Order + 1,
                (null, _) => next.Order - 1,
                _ => previous.Order < next.Order ? (previous.Order + next.Order) / 2 : previous.Order + 1,
            };
        }
    }

    [Theory]
    [InlineData(Variant.List)]
    [InlineData(Variant.Async)]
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
        if (variant == Variant.Async)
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
                Variant.List => OrderPicker.PickOrder(items, between),
                Variant.Async => await OrderPicker.PickOrder(
                    _fixture.DbContext.Senses.Where(s => s.EntryId == _entryId), between),
                _ => throw new ArgumentOutOfRangeException(nameof(variant))
            };
            results.Add(order);

            var newId = ItemId(i);
            var sense = new Sense { Id = newId, EntryId = _entryId, Order = order };
            if (variant == Variant.Async)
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
