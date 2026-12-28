using SIL.Harmony.Changes;
using SIL.Harmony.Core;
using SIL.Harmony.Entities;

namespace LcmCrdt.Changes;

/// <summary>
/// Brings back a merged sense, with the pictures its author knows to be in the other one. <see cref="GiveBackMergedChange"/>
/// then removes them there. A plain restore would also bring back pictures that the author doesn't know, which are in the other one too.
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
        // A deleted one still has them, unless it was merged on and they went along
        if (await context.GetSnapshot(FromId) is not { Entity.DbObject: Sense from } || from is { DeletedAt: not null, MergedIntoId: not null }) return;
        var pictures = from.Pictures.Where(p => PictureIds.Contains(p.Id)).ToArray();
        // The other one has the later version. A picture that only this one has came late, so it goes last
        var late = entity.Pictures.Where(own => pictures.All(p => p.Id != own.Id)).ToArray();
        entity.Pictures = [];
        entity.TakePictures(pictures);
        entity.TakePictures(late);
    }
}
