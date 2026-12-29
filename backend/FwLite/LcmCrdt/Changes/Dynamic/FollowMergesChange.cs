using LcmCrdt.Changes.Entries;
using LcmCrdt.Changes.Merging;
using LcmCrdt.Utils;
using SIL.Harmony.Changes;
using SIL.Harmony.Core;
using SIL.Harmony.Entities;

namespace LcmCrdt.Changes.Dynamic;

/// <summary>Points something at where the entry or sense it points at was merged. A dynamic change: <see cref="MergeChange{T}"/> emits it, it is never authored or stored.</summary>
/// <param name="order">the place among what is there already. Null leaves it as it is</param>
/// <param name="deletedAt">brings back what was deleted then, unless something it needs is gone. Null for what exists</param>
public class FollowMergesChange<T>(Guid entityId, double? order, DateTimeOffset? deletedAt) : EditChange<T>(entityId)
    where T : class, IObjectWithId
{
    public override async ValueTask ApplyChange(T entity, IChangeContext context)
    {
        if (entity.DeletedAt != deletedAt) return;
        if (order is not null && entity is IOrderableNoId orderable) orderable.Order = order.Value;
        switch (entity)
        {
            case Entry entry:
                entry.DeletedAt = null;
                break;
            case Sense sense:
                sense.EntryId = await context.FollowMerges(sense.EntryId);
                if (!await context.IsObjectDeleted(sense.EntryId)) sense.DeletedAt = null;
                break;
            case ExampleSentence example:
                example.SenseId = await context.FollowMerges(example.SenseId);
                if (!await context.IsObjectDeleted(example.SenseId)) example.DeletedAt = null;
                break;
            case CommentThread thread:
                thread.SubjectId = await context.FollowMerges(thread.SubjectId);
                break;
            case ComplexFormComponent component:
                await context.LinkWhatIsThere(component);
                break;
            case Variant variant:
                await context.LinkWhatIsThere(variant);
                break;
        }
        if (deletedAt is not null && entity.DeletedAt is null) await context.BringBackContents(entity.Id, deletedAt.Value);
    }
}

public static class FollowMergesChange
{
    public static IChange For(object o, double? order = null, DateTimeOffset? deletedAt = null) => o switch
    {
        Entry entry => new FollowMergesChange<Entry>(entry.Id, order, deletedAt),
        Sense sense => new FollowMergesChange<Sense>(sense.Id, order, deletedAt),
        ExampleSentence example => new FollowMergesChange<ExampleSentence>(example.Id, order, deletedAt),
        CommentThread thread => new FollowMergesChange<CommentThread>(thread.Id, order, deletedAt),
        ComplexFormComponent component => new FollowMergesChange<ComplexFormComponent>(component.Id, order, deletedAt),
        Variant variant => new FollowMergesChange<Variant>(variant.Id, order, deletedAt),
        _ => throw new NotSupportedException($"{o.GetType().Name} can't follow a merge")
    };

    /// <summary>Brings back what was deleted together with an entry or sense: that has the same time</summary>
    public static async ValueTask BringBackContents(this IChangeContext context, Guid id, DateTimeOffset deletedAt)
    {
        await foreach (var content in context.GetObjectsReferencing(id, includeDeleted: true))
        {
            if (((IObjectWithId)content).DeletedAt == deletedAt) context.Emit(For(content, deletedAt: deletedAt));
        }
    }
}
