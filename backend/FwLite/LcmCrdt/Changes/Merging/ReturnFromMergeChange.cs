using LcmCrdt.Changes.Entries;
using LcmCrdt.Utils;
using SIL.Harmony.Changes;
using SIL.Harmony.Core;
using SIL.Harmony.Entities;

namespace LcmCrdt.Changes.Merging;

/// <summary>
/// Points something at the entry or sense it was moved away from by a merge, if it is still where that went. Also brings it back if it was
/// deleted only because that was. A dynamic change: <see cref="UndoMergeChange{T}"/> emits it, it is never authored or stored.
/// </summary>
public class ReturnFromMergeChange<T>(Guid entityId, MovedByMerge moved, Guid fromId, Guid toId) : EditChange<T>(entityId)
    where T : class, IObjectWithId
{
    public override async ValueTask ApplyChange(T entity, IChangeContext context)
    {
        // What it returns to is where the merge left it, when the merge dropped the link
        if (End(entity) is not { } end || (end != toId && await context.FollowMerges(end) != fromId)) return;
        var wentAlong = entity.DeletedAt is { } deletedAt && (await context.GetCurrent<IObjectWithId>(fromId))?.DeletedAt == deletedAt;
        // A sense that was merged since, by itself, comes back too
        var isMerged = entity is Sense { Merged: not null };
        if (entity.DeletedAt is not null && !wentAlong && !isMerged && entity is not ComplexFormComponent { DroppedByMerge: true } and not Variant { DroppedByMerge: true }) return;

        if (entity.DeletedAt is null) await BringBackWhatRepeated(entity, context);
        SetEnd(entity);
        if (moved.Order is { } order && entity is IOrderableNoId orderable) orderable.Order = order;
        switch (entity)
        {
            case ComplexFormComponent component:
                await context.LinkWhatIsThere(component);
                break;
            case Variant variant:
                await context.LinkWhatIsThere(variant);
                break;
            case Sense when isMerged:
                context.Emit(new UndoMergeChange<Sense>(entity.Id));
                break;
            case Sense when entity.DeletedAt is { } time:
                entity.DeletedAt = null;
                await foreach (var content in context.GetObjectsReferencing(entity.Id, includeDeleted: true))
                {
                    if (((IObjectWithId)content).DeletedAt == time) context.Emit(FollowMergesChange.For(content, deletedAt: time));
                }
                break;
            default:
                entity.DeletedAt = null;
                break;
        }
    }

    /// <summary>Another merge can have dropped a link because this one said the same. Now that this one goes, that one is needed again</summary>
    private static async ValueTask BringBackWhatRepeated(T link, IChangeContext context)
    {
        if (link is not (ComplexFormComponent or Variant)) return;
        var (from, target) = link.LinkedIds();
        await foreach (var other in context.GetObjectsReferencing(from, includeDeleted: true).Concat(context.GetObjectsReferencing(target, includeDeleted: true)))
        {
            if (other is not (T and (ComplexFormComponent { DroppedByMerge: true } or Variant { DroppedByMerge: true }))) continue;
            var ends = other.LinkedIds();
            if (await context.FollowMerges(ends.From) == from && await context.FollowMerges(ends.Target) == target)
                context.Emit(FollowMergesChange.For(other, deletedAt: ((T)other).DeletedAt));
        }
    }

    private Guid? End(T entity) => entity switch
    {
        Sense sense => sense.EntryId,
        ExampleSentence example => example.SenseId,
        CommentThread thread => thread.SubjectId,
        ComplexFormComponent or Variant => moved.IsTarget ? entity.LinkedIds().Target : entity.LinkedIds().From,
        _ => null
    };

    private void SetEnd(T entity)
    {
        switch (entity)
        {
            case Sense sense: sense.EntryId = toId; break;
            case ExampleSentence example: example.SenseId = toId; break;
            case CommentThread thread: thread.SubjectId = toId; break;
            case ComplexFormComponent c when !moved.IsTarget: c.ComplexFormEntryId = toId; break;
            case ComplexFormComponent { ComponentSenseId: not null } c: c.ComponentSenseId = toId; break;
            case ComplexFormComponent c: c.ComponentEntryId = toId; break;
            case Variant v when !moved.IsTarget: v.VariantEntryId = toId; break;
            case Variant { MainSenseId: not null } v: v.MainSenseId = toId; break;
            case Variant v: v.MainEntryId = toId; break;
        }
    }
}

public static class ReturnFromMergeChange
{
    public static IChange For(IObjectWithId o, MovedByMerge moved, Guid fromId, Guid toId) => o switch
    {
        Sense => new ReturnFromMergeChange<Sense>(o.Id, moved, fromId, toId),
        ExampleSentence => new ReturnFromMergeChange<ExampleSentence>(o.Id, moved, fromId, toId),
        CommentThread => new ReturnFromMergeChange<CommentThread>(o.Id, moved, fromId, toId),
        ComplexFormComponent => new ReturnFromMergeChange<ComplexFormComponent>(o.Id, moved, fromId, toId),
        Variant => new ReturnFromMergeChange<Variant>(o.Id, moved, fromId, toId),
        _ => throw new NotSupportedException($"{o.GetType().Name} can't return from a merge")
    };
}
