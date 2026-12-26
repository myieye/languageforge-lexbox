using MiniLcm.Models;

namespace FwDataMiniLcmBridge.Api;

// Not read or written yet: entries come back with null CustomFields, which the sync takes as "not known"
public partial class FwDataMiniLcmApi
{
    public IAsyncEnumerable<CustomFieldDefinition> GetCustomFieldDefinitions() => throw CustomFieldsNotSupported();
    public Task CreateCustomFieldDefinition(CustomFieldDefinition definition) => throw CustomFieldsNotSupported();
    public Task UpdateCustomFieldDefinition(CustomFieldDefinition definition) => throw CustomFieldsNotSupported();
    public Task DeleteCustomFieldDefinition(Guid id) => throw CustomFieldsNotSupported();
    public Task SetCustomFieldTexts<T>(Guid entryId, Guid objectId, IReadOnlyList<CustomFieldText> texts) where T : class, IHasCustomFields => throw CustomFieldsNotSupported();

    private static NotSupportedException CustomFieldsNotSupported() => new("Custom fields of FieldWorks projects are not supported yet");
}
