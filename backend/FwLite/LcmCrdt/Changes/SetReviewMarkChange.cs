using SIL.Harmony;
using SIL.Harmony.Changes;
using SIL.Harmony.Core;
using SIL.Harmony.Entities;

namespace LcmCrdt.Changes;

/// <summary>Marks a word as checked, or takes the mark away when <paramref name="seen"/> is null. The later one wins, unless the earlier one saw all of that and more</summary>
public class SetReviewMarkChange(Guid entityId, Guid entryId, Guid[]? seen) : Change<ReviewMark>(entityId), ISelfNamedType<SetReviewMarkChange>
{
    public Guid EntryId { get; } = entryId;
    public Guid[]? Seen { get; } = seen;

    public override async ValueTask<ReviewMark> NewEntity(Commit commit, IChangeContext context)
    {
        var mark = new ReviewMark { Id = EntityId, EntryId = EntryId };
        await ApplyChange(mark, context);
        return mark;
    }

    public override ValueTask ApplyChange(ReviewMark entity, IChangeContext context)
    {
        // somebody who was offline and marks later must not undo a mark that covers more. The record also names its own commit
        if (Seen is not null && entity.Seen?.Length > Seen.Length + 1 && Seen.All(entity.Seen.Contains)) return ValueTask.CompletedTask;
        // a mark can come in one commit with the edit it approves
        entity.Seen = Seen is null ? null : [.. Seen, context.Commit.Id];
        entity.ReviewedAt = context.Commit.DateTime;
        entity.AuthorId = context.Commit.Metadata.AuthorId;
        entity.AuthorName = context.Commit.Metadata.AuthorName;
        return ValueTask.CompletedTask;
    }
}
