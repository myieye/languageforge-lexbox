using SIL.Harmony.Changes;

namespace LcmCrdt;

public partial class CrdtMiniLcmApi
{
    public IAsyncEnumerable<CustomFieldDefinition> GetCustomFieldDefinitions()
    {
        return customFieldApi.GetCustomFieldDefinitions();
    }

    public async Task CreateCustomFieldDefinition(CustomFieldDefinition definition)
    {
        await customFieldApi.CreateCustomFieldDefinition(definition);
    }

    public async Task UpdateCustomFieldDefinition(CustomFieldDefinition definition)
    {
        await customFieldApi.UpdateCustomFieldDefinition(definition);
    }

    public async Task DeleteCustomFieldDefinition(Guid id)
    {
        await customFieldApi.DeleteCustomFieldDefinition(id);
    }

    public IAsyncEnumerable<ListItem> GetListItems() => customFieldApi.GetListItems();

    /// <inheritdoc cref="CrdtCustomFieldApi.CopyFromFieldWorks"/>
    public async Task<IReadOnlyList<IChange>> CopyCustomFieldValues(IReadOnlyCollection<ListItem> items, IReadOnlyDictionary<Guid, CustomFieldValues> values)
    {
        return await customFieldApi.CopyFromFieldWorks(items, values);
    }

    public async Task SetCustomFieldTexts<T>(Guid entryId, Guid objectId, IReadOnlyList<CustomFieldText> texts) where T : class, IHasCustomFields
    {
        await customFieldApi.SetCustomFieldTexts<T>(objectId, texts);
    }
}
