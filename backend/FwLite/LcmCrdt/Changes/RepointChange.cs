using System.Text.Json.Serialization;
using LcmCrdt.Changes.Entries;
using SIL.Harmony.Changes;
using SIL.Harmony.Core;
using SIL.Harmony.Entities;

namespace LcmCrdt.Changes;

/// <summary>
/// Part of a merge: what points at one entry or sense points at another one instead.
/// Stays as it is when it points elsewhere by now, or when one of the two was deleted. So unlike a move it never deletes what it moves.
/// </summary>
/// <param name="order">the place among what the other one has already. Null leaves the order as it is</param>
public class RepointChange<T>(Guid entityId, Guid fromId, Guid intoId, double? order = null) : EditChange<T>(entityId), IPolyType
    where T : class, IRepointable
{
    public static string TypeName => "Repoint:" + typeof(T).Name;

    public Guid FromId { get; } = fromId;
    public Guid IntoId { get; } = intoId;
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public double? Order { get; } = order;

    public override async ValueTask ApplyChange(T entity, IChangeContext context)
    {
        if (entity.DeletedAt is not null) return;
        if (await context.GetSnapshot(FromId) is not { EntityIsDeleted: false } from) return;
        if (await context.GetSnapshot(await context.FollowMerges(IntoId)) is not { EntityIsDeleted: false } into) return;
        // An entry can't take the place of a sense
        if (into.EntityId == FromId || into.Entity.DbObject.GetType() != from.Entity.DbObject.GetType()) return;

        var isRepointed = entity switch
        {
            ComplexFormComponent component => await RepointLink(component, into.EntityId, context),
            Variant variant => await RepointLink(variant, into.EntityId, context),
            _ => entity.Repoint(FromId, into.EntityId)
        };
        if (isRepointed && Order is not null && entity is IOrderableNoId orderable) orderable.Order = Order.Value;
    }

    private async ValueTask<bool> RepointLink(ComplexFormComponent component, Guid intoId, IChangeContext context)
    {
        var before = (component.ComplexFormEntryId, component.ComponentEntryId, component.ComponentSenseId);
        if (!component.Repoint(FromId, intoId)) return false;
        component.ComponentEntryId = await EntryOf(component.ComponentSenseId, context) ?? component.ComponentEntryId;
        if (component.ComplexFormEntryId == component.ComponentEntryId || await context.IsDuplicate(component))
        {
            component.DeletedAt = context.Commit.DateTime;
        }
        else if (await context.WouldCreateLoop(component.ToLink()))
        {
            (component.ComplexFormEntryId, component.ComponentEntryId, component.ComponentSenseId) = before;
            return false;
        }
        component.ComplexFormHeadword = await Headword(component.ComplexFormEntryId, context);
        component.ComponentHeadword = await Headword(component.ComponentEntryId, context);
        return true;
    }

    private async ValueTask<bool> RepointLink(Variant variant, Guid intoId, IChangeContext context)
    {
        var before = variant.Key();
        if (!variant.Repoint(FromId, intoId)) return false;
        variant.MainEntryId = await EntryOf(variant.MainSenseId, context) ?? variant.MainEntryId;
        if (variant.VariantEntryId == variant.MainEntryId || await context.IsDuplicate(variant))
        {
            variant.DeletedAt = context.Commit.DateTime;
        }
        else if (await context.WouldCreateLoop(variant.ToLink()))
        {
            (variant.VariantEntryId, variant.MainEntryId, variant.MainSenseId) = before;
            return false;
        }
        variant.VariantHeadword = await Headword(variant.VariantEntryId, context);
        variant.MainHeadword = await Headword(variant.MainEntryId, context);
        return true;
    }

    private static async ValueTask<Guid?> EntryOf(Guid? senseId, IChangeContext context) =>
        senseId is null ? null : (await context.GetCurrent<Sense>(senseId.Value))?.EntryId;

    private static async ValueTask<string?> Headword(Guid entryId, IChangeContext context) =>
        (await context.GetCurrent<Entry>(entryId))?.Headword();
}
