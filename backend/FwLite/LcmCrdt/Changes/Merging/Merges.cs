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

/// <summary>A dynamic change: emitted when something came later than the merge that it follows, never authored or stored.</summary>
public class RememberMovedChange<T>(Guid entityId, MovedByMerge moved) : EditChange<T>(entityId)
    where T : class, IMergeable
{
    public override ValueTask ApplyChange(T entity, IChangeContext context)
    {
        if (entity.Merged is { } merged && merged.Moved.All(m => m.Id != moved.Id)) entity.Merged = merged with { Moved = [.. merged.Moved, moved] };
        return ValueTask.CompletedTask;
    }
}
