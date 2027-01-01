using MiniLcm.Models;

namespace FwLiteProjectSync;

public partial class WriteIgnoringMiniLcmApi
{
    public Task CreateCustomFieldDefinition(CustomFieldDefinition definition)
    {
        return Task.CompletedTask;
    }

    public Task UpdateCustomFieldDefinition(CustomFieldDefinition definition)
    {
        return Task.CompletedTask;
    }

    public Task DeleteCustomFieldDefinition(Guid id)
    {
        return Task.CompletedTask;
    }

    public Task SetCustomFieldTexts<T>(Guid entryId, Guid objectId, IReadOnlyList<CustomFieldText> texts) where T : class, IHasCustomFields
    {
        return Task.CompletedTask;
    }
}
