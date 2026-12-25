using SIL.Harmony.Changes;
using SIL.Harmony.Core;
using SIL.Harmony.Entities;

namespace LcmCrdt.Changes;

/// <summary>
/// The last change of a merge: deletes an object whose content was moved to another one of its kind (<see cref="RepointChange{T}"/>),
/// and remembers where that is. Does nothing if that would lose something: when the other object is gone,
/// or when something still points at this one, which the author of the merge can't have known. Then both stay, and can be merged again.
/// </summary>
public class MergeChange<T>(Guid entityId, Guid intoId) : EditChange<T>(entityId), IPolyType
    where T : class, IMergeable
{
    public static string TypeName => "Merge:" + typeof(T).Name;

    public Guid IntoId { get; } = intoId;

    public override async ValueTask ApplyChange(T entity, IChangeContext context)
    {
        if (entity.DeletedAt is not null) return;
        var into = await context.GetSnapshot(await context.FollowMerges(IntoId));
        if (into is not { EntityIsDeleted: false, Entity.DbObject: T target } || target.Id == entity.Id) return;
        if (await StillHasSomething(entity, target, context)) return;

        entity.DeletedAt = context.Commit.DateTime;
        entity.MergedIntoId = target.Id;
    }

    private static async ValueTask<bool> StillHasSomething(T entity, T target, IChangeContext context)
    {
        // The merge copies pictures, because a picture is part of its sense
        if (entity is Sense sense && target is Sense targetSense
            && sense.Pictures.Any(pic => targetSense.Pictures.All(p => p.Id != pic.Id))) return true;
        if (await context.GetObjectsReferencing(entity.Id).AnyAsync()) return true;
        // Harmony doesn't know a thread's subject as a reference
        return await context.GetObjectsOfType<CommentThread>(nameof(CommentThread)).AnyAsync(t => t.SubjectId == entity.Id);
    }
}

internal static class Merges
{
    /// <summary>
    /// The object itself, or where it was merged. Always ends: a merge points from an object it deletes to one that exists,
    /// and an object that comes back points nowhere.
    /// </summary>
    public static async ValueTask<Guid> FollowMerges(this IChangeContext context, Guid id)
    {
        while ((await context.GetSnapshot(id))?.Entity.DbObject is IMergeable { DeletedAt: not null, MergedIntoId: { } intoId }) id = intoId;
        return id;
    }
}
