using SIL.Harmony;
using SIL.Harmony.Changes;
using SIL.Harmony.Core;
using SIL.Harmony.Entities;

namespace LcmCrdt.Changes;

/// <summary>Sets a custom field of the type Integer or GenDate, as the number that FieldWorks keeps. Null or 0 clears it</summary>
public class SetCustomFieldNumberChange<T>(Guid entityId, Guid fieldId, int? number) : EditChange<T>(entityId), IPolyType where T : class, IHasCustomFields
{
    public static string TypeName => "SetCustomFieldNumber:" + typeof(T).Name;

    public Guid FieldId { get; } = fieldId;
    public int? Number { get; } = number;

    public override async ValueTask ApplyChange(T entity, IChangeContext context)
    {
        // As in SetCustomFieldTextChange: an exception would stop every device from syncing
        if ((await context.GetSnapshot(FieldId))?.Entity.DbObject is not CustomFieldDefinition field) return;
        if (field.DeletedAt is not null || !field.IsNumber || field.Class != CustomFieldClass.Of<T>()) return;
        (entity.CustomFields ??= new()).SetNumber(FieldId, Number);
    }
}

/// <summary>
/// Takes list items out of a custom field and puts others in. Not the whole value, so that two people who add different items keep both.
/// In a field with room for one item, the one added last stays, and taking out an item that was replaced does nothing
/// </summary>
public class ChangeCustomFieldItemsChange<T>(Guid entityId, Guid fieldId, Guid[] add, Guid[] remove) : EditChange<T>(entityId), IPolyType where T : class, IHasCustomFields
{
    public static string TypeName => "ChangeCustomFieldItems:" + typeof(T).Name;

    public Guid FieldId { get; } = fieldId;
    public Guid[] Add { get; } = add;
    public Guid[] Remove { get; } = remove;

    public override async ValueTask ApplyChange(T entity, IChangeContext context)
    {
        if ((await context.GetSnapshot(FieldId))?.Entity.DbObject is not CustomFieldDefinition field) return;
        if (field.DeletedAt is not null || !field.HasItems || field.Class != CustomFieldClass.Of<T>()) return;
        var items = (entity.CustomFields?.Items?.GetValueOrDefault(FieldId) ?? []).Except(Remove).ToList();
        foreach (var id in Add)
        {
            // An item that was deleted, or never got here, would stay for good: deleting an item only takes it off what has it
            if (await context.GetSnapshot(id) is not { EntityIsDeleted: false }) continue;
            if (field.IsSingleItem) items.Clear();
            items.Add(id);
        }
        (entity.CustomFields ??= new()).SetItems(FieldId, items);
    }
}

public class CreateListItemChange(Guid entityId, Guid listId, Guid? parentId, MultiString name, MultiString abbreviation)
    : CreateChange<ListItem>(entityId), ISelfNamedType<CreateListItemChange>
{
    public Guid ListId { get; } = listId;
    public Guid? ParentId { get; } = parentId;
    public MultiString Name { get; } = name;
    public MultiString Abbreviation { get; } = abbreviation;

    public override async ValueTask<ListItem> NewEntity(Commit commit, IChangeContext context) => new()
    {
        Id = EntityId, ListId = ListId, Name = Name, Abbreviation = Abbreviation,
        ParentId = ParentId is { } parent && await context.IsObjectDeleted(parent) ? null : ParentId
    };
}

/// <summary>Carries all, like <see cref="EditCustomFieldDefinitionChange"/>: only the sync with FieldWorks writes it</summary>
public class EditListItemChange(Guid entityId, Guid listId, Guid? parentId, MultiString name, MultiString abbreviation)
    : EditChange<ListItem>(entityId), ISelfNamedType<EditListItemChange>
{
    public Guid ListId { get; } = listId;
    public Guid? ParentId { get; } = parentId;
    public MultiString Name { get; } = name;
    public MultiString Abbreviation { get; } = abbreviation;

    public override async ValueTask ApplyChange(ListItem entity, IChangeContext context)
    {
        entity.ListId = ListId;
        entity.ParentId = ParentId is { } parent && await context.IsObjectDeleted(parent) ? null : ParentId;
        entity.Name = Name;
        entity.Abbreviation = Abbreviation;
    }
}
