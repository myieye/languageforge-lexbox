using System.Text.Json.Serialization;
using SIL.Harmony;
using SIL.Harmony.Changes;
using SIL.Harmony.Core;
using SIL.Harmony.Entities;

namespace LcmCrdt.Changes;

/// <summary>On a deleted field this brings it back, without values: they went when it was deleted</summary>
public class CreateCustomFieldDefinitionChange(
    Guid entityId,
    string @class,
    string type,
    string name,
    string label,
    string? help,
    int wsSelector,
    bool valuesAreSynced) : CreateChange<CustomFieldDefinition>(entityId), ISelfNamedType<CreateCustomFieldDefinitionChange>
{
    public string Class { get; } = @class;
    public string Type { get; } = type;
    public string Name { get; } = name;
    public string Label { get; } = label;
    public string? Help { get; } = help;
    public int WsSelector { get; } = wsSelector;
    public bool ValuesAreSynced { get; } = valuesAreSynced;

    public override ValueTask<CustomFieldDefinition> NewEntity(Commit commit, IChangeContext context)
    {
        return ValueTask.FromResult(new CustomFieldDefinition
        {
            Id = EntityId,
            Class = Class,
            Type = Type,
            Name = Name,
            Label = Label,
            Help = Help,
            WsSelector = WsSelector,
            ValuesAreSynced = ValuesAreSynced
        });
    }
}

/// <summary>
/// A member that is missing means unchanged, so that a later app can add one here without an older app emptying it: give a new one a type that
/// can be missing, and list the change again in a model version. For <see cref="Help"/> null is a value, the others are never null
/// </summary>
public class EditCustomFieldDefinitionChange(
    Guid entityId,
    string? label = null,
    Optional<string?> help = default,
    int? wsSelector = null,
    bool? valuesAreSynced = null) : EditChange<CustomFieldDefinition>(entityId), ISelfNamedType<EditCustomFieldDefinitionChange>
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? Label { get; } = label;
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public Optional<string?> Help { get; } = help;
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public int? WsSelector { get; } = wsSelector;
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public bool? ValuesAreSynced { get; } = valuesAreSynced;

    public override ValueTask ApplyChange(CustomFieldDefinition entity, IChangeContext context)
    {
        entity.Label = Label ?? entity.Label;
        entity.Help = Help.Or(entity.Help);
        entity.WsSelector = WsSelector ?? entity.WsSelector;
        entity.ValuesAreSynced = ValuesAreSynced ?? entity.ValuesAreSynced;
        return ValueTask.CompletedTask;
    }
}

public interface ISetCustomFieldTextChange
{
    Guid FieldId { get; }
}

/// <summary>Sets one custom field in one writing system. Null or empty text clears it</summary>
public class SetCustomFieldTextChange<T>(Guid entityId, Guid fieldId, WritingSystemId ws, RichString? text)
    : EditChange<T>(entityId), IPolyType, ISetCustomFieldTextChange where T : class, IHasCustomFields
{
    public static string TypeName => "SetCustomFieldText:" + typeof(T).Name;

    public Guid FieldId { get; } = fieldId;
    public WritingSystemId Ws { get; } = ws;
    public RichString? Text { get; } = text;

    public override async ValueTask ApplyChange(T entity, IChangeContext context)
    {
        // The field may be deleted, remade as another one, or never have been here. An exception would stop every device from syncing
        if ((await context.GetSnapshot(FieldId))?.Entity.DbObject is not CustomFieldDefinition field) return;
        if (field.DeletedAt is not null || !field.IsText || field.Class != CustomFieldClass.Of<T>()) return;
        (entity.CustomFields ??= new()).SetText(field, Ws, Text);
    }
}

internal static class CustomFieldChangeContext
{
    /// <summary>
    /// What a deleted object had, for the change that creates it again: a create change carries no custom fields,
    /// and an older app that restores a word doesn't send them separately either
    /// </summary>
    public static async ValueTask<CustomFieldValues?> CustomFieldsBeforeDelete<T>(this IChangeContext context, Guid entityId) where T : class, IHasCustomFields
    {
        return ((await context.GetSnapshot(entityId))?.Entity.DbObject as T)?.CustomFields?.Copy();
    }
}
