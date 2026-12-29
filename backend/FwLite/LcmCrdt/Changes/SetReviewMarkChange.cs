using SIL.Harmony;
using SIL.Harmony.Changes;
using SIL.Harmony.Core;
using SIL.Harmony.Entities;

namespace LcmCrdt.Changes;

/// <summary>Marks a word as checked, or takes the mark away when <paramref name="seen"/> is null. The later one wins</summary>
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
        entity.Seen = Seen;
        entity.ReviewedAt = context.Commit.DateTime;
        entity.AuthorId = context.Commit.Metadata.AuthorId;
        entity.AuthorName = context.Commit.Metadata.AuthorName;
        return ValueTask.CompletedTask;
    }
}
