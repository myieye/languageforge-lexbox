using SIL.Harmony.Changes;
using SIL.Harmony.Core;
using SIL.Harmony.Entities;

namespace LcmCrdt.Changes;

/// <summary>
/// Follows the <see cref="MergeChange{T}"/> of a sense: gives the remaining sense the pictures of the one that was merged into it,
/// also those the author of the merge didn't know. Does nothing when that merge did nothing, so a picture is never in two senses:
/// FieldWorks refuses a second object with the same id.
/// </summary>
public class TakeMergedSensePicturesChange(Guid entityId, Guid fromId) : EditChange<Sense>(entityId), ISelfNamedType<TakeMergedSensePicturesChange>
{
    public Guid FromId { get; } = fromId;

    public override async ValueTask ApplyChange(Sense entity, IChangeContext context)
    {
        if (entity.DeletedAt is not null) return;
        if (await context.GetCurrent<Sense>(FromId) is not { DeletedAt: not null } from || from.MergedIntoId != entity.Id) return;
        var order = entity.Pictures.Select(p => p.Order).DefaultIfEmpty().Max();
        foreach (var picture in from.Pictures.Order(Comparer<Picture>.Create(Picture.ComparePictures)))
        {
            if (entity.Pictures.Any(p => p.Id == picture.Id)) continue;
            var copy = picture.Copy();
            copy.Order = ++order;
            entity.Pictures.Add(copy);
        }
    }
}
