using LcmCrdt.Changes.Entries;
using SIL.Harmony.Changes;
using SIL.Harmony.Core;
using SIL.Harmony.Entities;

namespace LcmCrdt.Changes.Dynamic;

/// <summary>
/// Brings what a complex form component copies up to date: the headwords of both entries, and the entry of its sense,
/// which a sense move changes. A dynamic change: <see cref="CopiedDataReactions"/> emits it, it is never authored or
/// stored.
/// </summary>
/// <remarks>
/// The link keeps its id, so whoever deletes or reorders it, on whatever version, means this one. History also holds
/// what a sync without this change wrote after a sense move: an add of a link to the new entry, then a delete of this
/// one by id. That add takes the place of a link that only got there by following its sense, see
/// <see cref="AddEntryComponentChange"/>, so one link survives both.
/// </remarks>
public class RefreshComplexFormComponentChange(Guid entityId) : EditChange<ComplexFormComponent>(entityId)
{
    public override async ValueTask ApplyChange(ComplexFormComponent entity, IChangeContext context)
    {
        if (entity.DeletedAt is not null) return;
        if (entity.ComponentSenseId is { } senseId
            && await context.GetCurrent<Sense>(senseId) is { DeletedAt: null } sense
            && sense.EntryId != entity.ComponentEntryId)
        {
            entity.FollowedSenseFrom ??= entity.ComponentEntryId;
            entity.ComponentEntryId = sense.EntryId;
            // the complex form can't use its own sense, and may have this link already
            if (await AddEntryComponentChange.CreatesReferenceCycleOrDuplicate(entity, context))
            {
                entity.DeletedAt = context.Commit.DateTime;
                return;
            }
        }

        entity.ComponentHeadword = (await context.GetCurrent<Entry>(entity.ComponentEntryId))?.Headword();
        entity.ComplexFormHeadword = (await context.GetCurrent<Entry>(entity.ComplexFormEntryId))?.Headword();
    }
}
