using MiniLcm.Models;

namespace MiniLcm.SyncHelpers;

/// <summary>FieldWorks owns the custom fields, so this is only for copying its fields to FW Lite</summary>
public static class CustomFieldDefinitionSync
{
    public static async Task<int> Sync(CustomFieldDefinition[] before, CustomFieldDefinition[] after, IMiniLcmApi api)
    {
        return await DiffCollection.Diff(before, after, new CustomFieldDefinitionsDiffApi(api));
    }

    private class CustomFieldDefinitionsDiffApi(IMiniLcmApi api) : ObjectWithIdCollectionDiffApi<CustomFieldDefinition>
    {
        public override async Task<int> Add(CustomFieldDefinition definition)
        {
            await api.CreateCustomFieldDefinition(definition);
            return 1;
        }

        public override async Task<int> Remove(CustomFieldDefinition definition)
        {
            await api.DeleteCustomFieldDefinition(definition.Id);
            return 1;
        }

        public override async Task<int> Replace(CustomFieldDefinition before, CustomFieldDefinition after)
        {
            // The id is the same however the accents in the name are stored, and an update can't change the name
            if (before == after with { Name = before.Name }) return 0;
            await api.UpdateCustomFieldDefinition(after);
            return 1;
        }
    }
}
