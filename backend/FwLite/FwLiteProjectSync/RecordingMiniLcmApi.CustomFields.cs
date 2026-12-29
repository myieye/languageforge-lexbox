using MiniLcm.Models;

namespace FwLiteProjectSync;

public partial class RecordingMiniLcmApi
{
    public async Task CreateCustomFieldDefinition(CustomFieldDefinition definition)
    {
        RunRecords.Add(new RunRecord(nameof(CreateCustomFieldDefinition),
            $"Create custom field {definition.Class} {definition.Name} ({definition.Type}, {definition.Id})"));
        await _api.CreateCustomFieldDefinition(definition);
    }

    public async Task UpdateCustomFieldDefinition(CustomFieldDefinition definition)
    {
        RunRecords.Add(new RunRecord(nameof(UpdateCustomFieldDefinition),
            $"Update custom field {definition.Class} {definition.Name} ({definition.Id}), label {definition.Label}, list {definition.ListId} of {definition.DestinationClass}, values synced {definition.ValuesAreSynced}"));
        await _api.UpdateCustomFieldDefinition(definition);
    }

    public async Task DeleteCustomFieldDefinition(Guid id)
    {
        RunRecords.Add(new RunRecord(nameof(DeleteCustomFieldDefinition), $"Delete custom field {id}"));
        await _api.DeleteCustomFieldDefinition(id);
    }

    public async Task SetCustomFieldTexts<T>(Guid entryId, Guid objectId, IReadOnlyList<CustomFieldText> texts) where T : class, IHasCustomFields
    {
        RunRecords.Add(new RunRecord(nameof(SetCustomFieldTexts),
            $"Set custom fields of {typeof(T).Name} {objectId} in entry {entryId}: {string.Join(", ", texts.Select(t => $"{t.FieldId}/{t.Ws} = {OrNull(t.Text)}"))}"));
        await _api.SetCustomFieldTexts<T>(entryId, objectId, texts);
    }
}
