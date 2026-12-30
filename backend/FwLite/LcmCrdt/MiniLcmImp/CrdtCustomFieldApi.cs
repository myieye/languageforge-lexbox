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

    public async IAsyncEnumerable<ListItem> GetListItems()
    {
        await using var repo = await repoFactory.CreateRepoAsync();
        await foreach (var item in repo.ListItems.AsAsyncEnumerable()) yield return item;
    }

    /// <summary>
    /// Makes FW Lite's numbers, dates and list items equal to FieldWorks'. Only for the sync with FieldWorks, which owns them.
    /// It compares with what is stored and not with the last sync, so nothing here can be taken for an edit made in FW Lite
    /// </summary>
    /// <param name="items">all items of the lists that fields use, parents before their children</param>
    /// <param name="values">by entry, sense or example sentence. Those without values can be left out</param>
    /// <returns>the changes that were needed</returns>
    internal async Task<IReadOnlyList<IChange>> CopyFromFieldWorks(IReadOnlyCollection<ListItem> items, IReadOnlyDictionary<Guid, CustomFieldValues> values)
    {
        await using var repo = await repoFactory.CreateRepoAsync();
        List<IChange> changes = [];
        var stored = (await AsyncExtensions.ToArrayAsync(repo.ListItems)).ToDictionary(i => i.Id);
        foreach (var item in items)
        {
            if (!stored.TryGetValue(item.Id, out var old)) changes.Add(new CreateListItemChange(item.Id, item.ListId, item.ParentId, item.Name, item.Abbreviation));
            else if (old.ListId != item.ListId || old.ParentId != item.ParentId || !AreSame(old.Name, item.Name) || !AreSame(old.Abbreviation, item.Abbreviation))
                changes.Add(new EditListItemChange(item.Id, item.ListId, item.ParentId, item.Name, item.Abbreviation));
        }
        var itemIds = items.Select(i => i.Id).ToHashSet();
        HashSet<Guid> deleted = [.. stored.Keys.Except(itemIds)];
        changes.AddRange(deleted.Select(id => new DeleteChange<ListItem>(id)));

        // One that FW Lite doesn't have can't be stored, and would be sent again at every sync
        itemIds.UnionWith(await AsyncExtensions.ToArrayAsync(repo.PartsOfSpeech.Select(o => o.Id)));
        itemIds.UnionWith(await AsyncExtensions.ToArrayAsync(repo.SemanticDomains.Select(o => o.Id)));
        itemIds.UnionWith(await AsyncExtensions.ToArrayAsync(repo.Publications.Select(o => o.Id)));
        itemIds.UnionWith(await AsyncExtensions.ToArrayAsync(repo.ComplexFormTypes.Select(o => o.Id)));
        itemIds.UnionWith(await AsyncExtensions.ToArrayAsync(repo.VariantTypes.Select(o => o.Id)));
        itemIds.UnionWith(await AsyncExtensions.ToArrayAsync(repo.MorphTypes.Select(o => o.Id)));
        var fields = await AsyncExtensions.ToArrayAsync(repo.CustomFieldDefinitions);
        await AddChanges(repo.Entries);
        await AddChanges(repo.Senses);
        await AddChanges(repo.ExampleSentences);
        if (changes.Count > 0) await harmonyChangeWriter.AddChanges(changes);
        return changes;

        static bool AreSame(MultiString one, MultiString other) => one.Values.Count == other.Values.Count && !one.Values.Except(other.Values).Any();

        async Task AddChanges<T>(IQueryable<T> objects) where T : class, IObjectWithId, IHasCustomFields
        {
            var ownFields = fields.Where(f => f.Class == CustomFieldClass.Of<T>() && (f.IsNumber || f.HasItems)).ToArray();
            if (ownFields.Length == 0) return;
            foreach (var obj in await AsyncExtensions.ToArrayAsync(objects.Select(o => new { o.Id, o.CustomFields })))
            {
                var actual = values.GetValueOrDefault(obj.Id);
                foreach (var field in ownFields)
                {
                    if (field.IsNumber)
                    {
                        var number = actual?.Numbers?.GetValueOrDefault(field.Id) ?? 0;
                        if (number != (obj.CustomFields?.Numbers?.GetValueOrDefault(field.Id) ?? 0))
                            changes.Add(new SetCustomFieldNumberChange<T>(obj.Id, field.Id, number == 0 ? null : number));
                        continue;
                    }
                    var before = (obj.CustomFields?.Items?.GetValueOrDefault(field.Id) ?? []).Except(deleted).ToArray();
                    var after = (actual?.Items?.GetValueOrDefault(field.Id) ?? []).Where(itemIds.Contains).ToArray();
                    if (!before.ToHashSet().SetEquals(after)) changes.Add(new ChangeCustomFieldItemsChange<T>(obj.Id, field.Id, [.. after.Except(before)], [.. before.Except(after)]));
                }
            }
        }
    }

    public async Task SetCustomFieldTexts<T>(Guid objectId, IReadOnlyList<CustomFieldText> texts) where T : class, IHasCustomFields
    {
        if (texts.Count == 0) return;
        await harmonyChangeWriter.AddChanges(texts.Select(t => new SetCustomFieldTextChange<T>(objectId, t.FieldId, t.Ws, t.Text)));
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
