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
            < LcmCrdtKernel.ComponentLinksModelVersion;
        var complexFormEntryId = await context.FollowMerges(ComplexFormEntryId);
        var complexFormEntry = await context.GetCurrent<Entry>(complexFormEntryId);
        Guid? componentSenseId = ComponentSenseId is null ? null : await context.FollowMerges(ComponentSenseId.Value);
        var componentSense = componentSenseId is null ? null : await context.GetCurrent<Sense>(componentSenseId.Value);
        // Matches FwData, where a sense component's entry is always the sense's owner.
        var componentEntryId = useOldRules && componentSenseId == ComponentSenseId ? null : componentSense?.EntryId;
        componentEntryId ??= await context.FollowMerges(ComponentEntryId);
        var componentEntry = await context.GetCurrent<Entry>(componentEntryId.Value);
        var shouldBeDeleted = (complexFormEntry is null or {DeletedAt: not null } ||
                               componentEntry is null or { DeletedAt: not null } ||
                               (componentSenseId.HasValue && componentSense?.DeletedAt is not null));
        var component = new ComplexFormComponent
        {
            Id = EntityId,
            Order = Order,
            ComplexFormEntryId = complexFormEntryId,
            ComplexFormHeadword = complexFormEntry?.Headword(),
            ComponentEntryId = componentEntryId.Value,
            ComponentHeadword = componentEntry?.Headword(),
            ComponentSenseId = componentSenseId,
            DeletedAt = shouldBeDeleted
                ? commit.DateTime
                : (DateTime?)null,
        };
        if (component.DeletedAt is null && await CreatesLoopOrDuplicate(component, context, useOldRules))
        {
            component.DeletedAt = commit.DateTime;
        }

        return component;
    }

    private static async ValueTask<bool> CreatesLoopOrDuplicate(ComplexFormComponent component, IChangeContext context, bool useOldRules)
    {
        if (await context.IsDuplicate(component) || await context.WouldCreateLoop(component.ToLink())) return true;
        // Old apps only saw components, but refused more loops of them
        return useOldRules && await LinkGraph.WouldCreateLoop(component.ToLink(),
            entryId => ComponentsOf(entryId).Select(c => c.ToLink()),
            throughSenses: true);

        IAsyncEnumerable<ComplexFormComponent> ComponentsOf(Guid entryId) => context.GetObjectsReferencing(entryId)
            .OfType<ComplexFormComponent>()
            .Where(c => c.DeletedAt is null && c.Id != component.Id && c.ComplexFormEntryId == entryId);
    }
}
