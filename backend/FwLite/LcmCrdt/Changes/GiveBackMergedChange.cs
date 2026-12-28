using SIL.Harmony.Changes;
using SIL.Harmony.Core;
using SIL.Harmony.Entities;

namespace LcmCrdt.Changes;

/// <summary>
/// Takes back what a <see cref="TakeMergedChange{T}"/> gave to a sense, after an <see cref="UndoSenseMergeChange"/> in the same commit.
/// Only what the merged sense has again. That one stays away if somebody deleted its entry, which the author of the undo can't have known.
/// </summary>
public class GiveBackMergedChange(Guid entityId, Guid toId, Guid[] pictureIds, Guid[] semanticDomainIds)
    : EditChange<Sense>(entityId), ISelfNamedType<GiveBackMergedChange>
{
    public Guid ToId { get; } = toId;
    public Guid[] PictureIds { get; } = pictureIds;
    public Guid[] SemanticDomainIds { get; } = semanticDomainIds;

    public override async ValueTask ApplyChange(Sense entity, IChangeContext context)
    {
        if (await context.GetSnapshot(ToId) is not { EntityIsDeleted: false, Entity.DbObject: Sense to }) return;
        entity.Pictures = [.. entity.Pictures.Where(p => !PictureIds.Contains(p.Id) || to.Pictures.All(back => back.Id != p.Id))];
        entity.SemanticDomains = [.. entity.SemanticDomains.Where(d => !SemanticDomainIds.Contains(d.Id) || to.SemanticDomains.All(back => back.Id != d.Id))];
    }
}
