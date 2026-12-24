using SIL.Harmony;
using SIL.Harmony.Changes;
using SIL.Harmony.Core;
using SIL.Harmony.Entities;

namespace LcmCrdt.Changes.Reversals;

/// <summary>Lab prototype, never ships.</summary>
public class CreateReversalLinkChange(Guid entityId, Guid reversalEntryId, Guid senseId, double order = 0)
    : CreateChange<ReversalLink>(entityId), ISelfNamedType<CreateReversalLinkChange>
{
    public Guid ReversalEntryId { get; } = reversalEntryId;
    public Guid SenseId { get; } = senseId;
    public double Order { get; } = order;

    public override async ValueTask<ReversalLink> NewEntity(Commit commit, IChangeContext context)
    {
        var link = new ReversalLink { Id = EntityId, ReversalEntryId = ReversalEntryId, SenseId = SenseId, Order = Order };
        if (await context.IsObjectDeleted(ReversalEntryId) || await context.IsObjectDeleted(SenseId)
            || await context.GetObjectsReferencing(ReversalEntryId).OfType<ReversalLink>()
                .AnyAsync(l => l.Id != EntityId && l.ReversalEntryId == ReversalEntryId && l.SenseId == SenseId))
        {
            link.DeletedAt = commit.DateTime;
        }
        return link;
    }
}
