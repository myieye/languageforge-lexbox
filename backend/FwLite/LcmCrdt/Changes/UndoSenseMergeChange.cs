using SIL.Harmony.Changes;
using SIL.Harmony.Core;
using SIL.Harmony.Entities;

namespace LcmCrdt.Changes;

/// <summary>
/// Brings back a merged sense, with the pictures its author knows to be in the other one. <see cref="RemoveSensePictureChange"/>s
/// then remove them there. A plain restore would also bring back pictures that the author doesn't know, which are in the other one too.
/// </summary>
/// <param name="entryId">where the sense was before</param>
/// <param name="fromId">the sense that has the pictures now</param>
public class UndoSenseMergeChange(Guid entityId, Guid entryId, Guid fromId, Guid[] pictureIds) : EditChange<Sense>(entityId), ISelfNamedType<UndoSenseMergeChange>
{
    public Guid EntryId { get; } = entryId;
    public Guid FromId { get; } = fromId;
    public Guid[] PictureIds { get; } = pictureIds;

    public override async ValueTask ApplyChange(Sense entity, IChangeContext context)
    {
        if (entity.DeletedAt is not null && !await context.BringBack(entity, EntryId)) return;
        if (await context.GetSnapshot(FromId) is { EntityIsDeleted: false, Entity.DbObject: Sense from })
            entity.TakePictures(from.Pictures.Where(p => PictureIds.Contains(p.Id)));
    }
}
