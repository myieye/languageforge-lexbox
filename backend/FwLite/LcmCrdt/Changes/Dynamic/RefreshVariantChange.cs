using SIL.Harmony.Changes;
using SIL.Harmony.Core;

namespace LcmCrdt.Changes.Dynamic;

/// <summary>
/// Brings what a variant link copies up to date: the headwords of both entries, and the entry of its sense, which a sense
/// move changes. A dynamic change: <see cref="CopiedDataReactions"/> emits it, it is never authored or stored.
/// </summary>
/// <remarks>
/// A move never deletes the link, as in FieldWorks. When the sense moves into the variant itself, the link stays but isn't
/// shown until the sense moves out again.
/// </remarks>
public class RefreshVariantChange(Guid entityId) : EditChange<Variant>(entityId)
{
    public override async ValueTask ApplyChange(Variant entity, IChangeContext context)
    {
        if (entity.DeletedAt is not null) return;
        if (entity.MainSenseId is { } senseId && await context.GetCurrent<Sense>(senseId) is { DeletedAt: null } sense)
            entity.MainEntryId = sense.EntryId;
        entity.MainHeadword = (await context.GetCurrent<Entry>(entity.MainEntryId))?.Headword();
        entity.VariantHeadword = (await context.GetCurrent<Entry>(entity.VariantEntryId))?.Headword();
    }
}
