using LcmCrdt.Utils;
using SIL.Harmony.Changes;
using SIL.Harmony.Core;
using SIL.Harmony.Entities;

namespace LcmCrdt.Changes.Entries;

public class AddPublicationChange(Guid entityId, Publication publication)
    : EditChange<Entry>(entityId), ISelfNamedType<AddPublicationChange>
{
    public Publication Publication { get; } = publication;

    public override async ValueTask ApplyChange(Entry entity, IChangeContext context)
    {
        entity.FromMerged?.Remove(Publication.Id);
        if (entity.PublishIn.Any(t => t.Id == Publication.Id)) return;
        // the publication as it is now, not the author's copy, which a rename may have made stale
        if (await context.GetLiveCopy<Publication>(Publication.Id) is not { } publication) return;
        entity.PublishIn.Add(publication);
    }
}
