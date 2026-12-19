using LcmCrdt.Utils;
using SIL.Harmony.Changes;
using SIL.Harmony.Core;
using SIL.Harmony.Entities;

namespace LcmCrdt.Changes;

/// <summary>
/// Legacy: from when pictures lived inside their sense. Only replayed from history, new code authors
/// <see cref="DeleteChange{T}"/> of <see cref="Picture"/>, which this emits when the picture is still in the sense.
/// </summary>
public class RemoveSensePictureChange: EditChange<Sense>, ISelfNamedType<RemoveSensePictureChange>
{
    public RemoveSensePictureChange(Guid pictureId, Guid entityId)
        : base(entityId)
    {
        PictureId = pictureId;
    }

    public Guid PictureId { get; init; }

    public override async ValueTask ApplyChange(Sense entity, IChangeContext context)
    {
        foreach (var pictureId in await context.ResolveLegacyPictureIds(entity.Id, PictureId))
        {
            var picture = await context.GetCurrent<Picture>(pictureId);
            // a picture another change moved away isn't this sense's to remove
            if (picture is not { DeletedAt: null } || picture.SenseId != entity.Id) continue;
            context.Emit(new DeleteChange<Picture>(pictureId));
        }
    }
}
