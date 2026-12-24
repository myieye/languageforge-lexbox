using LcmCrdt.Changes;
using Microsoft.EntityFrameworkCore;
using MiniLcm.SyncHelpers;

namespace LcmCrdt;

public static class OrderPicker
{
    /// <param name="Order">The order for the placed item.</param>
    /// <param name="Moved">Siblings that need a new order to make room, because no number was left between two of them.</param>
    public record Placement(double Order, (Guid Id, double Order)[] Moved)
    {
        public IEnumerable<SetOrderChange<T>> MovedChanges<T>() where T : class, IOrderableNoId =>
            Moved.Select(m => new SetOrderChange<T>(m.Id, m.Order));
    }

    /// <inheritdoc cref="Place(List{ValueTuple{Guid, double}}, BetweenPosition)"/>
    public static async Task<Placement> Place<T>(IQueryable<T> siblings, Guid itemId, BetweenPosition? between = null)
        where T : class, IOrderableNoId, IObjectWithId//this is weird, but WritingSystems should not be IOrderable, because that won't work with FW data, but they have Ids when working with CRDTs
    {
        // an item isn't its own neighbour
        siblings = siblings.Where(s => s.Id != itemId);

        // a common case that we can optimize by not querying every sibling
        if (between is null or { Previous: null, Next: null })
        {
            var currMaxOrder = await siblings.Select(s => s.Order).DefaultIfEmpty().MaxAsync();
            return new(currMaxOrder + 1, []);
        }

        var items = await siblings.Select(s => new { s.Id, s.Order }).ToListAsync();
        return Place([.. items.Select(s => (s.Id, s.Order))], between);
    }

    public static Placement Place(IEnumerable<Picture> siblings, Guid itemId, BetweenPosition? between = null) =>
        Place([.. siblings.Where(s => s.Id != itemId).Select(s => (s.Id, s.Order))], between);

    /// <summary>
    /// Finds an order that no sibling has. Siblings can already share an order (two people who each append an item
    /// while offline pick the same one, and so did older versions), and halving a gap often enough also leaves no number in it.
    /// Then the next siblings move up as far as needed.
    /// </summary>
    private static Placement Place(List<(Guid Id, double Order)> siblings, BetweenPosition? between)
    {
        // the order they are shown in
        siblings.Sort((a, b) => a.Order != b.Order ? a.Order.CompareTo(b.Order) : a.Id.CompareTo(b.Id));

        var previous = siblings.FindIndex(s => s.Id == between?.Previous);
        var next = siblings.FindIndex(s => s.Id == between?.Next);
        // If next was moved before previous, then between is likely not the actual intent, so previous wins.
        // If both are gone, append.
        var index = previous >= 0 ? previous + 1
            : next >= 0 ? next
            : siblings.Count;

        var lower = index > 0 ? siblings[index - 1].Order
            : siblings.Count > 0 ? siblings[0].Order - 2
            : 0;
        for (var end = index; ; end++)
        {
            var count = 1 + end - index;
            var upper = end < siblings.Count ? siblings[end].Order : lower + count + 1;
            double[] orders = [.. Enumerable.Range(1, count).Select(i => lower + (upper - lower) * i / (count + 1))];
            if (end < siblings.Count && !IsIncreasing([lower, .. orders, upper])) continue;
            return new(orders[0], [.. siblings[index..end].Zip(orders[1..], (s, order) => (s.Id, order))]);
        }
    }

    private static bool IsIncreasing(double[] values) => values.Zip(values.Skip(1)).All(pair => pair.First < pair.Second);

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
