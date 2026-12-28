using System.Text.Json.Serialization;
using MiniLcm.Validators;
using SIL.Harmony;
using SIL.Harmony.Changes;
using SIL.Harmony.Core;
using SIL.Harmony.Entities;

namespace LcmCrdt.Changes.Entries;

public class AddEntryComponentChange : CreateChange<ComplexFormComponent>, ISelfNamedType<AddEntryComponentChange>
{
    public double Order { get; }
    public Guid ComplexFormEntryId { get; }
    public Guid ComponentEntryId { get; }
    public Guid? ComponentSenseId { get; }

    [JsonConstructor]
    public AddEntryComponentChange(Guid entityId,
        double order,
        Guid complexFormEntryId,
        Guid componentEntryId,
        Guid? componentSenseId = null) : base(entityId)
    {
        Order = order;
        ComplexFormEntryId = complexFormEntryId;
        ComponentEntryId = componentEntryId;
        ComponentSenseId = componentSenseId;
    }

    public AddEntryComponentChange(ComplexFormComponent component) : this(component.MaybeId ?? Guid.NewGuid(),
        component.Order,
        component.ComplexFormEntryId,
        component.ComponentEntryId,
        component.ComponentSenseId)
    {
    }

    public override async ValueTask<ComplexFormComponent> NewEntity(Commit commit, IChangeContext context)
    {
        // Older links keep the rules they were added with: projects were edited and synced on top of the result, so replaying
        // them differently can drop a link that is live (e.g. as a duplicate of one that was then deleted), here and in FieldWorks.
        var useOldRules = commit.ChangeEntities.Single(c => ReferenceEquals(c.Change, this)).AuthoredModelVersion
            < LcmCrdtKernel.LinksModelVersion;
        var complexFormEntry = await context.GetCurrent<Entry>(ComplexFormEntryId);
        var componentSense = ComponentSenseId is null ? null : await context.GetCurrent<Sense>(ComponentSenseId.Value);
        // Matches FwData, where a sense component's entry is always the sense's owner. The author may not have known that it moved
        var componentEntryId = componentSense?.EntryId ?? ComponentEntryId;
        var componentEntry = await context.GetCurrent<Entry>(componentEntryId);
        var shouldBeDeleted = (complexFormEntry is null or {DeletedAt: not null } ||
                               componentEntry is null or { DeletedAt: not null } ||
                               (ComponentSenseId.HasValue && componentSense?.DeletedAt is not null) ||
                               (useOldRules && await context.IsObjectDeleted(ComponentEntryId)));
        var component = new ComplexFormComponent
        {
            Id = EntityId,
            Order = Order,
            ComplexFormEntryId = ComplexFormEntryId,
            ComplexFormHeadword = complexFormEntry?.Headword(),
            ComponentEntryId = componentEntryId,
            ComponentHeadword = componentEntry?.Headword(),
            ComponentSenseId = ComponentSenseId,
            FollowedSenseFrom = componentEntryId == ComponentEntryId ? null : ComponentEntryId,
            DeletedAt = shouldBeDeleted
                ? commit.DateTime
                : (DateTime?)null,
        };
        if (component.DeletedAt is not null) return component;

        var sameLinks = await ComponentsOf(ComplexFormEntryId, context)
            .Where(c => c.ComponentEntryId == componentEntryId && c.ComponentSenseId == ComponentSenseId)
            .ToArrayAsync();
        // A sync from before links followed their sense recreated them: it added this link, and then deleted the one that has
        // followed by now from another entry. So this one has to be the one that stays. An author who names that same entry
        // didn't know about the move, and theirs is a duplicate like any other
        if (sameLinks.Any(c => c.FollowedSenseFrom is null || c.FollowedSenseFrom == ComponentEntryId)
            || await WouldCreateLoop(component, useOldRules, context))
        {
            component.DeletedAt = commit.DateTime;
            return component;
        }
        foreach (var replaced in sameLinks) context.Emit(new DeleteChange<ComplexFormComponent>(replaced.Id));

        return component;
    }

    private async ValueTask<bool> WouldCreateLoop(ComplexFormComponent component, bool useOldRules, IChangeContext context)
    {
        if (!useOldRules) return await context.WouldCreateLoop(component.ToLink());
        // Old apps also refused loops through a sense, and saw every link under the entry it was added with
        if (await LinkGraph.WouldCreateLoop(new(ComplexFormEntryId, ComponentEntryId, ComponentSenseId is not null),
                entryId => ComponentsOf(entryId, context).Select(c => c.ToLink() with { ToEntryId = c.FollowedSenseFrom ?? c.ComponentEntryId }),
                throughSenses: true)) return true;
        // They didn't know variants. They could add a link to a sense that had moved into the complex form itself, and it may have left again
        return ComponentSenseId is null && await context.WouldCreateLoop(component.ToLink());
    }

    private IAsyncEnumerable<ComplexFormComponent> ComponentsOf(Guid entryId, IChangeContext context) =>
        context.GetObjectsReferencing(entryId)
            .OfType<ComplexFormComponent>()
            .Where(c => c.DeletedAt is null && c.Id != EntityId && c.ComplexFormEntryId == entryId);
}
