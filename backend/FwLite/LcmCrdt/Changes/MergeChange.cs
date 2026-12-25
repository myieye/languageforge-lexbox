using SIL.Harmony.Changes;
using SIL.Harmony.Core;
using SIL.Harmony.Entities;

namespace LcmCrdt.Changes;

/// <summary>
/// Deletes an object whose content was moved to another one of its kind (<see cref="RepointChange{T}"/>), and remembers where that is.
/// The pictures of a sense follow with <see cref="TakeMergedSensePicturesChange"/>. Does nothing if that would lose something: when the other object is gone,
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
        // Its pictures can only go to the sense that was named, see TakeMergedSensePicturesChange
        if (entity is Sense { Pictures.Count: > 0 } && target.Id != IntoId) return;
        if (await StillHasSomething(entity, context)) return;

        entity.DeletedAt = context.Commit.DateTime;
        entity.MergedIntoId = target.Id;
    }

    private static async ValueTask<bool> StillHasSomething(T entity, IChangeContext context)
    {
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
