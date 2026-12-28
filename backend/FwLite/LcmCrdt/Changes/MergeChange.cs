using SIL.Harmony.Changes;
using SIL.Harmony.Core;
using SIL.Harmony.Entities;

namespace LcmCrdt.Changes;

/// <summary>
/// Deletes an object whose content was moved to another one of its kind (<see cref="RepointChange{T}"/>), and remembers where that is.
/// What is stored inside it follows with <see cref="TakeMergedChange{T}"/>. Does nothing if that would lose something: when the other object is gone,
/// also when it was merged itself, because the chosen values were written to it; or when something still points at this one,
/// which the author of the merge can't have known. Then both stay, and can be merged again.
/// </summary>
public class MergeChange<T>(Guid entityId, Guid intoId) : EditChange<T>(entityId), IPolyType
    where T : class, IMergeable
{
    public static string TypeName => "Merge:" + typeof(T).Name;

    public Guid IntoId { get; } = intoId;

    public override async ValueTask ApplyChange(T entity, IChangeContext context)
    {
        if (entity.DeletedAt is not null) return;
        if (IntoId == EntityId || await context.GetSnapshot(IntoId) is not { EntityIsDeleted: false, Entity.DbObject: T }) return;
        if (await StillHasSomething(entity, context)) return;

        entity.DeletedAt = context.Commit.DateTime;
        entity.MergedIntoId = IntoId;
        entity.MergedInCommitId = context.Commit.Id;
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

    /// <summary>
    /// Makes a merged sense live again, without its pictures: those are in the sense it was merged into, or wherever they went from there.
    /// Only when that one is gone, they come back too.
    /// </summary>
    /// <returns>false if the entry it should be in is gone</returns>
    public static async ValueTask<bool> BringBack(this IChangeContext context, Sense sense, Guid entryId)
    {
        entryId = await context.FollowMerges(entryId);
        if (await context.IsObjectDeleted(entryId)) return false;
        if (await context.GetCurrent<Sense>(await context.FollowMerges(sense.Id)) is { DeletedAt: null }) sense.Pictures = [];
        sense.EntryId = entryId;
        sense.DeletedAt = null;
        return true;
    }

    /// <summary>Adds those it doesn't have yet, after its own</summary>
    public static void TakePictures(this Sense sense, IEnumerable<Picture> pictures)
    {
        var order = sense.Pictures.Select(p => p.Order).DefaultIfEmpty().Max();
        foreach (var picture in pictures.Order(Comparer<Picture>.Create(Picture.ComparePictures)))
        {
            if (sense.Pictures.Any(p => p.Id == picture.Id)) continue;
            var copy = picture.Copy();
            copy.Order = ++order;
            sense.Pictures.Add(copy);
        }
    }
}
