using MiniLcm.Models;

namespace MiniLcm;

public partial interface IMiniLcmWriteApi
{
    // Only for the sync and the import: FieldWorks owns the custom fields. A field changed or deleted on this side
    // is not a wish to change FieldWorks, and the next sync would take the values out of FieldWorks.
    // MiniLcmApiValidationWrapper refuses these for everyone else.
    Task CreateCustomFieldDefinition(CustomFieldDefinition definition);
    /// <summary>Changes the label, help, writing system choice and whether the values are synced. The rest is part of the id</summary>
    Task UpdateCustomFieldDefinition(CustomFieldDefinition definition);
    /// <summary>Deletes the values too</summary>
    Task DeleteCustomFieldDefinition(Guid id);

    /// <summary>
    /// Sets or clears texts in custom fields of one entry, sense or example sentence.
    /// Like the Submit methods it doesn't fail when the object is deleted.
    /// </summary>
    /// <param name="entryId">The entry it belongs to</param>
    /// <param name="objectId">The entry, sense or example sentence</param>
    Task SetCustomFieldTexts<T>(Guid entryId, Guid objectId, IReadOnlyList<CustomFieldText> texts) where T : class, IHasCustomFields;
}
