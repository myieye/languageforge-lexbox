
using SIL.Harmony.Changes;
using SIL.Harmony.Core;
using SIL.Harmony.Entities;

namespace LcmCrdt.Changes;

public class SetCustomFieldNumberChange<T>(Guid entityId, Guid fieldId, decimal? number) : EditChange<T>(entityId), IPolyType where T : class, IHasCustomFields
{
    public static string TypeName => "SetCustomFieldNumber:" + typeof(T).Name;
    public Guid FieldId { get; } = fieldId;
    public decimal? Number { get; } = number;

    public override async ValueTask ApplyChange(T entity, IChangeContext context)
    {
        if (!await context.IsLiveField<T>(FieldId, "Integer")) return;
        var numbers = (entity.CustomFields ??= new()).Numbers ??= [];
        if (Number is { } value) numbers[FieldId] = value;
        else numbers.Remove(FieldId);
    }
}

/// <summary>One item at a time, so that what two people add both stays</summary>
public class SetCustomFieldItemChange<T>(Guid entityId, Guid fieldId, Guid itemId, bool present) : EditChange<T>(entityId), IPolyType where T : class, IHasCustomFields
{
    public static string TypeName => "SetCustomFieldItem:" + typeof(T).Name;
    public Guid FieldId { get; } = fieldId;
    public Guid ItemId { get; } = itemId;
    public bool Present { get; } = present;

    public override async ValueTask ApplyChange(T entity, IChangeContext context)
    {
        if (!await context.IsLiveField<T>(FieldId, "RC", "RS", "RA")) return;
        var fields = (entity.CustomFields ??= new()).Items ??= [];
        if (!fields.TryGetValue(FieldId, out var items)) fields[FieldId] = items = [];
        items.Remove(ItemId);
        if (Present) items.Add(ItemId);
        if (items.Count == 0) fields.Remove(FieldId);
    }
}

internal static class CustomFieldValueChangeContext
{
    public static async ValueTask<bool> IsLiveField<T>(this IChangeContext context, Guid fieldId, params string[] types) where T : IHasCustomFields =>
        (await context.GetSnapshot(fieldId))?.Entity.DbObject is CustomFieldDefinition { DeletedAt: null } field
        && types.Contains(field.Type) && field.Class == CustomFieldClass.Of<T>();
}
