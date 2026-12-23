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
        var complexFormEntry = await context.GetCurrent<Entry>(ComplexFormEntryId);
        Sense? componentSense = null;
        if (ComponentSenseId is not null)
            componentSense = await context.GetCurrent<Sense>(ComponentSenseId.Value);
        // Matches FwData, where a sense component's entry is always the sense's owner.
        var componentEntryId = componentSense?.EntryId ?? ComponentEntryId;
        var componentEntry = await context.GetCurrent<Entry>(componentEntryId);
        var shouldBeDeleted = (complexFormEntry is null or {DeletedAt: not null } ||
                               componentEntry is null or { DeletedAt: not null } ||
                               (ComponentSenseId.HasValue && componentSense?.DeletedAt is not null));
        var component = new ComplexFormComponent
        {
            Id = EntityId,
            Order = Order,
            ComplexFormEntryId = ComplexFormEntryId,
            ComplexFormHeadword = complexFormEntry?.Headword(),
            ComponentEntryId = componentEntryId,
            ComponentHeadword = componentEntry?.Headword(),
            ComponentSenseId = ComponentSenseId,
            DeletedAt = shouldBeDeleted
                ? commit.DateTime
                : (DateTime?)null,
        };
        if (component.DeletedAt is null && await CreatesLoopOrDuplicate(component, context))
        {
            component.DeletedAt = commit.DateTime;
        }

        return component;
    }

    private static async ValueTask<bool> CreatesLoopOrDuplicate(ComplexFormComponent component, IChangeContext context)
    {
        var isDuplicate = await ComponentsOf(component.ComplexFormEntryId).AnyAsync(c =>
            c.ComponentEntryId == component.ComponentEntryId && c.ComponentSenseId == component.ComponentSenseId);
        return isDuplicate || await LinkGraph.WouldCreateLoop(ToLink(component),
            entryId => ComponentsOf(entryId).Select(ToLink),
            throughSenses: false);

        IAsyncEnumerable<ComplexFormComponent> ComponentsOf(Guid entryId) => context.GetObjectsReferencing(entryId)
            .OfType<ComplexFormComponent>()
            .Where(c => c.DeletedAt is null && c.Id != component.Id && c.ComplexFormEntryId == entryId);

        static LinkGraph.Link ToLink(ComplexFormComponent c) =>
            new(c.ComplexFormEntryId, c.ComponentEntryId, c.ComponentSenseId is not null);
    }
}
