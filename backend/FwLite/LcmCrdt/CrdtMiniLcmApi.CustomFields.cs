using LcmCrdt.MiniLcmImp;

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

    public async Task SetCustomFieldTexts<T>(Guid entryId, Guid objectId, IReadOnlyList<CustomFieldText> texts) where T : class, IHasCustomFields
    {
        await customFieldApi.SetCustomFieldTexts<T>(objectId, texts);
    }

    /// <inheritdoc cref="CrdtCustomFieldApi.CollectTexts"/>
    public Task<T> CollectCustomFieldTexts<T>(Func<Task<T>> sync) => customFieldApi.CollectTexts(sync);
}
