using LcmCrdt.Changes;
using LcmCrdt.Data;
using LcmCrdt.Harmony;
using LinqToDB.Async;
using SIL.Harmony.Changes;

namespace LcmCrdt.MiniLcmImp;

/// <param name="Ids">Values of other fields are left out, because they wouldn't be applied</param>
/// <param name="BeforeDelete">By object id. Creating a deleted object again brings these texts back</param>
public record KnownCustomFields(IReadOnlySet<Guid> Ids, IReadOnlyDictionary<Guid, CustomFieldValues> BeforeDelete);

public class CrdtCustomFieldApi(MiniLcmRepositoryFactory repoFactory, HarmonyChangeWriter harmonyChangeWriter)
{
    public async IAsyncEnumerable<CustomFieldDefinition> GetCustomFieldDefinitions()
    {
        await using var repo = await repoFactory.CreateRepoAsync();
        await foreach (var definition in repo.CustomFieldDefinitions.OrderBy(f => f.Id).AsAsyncEnumerable())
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
            definition.DestinationClass,
            definition.ListId,
            definition.ValuesAreSynced));
    }

    public async Task UpdateCustomFieldDefinition(CustomFieldDefinition definition)
    {
        await harmonyChangeWriter.AddChange(new EditCustomFieldDefinitionChange(definition.Id,
            definition.Label,
            definition.Help,
            definition.WsSelector,
            definition.DestinationClass,
            definition.ListId,
            definition.ValuesAreSynced));
    }

    public async Task DeleteCustomFieldDefinition(Guid id)
    {
        await harmonyChangeWriter.AddChange(new DeleteChange<CustomFieldDefinition>(id));
    }

    private List<IChange>? _collected;

    public async Task SetCustomFieldTexts<T>(Guid objectId, IReadOnlyList<CustomFieldText> texts) where T : class, IHasCustomFields
    {
        if (texts.Count == 0) return;
        var changes = texts.Select(t => new SetCustomFieldTextChange<T>(objectId, t.FieldId, t.Ws, t.Text));
        if (_collected is null) await harmonyChangeWriter.AddChanges(changes);
        else _collected.AddRange(changes);
    }

    /// <summary>
    /// The first sync of a field can set a text in every word. The history keeps every commit for good, so here all texts that <paramref name="sync"/>
    /// sets share commits, which are written after it. If it fails, none are written, and the next sync finds them all again.
    /// </summary>
    public async Task<T> CollectTexts<T>(Func<Task<T>> sync)
    {
        List<IChange> collected = [];
        _collected = collected;
        T result;
        try
        {
            result = await sync();
        }
        finally
        {
            _collected = null;
        }
        await harmonyChangeWriter.AddChanges(collected);
        return result;
    }

    /// <summary>
    /// Values go in changes of their own, beside the one that creates the object: an older app would drop them from a change it knows.
    /// For a deleted object only what differs: the rest comes back by itself, and sending it could undo a newer edit from another device.
    /// </summary>
    internal static IEnumerable<IChange> NewObjectChanges<T>(Guid objectId, T obj, KnownCustomFields known) where T : class, IHasCustomFields
    {
        return CustomFieldValues.Diff(known.BeforeDelete.GetValueOrDefault(objectId) ?? new(), obj.CustomFields)
            .Where(t => known.Ids.Contains(t.FieldId))
            .Select(t => new SetCustomFieldTextChange<T>(objectId, t.FieldId, t.Ws, t.Text));
    }
}
