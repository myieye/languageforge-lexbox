using LcmCrdt.Changes;
using LcmCrdt.Data;
using LcmCrdt.Harmony;
using LinqToDB.Async;
using SIL.Harmony.Changes;

namespace LcmCrdt.MiniLcmImp;

public class CrdtCustomFieldApi(MiniLcmRepositoryFactory repoFactory, HarmonyChangeWriter harmonyChangeWriter)
{
    public async IAsyncEnumerable<CustomFieldDefinition> GetCustomFieldDefinitions()
    {
        await using var repo = await repoFactory.CreateRepoAsync();
        await foreach (var definition in repo.CustomFieldDefinitions.AsAsyncEnumerable())
        {
            yield return definition;
        }
    }

    public async Task CreateCustomFieldDefinition(CustomFieldDefinition definition)
    {
        if (definition.Id != CustomFieldDefinition.MakeId(definition.Class, definition.Type, definition.Name))
            throw new ArgumentException($"The id {definition.Id} isn't the one that the class, type and name of the custom field make");
        await harmonyChangeWriter.AddChange(new CreateCustomFieldDefinitionChange(definition.Id,
            definition.Class,
            definition.Type,
            definition.Name,
            definition.Label,
            definition.Help,
            definition.WsSelector,
            definition.ValuesAreSynced));
    }

    public async Task UpdateCustomFieldDefinition(CustomFieldDefinition definition)
    {
        await harmonyChangeWriter.AddChange(new EditCustomFieldDefinitionChange(definition.Id,
            definition.Label,
            definition.Help,
            definition.WsSelector,
            definition.ValuesAreSynced));
    }

    public async Task DeleteCustomFieldDefinition(Guid id)
    {
        await harmonyChangeWriter.AddChange(new DeleteChange<CustomFieldDefinition>(id));
    }

    public async Task SetCustomFieldTexts<T>(Guid objectId, IReadOnlyList<CustomFieldText> texts) where T : class, IHasCustomFields
    {
        if (texts.Count == 0) return;
        await harmonyChangeWriter.AddChanges(texts.Select(t => new SetCustomFieldTextChange<T>(objectId, t.FieldId, t.Ws, t.Text)));
    }

    /// <summary>
    /// Values go in changes of their own, beside the one that creates the object: an older app would drop them from a change it knows.
    /// </summary>
    /// <param name="knownFields">Values of other fields are left out, because they wouldn't be applied</param>
    internal static IEnumerable<IChange> NewObjectChanges<T>(Guid objectId, T obj, IReadOnlySet<Guid> knownFields) where T : class, IHasCustomFields
    {
        return CustomFieldValues.All(obj.CustomFields)
            .Where(t => knownFields.Contains(t.FieldId))
            .Select(t => new SetCustomFieldTextChange<T>(objectId, t.FieldId, t.Ws, t.Text));
    }
}
