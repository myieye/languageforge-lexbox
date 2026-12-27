using Microsoft.EntityFrameworkCore;
using MiniLcm.SyncHelpers;

namespace LcmCrdt;

public static class OrderPicker
{
    /// <param name="movedId">The item that is moved, if it is one of the siblings already. Its own order isn't taken.</param>
    public static async Task<double> PickOrder<T>(IQueryable<T> siblings, BetweenPosition? between = null, Guid? movedId = null)
        where T : class, IOrderableNoId, IObjectWithId//this is weird, but WritingSystems should not be IOrderable, because that won't work with FW data, but they have Ids when working with CRDTs
    {
        // a common case that we can optimize by not querying whole objects
        if (between is null or { Previous: null, Next: null })
        {
            var currMaxOrder = await siblings.Select(s => s.Order).DefaultIfEmpty().MaxAsync();
            return currMaxOrder + 1;
        }

        var items = await siblings.ToListAsync();
        var previousId = between?.Previous;
        var nextId = between?.Next;
        var previous = previousId is not null ? items.Find(item => item.Id == previousId) : null;
        var next = nextId is not null ? items.Find(item => item.Id == nextId) : null;

        // There are various things we chould check for such as whether
        // previous.Order + 1 actually puts it after previous (i.e. there isn't an item at previous.Order + <1)
        // but even if that were the case, there's about a 50/50 chance that that's what actually should happen.
        // So, overthinking it is probably not valuable.
        var order = (previous, next) switch
        {
            // another user deleted items in the meantime?
            (null, null) => items.Select(s => s.Order).DefaultIfEmpty().Max() + 1,
            (_, null) => previous.Order + 1,
            (null, _) => next.Order - 1,
            // If the next item has been shifted previous the previous item, then between is likely not the actual intent,
            // so we revert to only using previous
            _ => previous.Order < next.Order ? (previous.Order + next.Order) / 2 : previous.Order + 1,
        };
        var taken = items.Where(item => item.Id != movedId).Select(item => item.Order).ToList();
        if (!taken.Contains(order)) return order;

        // Nothing could be placed between two siblings with the same order, so go halfway to the nearest sibling instead.
        // Without a next id the item was put last, so it goes after the sibling that has the order. If next was deleted, it stays next to previous.
        // The same goes for an item that was put first.
        if (previous is not null)
        {
            var lower = nextId is null ? order : previous.Order;
            return (lower + taken.Where(o => o > lower).DefaultIfEmpty(lower + 2).Min()) / 2;
        }
        if (next is not null)
        {
            var upper = previousId is null ? order : next.Order;
            return (taken.Where(o => o < upper).DefaultIfEmpty(upper - 2).Max() + upper) / 2;
        }
        return order;
    }

    // Duplicated logic because Picture can't be IObjectWithId but needs to be ordered.
    // CreateSensePictureChange uses it while changes are replayed, so every version has to pick the same order here, even one that is taken.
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
