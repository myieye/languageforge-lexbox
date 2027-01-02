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
        return _api.SetCustomFieldTexts<T>(entryId, objectId, [.. texts.Select(t => t with { Text = NormalizeCustomText(t.Text) })]);
    }

    private static CustomFieldValues? NormalizeCustomFields(CustomFieldValues? values)
    {
        if (values is null) return null;
        return new CustomFieldValues { Texts = values.Texts.ToDictionary(t => t.Key, t => Normalize(t.Value)) };

        static RichMultiString Normalize(RichMultiString texts)
        {
            var normalized = new RichMultiString(texts.Count);
            foreach (var (ws, text) in texts) if (NormalizeCustomText(text) is { } value) normalized[ws] = value;
            return normalized;
        }
    }

    /// <summary>Some custom fields are names, of which FieldWorks loses a text of only a space: see <see cref="StringNormalizer.IsOnlySpace"/></summary>
    private static RichString? NormalizeCustomText(RichString? text) => StringNormalizer.IsOnlySpace(text?.GetPlainText()) ? null : StringNormalizer.Normalize(text);
}
