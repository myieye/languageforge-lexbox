using MiniLcm.SyncHelpers;
using SIL.Harmony.Changes;
using SIL.Harmony.Core;
using SIL.Harmony.Entities;

namespace LcmCrdt.Changes.Entries;

public class AddVariantTypeChange(Guid entityId, Guid variantTypeId, BetweenPosition? between = null)
    : EditChange<Variant>(entityId), ISelfNamedType<AddVariantTypeChange>
{
    public Guid VariantTypeId { get; } = variantTypeId;
    public BetweenPosition? Between { get; } = between;

    public override async ValueTask ApplyChange(Variant entity, IChangeContext context)
    {
        if (entity.Types.Any(t => t.Id == VariantTypeId)) return;
        if (await context.GetSnapshot(VariantTypeId) is { EntityIsDeleted: true }) return;
        entity.Types.Add(new VariantTypeRef { Id = VariantTypeId, Order = OrderPicker.PickOrder(entity.Types, Between) });
        entity.Types.Sort(VariantTypeRef.ByOrder);
    }
}
