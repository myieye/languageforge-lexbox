using SIL.Harmony.Changes;
using SIL.Harmony.Core;
using SIL.Harmony.Entities;

namespace LcmCrdt.Changes.Entries;

/// <inheritdoc cref="MoveVariantWithSenseChange"/>
public class MoveComponentWithSenseChange(Guid entityId) : EditChange<ComplexFormComponent>(entityId), ISelfNamedType<MoveComponentWithSenseChange>
{
    public override async ValueTask ApplyChange(ComplexFormComponent entity, IChangeContext context)
    {
        if (entity.ComponentSenseId is not { } senseId || await context.GetCurrent<Sense>(senseId) is not { DeletedAt: null } sense) return;
        if (sense.EntryId == entity.ComponentEntryId || sense.EntryId == entity.ComplexFormEntryId) return;
        entity.ComponentEntryId = sense.EntryId;
        entity.ComponentHeadword = (await context.GetCurrent<Entry>(sense.EntryId))?.Headword();
        if (await context.IsDuplicate(entity)) entity.DeletedAt ??= context.Commit.DateTime;
    }
}
