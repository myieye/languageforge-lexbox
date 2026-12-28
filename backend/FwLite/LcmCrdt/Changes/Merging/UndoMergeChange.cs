using LcmCrdt.Utils;
using SIL.Harmony.Changes;
using SIL.Harmony.Core;
using SIL.Harmony.Entities;

namespace LcmCrdt.Changes.Merging;

/// <summary>
/// Brings a merged entry or sense back, with what its merge moved and is still where that went, wherever that was merged since.
/// What somebody moved elsewhere stays there.
/// </summary>
/// <remarks>
/// It says nothing about what to move: that is worked out from what the merge did, which commits from before it can change when they arrive later.
/// </remarks>
public class UndoMergeChange<T>(Guid entityId) : EditChange<T>(entityId), IPolyType
    where T : class, IMergeable
{
    public static string TypeName => "UndoMerge:" + typeof(T).Name;

    public override async ValueTask ApplyChange(T entity, IChangeContext context)
    {
        if (entity is not { DeletedAt: not null, Merged: { } merged }) return;
        var before = (T)entity.Copy();
        var wentTo = await context.FollowMerges(EntityId);
        if (entity is Sense sense)
        {
            var entryId = await context.FollowMerges(sense.EntryId);
            if (await context.IsObjectDeleted(entryId)) return;
            sense.EntryId = entryId;
            // As they are in the other one. FieldWorks refuses a picture that is in two senses, so they go from there, also if that is deleted: somebody may restore it
            var pictures = (await context.GetCurrent<Sense>(wentTo))?.Pictures ?? [];
            sense.Pictures = [.. sense.Pictures.Join(pictures, own => own.Id, p => p.Id, (own, p) => { p = p.Copy(); p.Order = own.Order; return p; })];
        }

        entity.DeletedAt = null;
        context.Emit(new PassOnMergedChange<T>(merged.IntoId, before, null));
        foreach (var moved in merged.Moved)
        {
            if (await context.GetSnapshot(moved.Id) is { } snapshot) context.Emit(ReturnFromMergeChange.For((IObjectWithId)snapshot.Entity.DbObject, moved, wentTo, EntityId));
        }
    }
}
