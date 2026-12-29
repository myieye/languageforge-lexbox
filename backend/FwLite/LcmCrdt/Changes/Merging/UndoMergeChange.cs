using System.Text.Json.Serialization;
using LcmCrdt.Changes.Dynamic;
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
/// It does say which merge it means, by where that went. When an earlier merge into something else arrives later, the one that was undone
/// never happened, and the other one, which the author never saw, stays.
/// </remarks>
/// <param name="intoId">what it was merged into when the author undid that. Null undoes any merge: only for emitted ones</param>
/// <param name="edits">
/// what takes the texts back that were chosen for the merge. Not applied when somebody else undid the merge before: that may have been edited since.
/// Nor to something that got another merge since, because its text has that one's too
/// </param>
/// <param name="included">what else was merged into what the edits change, as far as the author knew</param>
public class UndoMergeChange<T>(Guid entityId, Guid? intoId = null, IChange[]? edits = null, Guid[]? included = null) : EditChange<T>(entityId), IPolyType
    where T : class, IMergeable
{
    public static string TypeName => "UndoMerge:" + typeof(T).Name;

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Guid? IntoId { get; } = intoId;
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Guid[]? Included { get; } = included is { Length: > 0 } ? included : null;
    /// <inheritdoc cref="Merges.Readable"/>
    [JsonConverter(typeof(EditsJsonConverter)), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IChange[]? Edits { get; } = Merges.Readable(edits);

    /// <summary>Only set on emitted changes</summary>
    private bool _isSecondTry;

    public override async ValueTask ApplyChange(T entity, IChangeContext context)
    {
        if (entity is not { DeletedAt: not null, Merged: { } merged }) return;
        if (IntoId is { } intoId && merged.IntoId != intoId) return;
        var wentTo = await context.FollowMerges(EntityId);
        if (entity is Sense sense)
        {
            var entryId = await context.FollowMerges(sense.EntryId);
            if (await context.IsObjectDeleted(entryId))
            {
                // Nobody asked for an emitted undo. When the entry is on its way back too, it is there the next time.
                // Otherwise this one stays away with it, but what was merged into it before may have an entry to go back to
                if (IntoId is not null) return;
                if (!_isSecondTry) context.Emit(new UndoMergeChange<Sense>(EntityId) { _isSecondTry = true });
                else foreach (var id in entity.MergedHere ?? []) context.Emit(new UndoMergeChange<Sense>(id));
                return;
            }
            // So that it also goes home when that entry comes back
            await context.FollowMerges(sense.EntryId, new MovedByMerge(EntityId, sense.Order));
            sense.EntryId = entryId;
            // As they are in the other one, also if that is deleted. MergeReactions then takes them from there
            var pictures = (await context.GetCurrent<Sense>(wentTo))?.Pictures ?? [];
            sense.Pictures = [.. sense.Pictures.Join(pictures, own => own.Id, p => p.Id, (own, p) => { p = p.Copy(); p.Order = own.Order; return p; })];
        }

        entity.DeletedAt = null;
        foreach (var moved in merged.Moved)
        {
            if (await context.GetSnapshot(moved.Id) is { } snapshot) context.Emit(ReturnFromMergeChange.For((IObjectWithId)snapshot.Entity.DbObject, moved, wentTo, EntityId));
        }
        await context.EmitEdits(Edits, Included, EntityId);
    }
}
