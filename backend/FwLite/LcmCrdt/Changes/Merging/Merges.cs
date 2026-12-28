using LcmCrdt.Changes.Dynamic;
using LcmCrdt.Utils;
using SIL.Harmony.Changes;
using SIL.Harmony.Core;
using SIL.Harmony.Entities;

namespace LcmCrdt.Changes.Merging;

internal static class Merges
{
    /// <summary>
    /// The object itself, or where it was merged. Always ends: a merge points from an object it deletes to one that exists,
    /// and an object that comes back points nowhere.
    /// </summary>
    public static async ValueTask<Guid> FollowMerges(this IChangeContext context, Guid id)
    {
        while ((await context.GetSnapshot(id))?.Entity.DbObject is IMergeable { DeletedAt: not null, Merged: { } merged }) id = merged.IntoId;
        return id;
    }

    /// <summary>For something that names an entry or sense and goes where that was merged. Undoing the merge brings it back.</summary>
    public static async ValueTask<Guid> FollowMerges(this IChangeContext context, Guid id, MovedByMerge moved)
    {
        while ((await context.GetSnapshot(id))?.Entity.DbObject is IMergeable { DeletedAt: not null, Merged: { } merged } o)
        {
            if (merged.Moved.All(m => m.Id != moved.Id)) context.Emit(o is Entry ? new RememberMovedChange<Entry>(id, moved) : new RememberMovedChange<Sense>(id, moved));
            id = merged.IntoId;
        }
        return id;
    }
}
