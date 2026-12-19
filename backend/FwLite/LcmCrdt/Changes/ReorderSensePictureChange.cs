using SIL.Harmony.Changes;
using SIL.Harmony.Core;
using SIL.Harmony.Entities;

namespace LcmCrdt.Changes;

/// <summary>
/// Legacy: from when pictures lived inside their sense. Only replayed from history, new code authors
/// <see cref="SetOrderChange{T}"/> of <see cref="Picture"/>, which this emits.
/// </summary>
public class ReorderSensePictureChange(Guid pictureId, Guid entityId, double order) : EditChange<Sense>(entityId), ISelfNamedType<ReorderSensePictureChange>
{

    public Guid PictureId { get; } = pictureId;
    public double Order { get; } = order;

    public override async ValueTask ApplyChange(Sense entity, IChangeContext context)
    {
        var picture = await context.GetCurrent<Picture>(PictureId);
        // Not in this sense? The picture was deleted or moved by another change, and the order is relative to this sense
        if (picture is not { DeletedAt: null } || picture.SenseId != entity.Id) return;
        context.Emit(new SetOrderChange<Picture>(PictureId, Order));
    }
}
