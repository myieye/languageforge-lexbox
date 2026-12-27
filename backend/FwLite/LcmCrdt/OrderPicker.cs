using LcmCrdt.Changes;
using Microsoft.EntityFrameworkCore;
using MiniLcm.SyncHelpers;

namespace LcmCrdt;

public static class OrderPicker
{
    /// <summary>For a neighbour that has no id here any more. Null would mean that the item was put first or last.</summary>
    public static readonly Guid Gone = Guid.Empty;

    /// <param name="Order">The order for the placed item.</param>
    /// <param name="Moved">Siblings that need a new order to make room, because no number was left between two of them.</param>
    public record Placement(double Order, (Guid Id, double Order)[] Moved)
    {
        public IEnumerable<SetOrderChange<T>> MovedChanges<T>() where T : class, IOrderableNoId =>
            Moved.Select(m => new SetOrderChange<T>(m.Id, m.Order));
    }

    /// <inheritdoc cref="Place(List{ValueTuple{Guid, double}}, Guid, BetweenPosition)"/>
    public static async Task<Placement> Place<T>(IQueryable<T> siblings, Guid itemId, BetweenPosition? between = null)
        where T : class, IOrderableNoId, IObjectWithId//this is weird, but WritingSystems should not be IOrderable, because that won't work with FW data, but they have Ids when working with CRDTs
    {
        // a common case that we can optimize by not querying every sibling
        if (between is null or { Previous: null, Next: null })
        {
            var currMaxOrder = await siblings.Where(s => s.Id != itemId).Select(s => s.Order).DefaultIfEmpty().MaxAsync();
            return new(currMaxOrder + 1, []);
        }

        var items = await siblings.Select(s => new { s.Id, s.Order }).ToListAsync();
        return Place([.. items.Select(s => (s.Id, s.Order))], itemId, between);
    }

    public static Placement Place(IEnumerable<Picture> siblings, Guid itemId, BetweenPosition? between = null) =>
        Place([.. siblings.Select(s => (s.Id, s.Order))], itemId, between);

    /// <summary>
    /// Finds an order that no sibling has. Siblings can already share an order (two people who each append an item
    /// while offline pick the same one, and so did older versions), and halving a gap often enough also leaves no number in it.
    /// Then all siblings in that group but the first move up.
    /// Where they move doesn't depend on which item goes where, so devices that do this at the same time agree on it,
    /// and don't change the sequence of siblings that nobody touched.
    /// </summary>
    private static Placement Place(List<(Guid Id, double Order)> siblings, Guid itemId, BetweenPosition? between)
    {
        // the order they are shown in
        siblings.Sort((a, b) => a.Order != b.Order ? a.Order.CompareTo(b.Order) : a.Id.CompareTo(b.Id));

        // an item isn't its own neighbour
        var others = siblings.Where(s => s.Id != itemId).ToList();
        if (others.Count == 0) return new(1, []);
        var previous = others.FindIndex(s => s.Id == between?.Previous);
        var next = others.FindIndex(s => s.Id == between?.Next);
        // An item without a next id was put last, and one without a previous id first. It goes to that end of the list:
        // beside its one neighbour it could land ahead of siblings that both sides have before it, or between a sense and its subsense,
        // and FieldWorks would nest it there.
        // If a neighbour is gone, it goes beside the other one. If both are gone, append.
        // If next was moved before previous, then between is likely not the actual intent, so previous wins.
        var index = previous >= 0 ? between?.Next is null ? others.Count : previous + 1
            : next >= 0 ? between?.Previous is null ? 0 : next
            : others.Count;

        if (index == 0) return new(others[0].Order - 1, []);
        if (index == others.Count) return new(others[^1].Order + 1, []);
        var (lower, upper) = (others[index - 1], others[index]);
        if (HasRoom(lower.Order, upper.Order)) return new(Middle(lower.Order, upper.Order), []);

        var newOrders = SpreadGroup(siblings, siblings.IndexOf(lower), siblings.IndexOf(upper));
        return new(Middle(newOrders[lower.Id], newOrders[upper.Id]),
            [.. siblings.Where(s => s.Id != itemId && newOrders.TryGetValue(s.Id, out var order) && order != s.Order)
                .Select(s => (s.Id, newOrders[s.Id]))]);
    }

    /// <summary>New orders for the siblings from start to end, and for the ones next to them that have no room in between either.</summary>
    private static Dictionary<Guid, double> SpreadGroup(List<(Guid Id, double Order)> siblings, int start, int end)
    {
        while (start > 0 && !HasRoom(siblings[start - 1].Order, siblings[start].Order)) start--;

        var first = siblings[start].Order;
        while (true)
        {
            var isLast = end + 1 == siblings.Count;
            // below what a device that hasn't seen this gives to an item that it places after the group
            var limit = isLast ? first + 1 : Math.Min(first + 1, Middle(first, siblings[end + 1].Order));
            var step = (limit - first) / (end + 1 - start);
            if (isLast || step >= MinStep)
                return Enumerable.Range(0, end + 1 - start).ToDictionary(i => siblings[start + i].Id, i => first + step * i);
            end++;
        }
    }

    /// <summary>Leaves room to halve a gap about 30 more times, so that the next items usually don't have to move siblings again.</summary>
    private const double MinStep = 1e-6;

    private static bool HasRoom(double lower, double upper) => lower < Middle(lower, upper) && Middle(lower, upper) < upper;

    private static double Middle(double lower, double upper) => (lower + upper) / 2;

    /// <summary>
    /// For changes that pick their order while they are applied. Every version has to pick the same one for the same history,
    /// so this can't change, and it can return an order that a sibling already has.
    /// </summary>
    public static double PickOrder<T>(List<T> items, BetweenPosition? between = null)
        where T : class, IOrderable
    {
        var previousId = between?.Previous;
        var nextId = between?.Next;
        var previous = previousId is not null ? items.Find(item => item.Id == previousId) : null;
        var next = nextId is not null ? items.Find(item => item.Id == nextId) : null;

        // There are various things we chould check for such as whether
        // previous.Order + 1 actually puts it after previous (i.e. there isn't an item at previous.Order + <1)
        // but even if that were the case, there's about a 50/50 chance that that's what actually should happen.
        // So, overthinking it is probably not valuable.
        return (previous, next) switch
        {
            // another user deleted items in the meantime?
            (null, null) => items.Select(s => s.Order).DefaultIfEmpty().Max() + 1,
            (_, null) => previous.Order + 1,
            (null, _) => next.Order - 1,
            // If the next item has been shifted previous the previous item, then between is likely not the actual intent,
            // so we revert to only using previous
            _ => previous.Order < next.Order ? (previous.Order + next.Order) / 2 : previous.Order + 1,
        };
    }
}
