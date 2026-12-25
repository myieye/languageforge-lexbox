using SIL.Harmony.Changes;
using SIL.Harmony.Core;
using SIL.Harmony.Entities;

namespace LcmCrdt.Changes;

/// <summary>
/// Deletes an object whose content was moved to another one of its kind (<see cref="RepointChange{T}"/>), and remembers where that is.
/// What is stored inside it (pictures, semantic domains, publications, complex form types) was added to the other one before, with the ordinary changes.
/// Does nothing if that would lose something: when the other object is gone, also when it was merged itself, because the chosen values
/// were written to it; or when this one still has something the other one lacks, which the author of the merge can't have known.
/// Then both stay, and can be merged again.
/// </summary>
public class MergeChange<T>(Guid entityId, Guid intoId) : EditChange<T>(entityId), IPolyType
    where T : class, IMergeable
{
    public static string TypeName => "Merge:" + typeof(T).Name;

    public Guid IntoId { get; } = intoId;

    public override async ValueTask ApplyChange(T entity, IChangeContext context)
    {
        if (entity.DeletedAt is not null) return;
        if (IntoId == EntityId || await context.GetSnapshot(IntoId) is not { EntityIsDeleted: false, Entity.DbObject: T into }) return;
        if (HasWhatTheOtherLacks(entity, into) || await StillHasSomething(entity, context)) return;

        entity.DeletedAt = context.Commit.DateTime;
        entity.MergedIntoId = IntoId;
    }

    private static bool HasWhatTheOtherLacks(T entity, T into) => (entity, into) switch
    {
        (Sense sense, Sense other) => sense.Pictures.Any(p => !other.HasPicture(p))
            || sense.SemanticDomains.ExceptBy(other.SemanticDomains.Select(d => d.Id), d => d.Id).Any(),
        (Entry entry, Entry other) => entry.PublishIn.ExceptBy(other.PublishIn.Select(p => p.Id), p => p.Id).Any()
            || entry.ComplexFormTypes.ExceptBy(other.ComplexFormTypes.Select(t => t.Id), t => t.Id).Any(),
        _ => false
    };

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

    /// <summary>The same picture, or a copy of it: a merge copies a picture under a new id, because FieldWorks refuses the same id in two senses</summary>
    public static bool HasPicture(this Sense sense, Picture picture) =>
        sense.Pictures.Any(p => p.Id == picture.Id || p.MediaUri == picture.MediaUri);
}
