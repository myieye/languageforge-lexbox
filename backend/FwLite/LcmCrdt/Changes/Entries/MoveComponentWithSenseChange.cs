using SIL.Harmony.Changes;
using SIL.Harmony.Core;
using SIL.Harmony.Entities;

namespace LcmCrdt.Changes.Entries;

/// <summary>
/// Puts a link to a sense on the entry the sense is in when this is replayed. The link stays the same object,
/// so edits from other devices still reach it, and moves from several devices end in the same link.
/// </summary>
public class MoveComponentWithSenseChange(Guid entityId) : EditChange<ComplexFormComponent>(entityId), ISelfNamedType<MoveComponentWithSenseChange>
{
    public override async ValueTask ApplyChange(ComplexFormComponent entity, IChangeContext context)
    {
        if (entity.ComponentSenseId is not { } senseId || await context.GetCurrent<Sense>(senseId) is not { DeletedAt: null } sense) return;
        if (sense.EntryId == entity.ComponentEntryId || sense.EntryId == entity.ComplexFormEntryId) return;
        entity.ComponentEntryId = sense.EntryId;
        entity.ComponentHeadword = (await context.GetCurrent<Entry>(sense.EntryId))?.Headword();
        var isDuplicate = await context.GetObjectsReferencing(entity.ComplexFormEntryId).OfType<ComplexFormComponent>()
            .AnyAsync(c => c.DeletedAt is null && c.Id != entity.Id && c.ComplexFormEntryId == entity.ComplexFormEntryId
                && c.ComponentEntryId == entity.ComponentEntryId && c.ComponentSenseId == senseId);
        if (isDuplicate) entity.DeletedAt ??= context.Commit.DateTime;
    }
}
