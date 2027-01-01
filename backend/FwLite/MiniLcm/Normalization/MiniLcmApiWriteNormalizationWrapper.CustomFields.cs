using MiniLcm.Models;

namespace MiniLcm.Normalization;

public partial class MiniLcmApiWriteNormalizationWrapper
{
    // Definitions are copies of FieldWorks's, and the name is part of the id
    public Task CreateCustomFieldDefinition(CustomFieldDefinition definition)
    {
        return _api.CreateCustomFieldDefinition(definition);
    }

    public Task UpdateCustomFieldDefinition(CustomFieldDefinition definition)
    {
        return _api.UpdateCustomFieldDefinition(definition);
    }

    public Task DeleteCustomFieldDefinition(Guid id)
    {
        return _api.DeleteCustomFieldDefinition(id);
    }

    public Task SetCustomFieldTexts<T>(Guid entryId, Guid objectId, IReadOnlyList<CustomFieldText> texts) where T : class, IHasCustomFields
    {
        return _api.SetCustomFieldTexts<T>(entryId, objectId, [.. texts.Select(t => t with { Text = StringNormalizer.Normalize(t.Text) })]);
    }

    private static CustomFieldValues? NormalizeCustomFields(CustomFieldValues? values)
    {
        if (values is null) return null;
        return new CustomFieldValues { Texts = values.Texts.ToDictionary(t => t.Key, t => StringNormalizer.Normalize(t.Value)) };
    }
}
