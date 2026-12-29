using MiniLcm.Validators;
using SIL.Harmony.Core;

namespace LcmCrdt.Changes.Entries;

/// <summary>The links from an entry to other entries. Links to whole entries must not make a loop.</summary>
internal static class EntryLinks
{
    public static LinkGraph.Link ToLink(this ComplexFormComponent c) =>
        new(c.ComplexFormEntryId, c.ComponentEntryId, c.ComponentSenseId is not null);

    public static ValueTask<bool> WouldCreateLoop(this IChangeContext context, LinkGraph.Link candidate)
    {
        return LinkGraph.WouldCreateLoop(candidate, LinksFrom, throughSenses: false);

        async IAsyncEnumerable<LinkGraph.Link> LinksFrom(Guid entryId)
        {
            await foreach (var o in context.GetObjectsReferencing(entryId))
            {
                if (o is ComplexFormComponent { DeletedAt: null } c && c.ComplexFormEntryId == entryId) yield return c.ToLink();
            }
        }
    }
}
