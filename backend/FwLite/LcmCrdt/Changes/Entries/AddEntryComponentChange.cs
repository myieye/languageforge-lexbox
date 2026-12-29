using System.Text.Json.Serialization;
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
        var componentEntry = await context.GetCurrent<Entry>(ComponentEntryId);
        Sense? componentSense = null;
        if (ComponentSenseId is not null)
            componentSense = await context.GetCurrent<Sense>(ComponentSenseId.Value);
        var shouldBeDeleted = (complexFormEntry is null or {DeletedAt: not null } ||
                               componentEntry is null or { DeletedAt: not null } ||
                               (ComponentSenseId.HasValue && componentSense?.DeletedAt is not null));
        // the author may not have known that the sense moved
        var followedSense = !shouldBeDeleted && componentSense is not null && componentSense.EntryId != ComponentEntryId;
        if (followedSense) componentEntry = await context.GetCurrent<Entry>(componentSense!.EntryId);
        var component = new ComplexFormComponent
        {
            Id = EntityId,
            Order = Order,
            ComplexFormEntryId = ComplexFormEntryId,
            ComplexFormHeadword = complexFormEntry?.Headword(),
            ComponentEntryId = followedSense ? componentSense!.EntryId : ComponentEntryId,
            ComponentHeadword = componentEntry?.Headword(),
            ComponentSenseId = ComponentSenseId,
            FollowedSenseFrom = followedSense ? ComponentEntryId : null,
            DeletedAt = shouldBeDeleted
                ? commit.DateTime
                : (DateTime?)null,
        };
        if (component.DeletedAt is null)
        {
            List<Guid> replacedLinks = [];
            if (await CreatesReferenceCycleOrDuplicate(component, context, replacedLinks))
                component.DeletedAt = commit.DateTime;
            else
                foreach (var linkId in replacedLinks) context.Emit(new DeleteChange<ComplexFormComponent>(linkId));
        }

        return component;
    }

    /// <param name="replaceable">
    /// Collects duplicates that only link this entry because their sense moved here from another one than the author of
    /// this link names, instead of counting them. Before links followed their sense, a sync recreated them: it added this
    /// link and then deleted the old one, so this one has to be the one that stays. An author who names the same entry
    /// didn't know about the move, and theirs is a duplicate like any other.
    /// </param>
    internal static async ValueTask<bool> CreatesReferenceCycleOrDuplicate(ComplexFormComponent parent,
        IChangeContext context,
        List<Guid>? replaceable = null)
    {
        if (parent.ComplexFormEntryId == parent.ComponentEntryId) return true;
        //used to avoid checking the same ComplexFormComponent multiple times
        HashSet<Guid> visited = [parent.Id];
        Queue<ComplexFormComponent> queue = new Queue<ComplexFormComponent>();
        queue.Enqueue(parent);
        while (queue.Count > 0)
        {
            var current = queue.Dequeue();
            if (current.ComplexFormEntryId == parent.ComponentEntryId) return true;
            await foreach (var o in context.GetObjectsReferencing(current.ComplexFormEntryId))
            {
                if (o is not ComplexFormComponent cfc) continue;
                if (cfc.DeletedAt is not null) continue;
                if (visited.Contains(cfc.Id)) continue;
                if (current == parent)
                {
                    var duplicate = cfc.ComplexFormEntryId == parent.ComplexFormEntryId &&
                                    cfc.ComponentEntryId == parent.ComponentEntryId &&
                                    cfc.ComponentSenseId == parent.ComponentSenseId;
                    if (duplicate && (replaceable is null || cfc.FollowedSenseFrom is not { } from || from == (parent.FollowedSenseFrom ?? parent.ComponentEntryId))) return true;
                    if (duplicate) replaceable!.Add(cfc.Id);
                }

                if (cfc.ComplexFormEntryId == parent.ComponentEntryId) return true;
                queue.Enqueue(cfc);
                visited.Add(cfc.Id);
            }
        }
        return false;
    }
}
