using Microsoft.EntityFrameworkCore;
using MiniLcm.SyncHelpers;

namespace LcmCrdt;

public static class OrderPicker
{
    /// <param name="movedId">The item that is moved, if it is one of the siblings already. Its own order isn't taken.</param>
    public static async Task<double> PickOrder<T>(IQueryable<T> siblings, BetweenPosition? between = null, Guid? movedId = null)
        where T : class, IOrderableNoId, IObjectWithId//this is weird, but WritingSystems should not be IOrderable, because that won't work with FW data, but they have Ids when working with CRDTs
    {
        return await PickOrder(siblings, null, between, movedId);
    }

    /// <summary>
    /// For parts that FieldWorks puts in a parent that is deleted here. The siblings are deleted too then,
    /// but a restore brings all of them back, so the order has to fit theirs.
    /// </summary>
    /// <param name="getDeleted">gets a sibling that isn't in <paramref name="siblings"/>, because it is deleted</param>
    public static async Task<double> PickOrder<T>(IQueryable<T> siblings, Func<Guid, Task<T?>>? getDeleted, BetweenPosition? between, Guid? movedId = null)
        where T : class, IOrderableNoId, IObjectWithId
    {
        // a common case that we can optimize by not querying whole objects
        if (between is null or { Previous: null, Next: null })
        {
            var currMaxOrder = await siblings.Select(s => s.Order).DefaultIfEmpty().MaxAsync();
            return currMaxOrder + 1;
        }

        var items = await siblings.ToListAsync();
        if (getDeleted is not null)
        {
            foreach (var id in new[] { between.Previous, between.Next })
            {
                if (id is null || items.Exists(i => i.Id == id)) continue;
                if (await getDeleted(id.Value) is { } deleted) items.Add(deleted);
            }
        }
        return PickFreeOrder(items, item => item.Id, between, movedId);
    }

    /// <summary>
    /// For the author of a new position in a list of pictures. Unlike <see cref="PickOrder{T}(List{T}, BetweenPosition?)"/>
    /// it never picks one that is taken. Only for a position that is stored, never while changes are replayed.
    /// </summary>
    /// <param name="movedId">The item that is moved, if it is in the list already</param>
    public static double PickFreeOrder<T>(List<T> items, BetweenPosition? between, Guid? movedId = null) where T : class, IOrderable =>
        between is null or { Previous: null, Next: null }
            ? items.Select(s => s.Order).DefaultIfEmpty().Max() + 1
            : PickFreeOrder(items, item => item.Id, between, movedId);

    /// <summary>
    /// Pictures got the same position when two devices each added one, and nothing fits between those. The later ones have to move up first.
    /// </summary>
    /// <param name="movedId">The picture that is moved, if it is in the list already</param>
    /// <returns>copies of the pictures that move up, with their new order</returns>
    public static List<Picture> MakeRoom(List<Picture> pictures, BetweenPosition? between, Guid? movedId = null)
    {
        if (between is null or { Previous: null } or { Next: null }) return []; // there is always room at the ends
        var others = pictures.Where(p => p.Id != movedId).ToList();
        others.Sort(Picture.ComparePictures);
        var previous = others.FindIndex(p => p.Id == between.Previous);
        var next = others.FindIndex(p => p.Id == between.Next);
        // One of the two can be gone
        if (previous < 0) previous = next - 1;
        if (next < 0) next = previous + 1;
        if (previous < 0 || next >= others.Count || previous >= next || others[previous].Order != others[next].Order) return [];

        var order = others[next].Order;
        var later = others.Skip(next).TakeWhile(p => p.Order == order).ToList();
        var end = others.Skip(next + later.Count).FirstOrDefault()?.Order ?? order + later.Count + 1;
        return [.. later.Select((picture, i) =>
        {
            var copy = picture.Copy();
            copy.Order = order + (end - order) * (i + 1) / (later.Count + 1);
            return copy;
        })];
    }

    private static double PickFreeOrder<T>(List<T> items, Func<T, Guid> getId, BetweenPosition? between, Guid? movedId) where T : class, IOrderableNoId
    {
        var previousId = between?.Previous;
        var nextId = between?.Next;
        var previous = previousId is not null ? items.Find(item => getId(item) == previousId) : null;
        var next = nextId is not null ? items.Find(item => getId(item) == nextId) : null;

        // There are various things we chould check for such as whether
        // previous.Order + 1 actually puts it after previous (i.e. there isn't an item at previous.Order + <1)
        // but even if that were the case, there's about a 50/50 chance that that's what actually should happen.
        // So, overthinking it is probably not valuable.
        var order = (previous, next) switch
        {
            // It was put first, and what it was put before was moved to another parent or deleted
            (null, null) when previousId is null => items.Where(item => getId(item) != movedId).Select(s => s.Order).DefaultIfEmpty(2).Min() - 1,
            // another user deleted items in the meantime?
            (null, null) => items.Select(s => s.Order).DefaultIfEmpty().Max() + 1,
            (_, null) => previous.Order + 1,
            (null, _) => next.Order - 1,
            // If the next item has been shifted previous the previous item, then between is likely not the actual intent,
            // so we revert to only using previous
            _ => previous.Order < next.Order ? ((previous.Order * (between!.MoreToCome + 1)) + next.Order) / (between.MoreToCome + 2) : previous.Order + 1,
        };
        var taken = items.Where(item => getId(item) != movedId).Select(item => item.Order).ToList();
        // With only one of its neighbours to go by, because the other one is gone or was moved to its other side,
        // it still goes directly beside that one, not past others that are nearer than 1
        var jumpsOver = previous is not null
            ? nextId is not null && (next is null || next.Order <= previous.Order) && taken.Exists(o => o > previous.Order && o < order)
            : next is not null && previousId is not null && taken.Exists(o => o < next.Order && o > order);
        if (!jumpsOver && !taken.Contains(order)) return order;

        // Nothing could be placed between two siblings with the same order, so go halfway to the nearest sibling instead.
        // An item without a next id was put last, and one without a previous id first. They go to that end of the list,
        // because just past the sibling that has the order can be between a sense and its subsense, and FieldWorks would nest it there.
        if (previous is not null)
        {
            return nextId is null ? taken.Max() + 1 : (previous.Order + taken.Where(o => o > previous.Order).DefaultIfEmpty(order).Min()) / 2;
        }
        if (next is not null)
        {
            return previousId is null ? taken.Min() - 1 : (taken.Where(o => o < next.Order).DefaultIfEmpty(order).Max() + next.Order) / 2;
        }
        return order;
    }

    // Duplicated logic because Picture can't be IObjectWithId but needs to be ordered.
    // CreateSensePictureChange uses it while changes are replayed, so every version has to pick the same order here, even one that is taken.
    // It never has a MoreToCome: that isn't stored, and that change takes it out. See PickFreeOrder for who picks an order to store.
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
            _ => previous.Order < next.Order ? ((previous.Order * (between!.MoreToCome + 1)) + next.Order) / (between.MoreToCome + 2) : previous.Order + 1,
        };
    }
}
