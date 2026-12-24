using SIL.Harmony.Changes;
using SIL.Harmony.Core;
using SIL.Harmony.Entities;

namespace LcmCrdt.Changes.Entries;

/// <summary>
/// Puts a link to a sense on the entry the sense is in when this is replayed. The link stays the same object,
/// so edits from other devices still reach it, and moves from several devices end in the same link.
/// </summary>
public class MoveVariantWithSenseChange(Guid entityId) : EditChange<Variant>(entityId), ISelfNamedType<MoveVariantWithSenseChange>
{
    public override async ValueTask ApplyChange(Variant entity, IChangeContext context)
    {
        if (entity.MainSenseId is not { } senseId || await context.GetCurrent<Sense>(senseId) is not { DeletedAt: null } sense) return;
        // FieldWorks shows no link from an entry to its own sense: that link is left for the sync to take away
        if (sense.EntryId == entity.MainEntryId || sense.EntryId == entity.VariantEntryId) return;
        entity.MainEntryId = sense.EntryId;
        entity.MainHeadword = (await context.GetCurrent<Entry>(sense.EntryId))?.Headword();
        var isDuplicate = await context.GetObjectsReferencing(entity.VariantEntryId).OfType<Variant>()
            .AnyAsync(v => v.DeletedAt is null && v.Id != entity.Id && v.Key() == entity.Key());
        if (isDuplicate) entity.DeletedAt ??= context.Commit.DateTime;
    }
}
