using SIL.Harmony.Changes;
using SIL.Harmony.Core;
using SIL.Harmony.Entities;

namespace LcmCrdt.Changes.Entries;

public class ReorderVariantTypeChange(Guid entityId, Guid variantTypeId, double order)
    : EditChange<Variant>(entityId), ISelfNamedType<ReorderVariantTypeChange>
{
    public Guid VariantTypeId { get; } = variantTypeId;
    public double Order { get; } = order;

    public override ValueTask ApplyChange(Variant entity, IChangeContext context)
    {
        // Another change may have removed it
        if (entity.Types.Find(t => t.Id == VariantTypeId) is not { } type) return ValueTask.CompletedTask;
        type.Order = Order;
        entity.Types.Sort(VariantTypeRef.ByOrder);
        return ValueTask.CompletedTask;
    }
}
