using SIL.Harmony.Changes;
using SIL.Harmony.Core;
using SIL.Harmony.Entities;

namespace LcmCrdt.Changes;

/// <summary>
/// Reparents a picture to a different sense, e.g. FieldWorks' "Merge Sense into...". The picture keeps its id, so an
/// edit or delete made on another client under the old sense follows it.
/// </summary>
public class MovePictureToSenseChange(Guid entityId, Guid senseId, double order) : EditChange<Picture>(entityId), ISelfNamedType<MovePictureToSenseChange>
{
    public Guid SenseId { get; } = senseId;
    public double Order { get; init; } = order;

    public override async ValueTask ApplyChange(Picture picture, IChangeContext context)
    {
        picture.SenseId = SenseId;
        picture.Order = Order;
        if (picture.DeletedAt == null && await context.IsObjectDeleted(SenseId))
        {
            picture.DeletedAt = context.Commit.DateTime;
        }
    }
}
