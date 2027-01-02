using System.Text.Json.Serialization;
using SIL.Harmony;
using SIL.Harmony.Changes;
using SIL.Harmony.Core;
using SIL.Harmony.Entities;

namespace LcmCrdt.Changes;

/// <summary>
/// Marks a word as checked, or takes the mark away when <paramref name="removed"/> is set.
/// The later one wins, but a mark that saw less doesn't replace one that saw more.
/// </summary>
/// <param name="entityId"><see cref="ReviewMark.IdFor"/> the entry, so that all devices write one record</param>
/// <param name="seen">every commit the device had that touched the word, also those it couldn't read (<see cref="Data.ReviewQueries"/>).
/// Without it the mark says that nothing was seen, so the word needs another check: a later app may say what was seen in another member</param>
public class SetReviewMarkChange(Guid entityId, Guid entryId, Guid[]? seen, bool removed = false) : Change<ReviewMark>(entityId), ISelfNamedType<SetReviewMarkChange>
{
    public Guid EntryId { get; } = entryId;
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Guid[]? Seen { get; } = seen;
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool Removed { get; } = removed;

    public override async ValueTask<ReviewMark> NewEntity(Commit commit, IChangeContext context)
    {
        var mark = new ReviewMark { Id = EntityId, EntryId = EntryId };
        await ApplyChange(mark, context);
        return mark;
    }

    public override ValueTask ApplyChange(ReviewMark entity, IChangeContext context)
    {
        var seen = Removed ? null : Seen ?? [];
        if (seen is not null && entity.Seen is not null && seen.ToHashSet().IsProperSubsetOf(entity.Seen)) return ValueTask.CompletedTask;
        entity.Seen = seen;
        entity.CommitId = context.Commit.Id;
        entity.ReviewedAt = context.Commit.DateTime;
        entity.AuthorId = context.Commit.Metadata.AuthorId;
        entity.AuthorName = context.Commit.Metadata.AuthorName;
        return ValueTask.CompletedTask;
    }
}
