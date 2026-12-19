using LcmCrdt.Changes.Entries;
using SIL.Harmony.Changes;
using SIL.Harmony.Core;
using UUIDNext;

namespace LcmCrdt.Changes.Dynamic;

/// <summary>
/// Brings what a complex form component copies up to date: the headwords of both entries, and the entry of its sense,
/// which a sense move changes. A dynamic change: <see cref="CopiedDataReactions"/> emits it, it is never authored or
/// stored.
/// </summary>
/// <remarks>
/// After a sense move the link is replaced rather than edited: this component is deleted and an
/// <see cref="AddEntryComponentChange"/> with an id derived from this one creates the link to the sense's new entry.
/// History already holds what clients without this change wrote after a move: an add of the new link, then a delete of
/// this component by id. Editing this component in place would let that delete remove the only live link. Replaced,
/// the recorded add is a duplicate of the derived link, the recorded delete hits a deleted component, and one link
/// survives. <see cref="AddEntryComponentChange"/> also deletes a link the move turned into a cycle or a duplicate.
/// </remarks>
public class RefreshComplexFormComponentChange(Guid entityId) : EditChange<ComplexFormComponent>(entityId)
{
    private static readonly Guid MovedLinkIdNamespace = new("0d594ee5-d33f-46d9-864a-c24f8b1c0a6a");

    /// <summary>the id of the link that replaces a component whose sense moved to another entry</summary>
    public static Guid MovedLinkId(Guid componentId, Guid newEntryId) =>
        Uuid.NewNameBased(MovedLinkIdNamespace, $"{componentId}:{newEntryId}");

    public override async ValueTask ApplyChange(ComplexFormComponent entity, IChangeContext context)
    {
        if (entity.DeletedAt is not null) return;
        if (entity.ComponentSenseId is { } senseId
            && await context.GetCurrent<Sense>(senseId) is { DeletedAt: null } sense
            && sense.EntryId != entity.ComponentEntryId)
        {
            entity.DeletedAt = context.Commit.DateTime;
            context.Emit(new AddEntryComponentChange(MovedLinkId(entity.Id, sense.EntryId),
                entity.Order,
                entity.ComplexFormEntryId,
                sense.EntryId,
                senseId));
            return;
        }

        entity.ComponentHeadword = (await context.GetCurrent<Entry>(entity.ComponentEntryId))?.Headword();
        entity.ComplexFormHeadword = (await context.GetCurrent<Entry>(entity.ComplexFormEntryId))?.Headword();
    }
}
