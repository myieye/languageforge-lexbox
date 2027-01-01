using Microsoft.Extensions.Logging;
using MiniLcm;
using MiniLcm.Models;
using MiniLcm.SyncHelpers;

namespace FwLiteProjectSync;

/// <summary>
/// What custom fields need beside the comparison of their values in <see cref="EntrySync"/>. FieldWorks owns the fields,
/// and a value that FW Lite can't store must never look like one that somebody cleared in FW Lite.
/// </summary>
/// <param name="lastTexts">By entry, sense or example sentence: the texts of the last sync</param>
internal class CustomFieldsSync(Dictionary<Guid, CustomFieldValues> lastTexts, HashSet<Guid> singleTextFields, ILogger logger)
{
    public IReadOnlySet<Guid> SingleTextFields => singleTextFields;

    /// <summary>
    /// Makes FW Lite's fields equal to FieldWorks', and prepares the snapshot for comparing the values.
    /// Has to run before anything is written to FwData, because it throws if syncing would delete texts there.
    /// </summary>
    public static async Task<(CustomFieldsSync Sync, int CrdtChanges)> Start(IMiniLcmApi crdtApi, IMiniLcmApi fwdataApi, ProjectSnapshot projectSnapshot, ILogger logger)
    {
        var fwDataFields = await fwdataApi.GetCustomFieldDefinitions().ToArrayAsync();
        var fwDataFieldIds = fwDataFields.Select(f => f.Id).ToHashSet();
        var crdtFields = await crdtApi.GetCustomFieldDefinitions().ToArrayAsync();

        // Nothing in the app can do that. The texts went with the field, but it comes back below, and then all of FieldWorks' texts are new.
        var lostInCrdt = (projectSnapshot.CustomFieldDefinitions ?? []).IntersectBy(fwDataFieldIds, f => f.Id).ExceptBy(crdtFields.Select(f => f.Id), f => f.Id).ToArray();
        if (lostInCrdt.Length > 0)
            logger.LogError("FW Lite lost the custom fields {Fields}, and gets them back from FieldWorks", Names(lostInCrdt));

        await StopIfFieldWorksNeverHadAField(crdtApi, crdtFields.ExceptBy(fwDataFieldIds, f => f.Id), projectSnapshot);

        // A field that FW Lite gets now is empty there, whatever the snapshot says, and one that FieldWorks deleted took its texts along
        var fieldsOnBothSides = crdtFields.Select(f => f.Id).Intersect(fwDataFieldIds).ToHashSet();
        var changes = await CustomFieldDefinitionSync.Sync(crdtFields, fwDataFields, crdtApi);

        crdtFields = await crdtApi.GetCustomFieldDefinitions().ToArrayAsync();
        if (!fwDataFieldIds.SetEquals(crdtFields.Select(f => f.Id)))
            throw new CustomFieldsDifferException($"Nothing was synced, because FieldWorks Lite has the custom fields {Names(crdtFields)}, but FieldWorks has {Names(fwDataFields)}. " +
                "Syncing would delete the texts in the fields that FieldWorks Lite doesn't have. Please ask a Lexbox admin for help.");

        var singleTextFields = fwDataFields.Where(f => f.Type == CustomFieldType.SingleText).Select(f => f.Id).ToHashSet();
        return (new(PrepareSnapshot(projectSnapshot.Entries, fieldsOnBothSides), singleTextFields, logger), changes);
    }

    /// <summary>
    /// A field that somebody deleted in FieldWorks is in the snapshot. One that isn't there either is newer than both, for example because
    /// an older backup was accepted after a project reset. FW Lite can't create it in FieldWorks, and deleting it would delete its texts for everyone.
    /// </summary>
    private static async Task StopIfFieldWorksNeverHadAField(IMiniLcmApi crdtApi, IEnumerable<CustomFieldDefinition> onlyInCrdt, ProjectSnapshot projectSnapshot)
    {
        // Older servers didn't record fields
        if (projectSnapshot.CustomFieldDefinitions is not { } lastFields) return;
        var unknown = onlyInCrdt.ExceptBy(lastFields.Select(f => f.Id), f => f.Id).ToArray();
        if (unknown.Length == 0) return;
        var fieldsWithTexts = await crdtApi.GetAllEntries().SelectMany(e => ObjectsWithCustomFields(e).ToAsyncEnumerable())
            .SelectMany(o => (o.Object.CustomFields?.Texts.Keys ?? Enumerable.Empty<Guid>()).ToAsyncEnumerable())
            .ToHashSetAsync();
        unknown = [.. unknown.Where(f => fieldsWithTexts.Contains(f.Id))];
        if (unknown.Length == 0) return;
        throw new CustomFieldsDifferException($"Nothing was synced, because FieldWorks doesn't have the custom fields {Names(unknown)}, and nobody deleted them there since the last sync. " +
            "Syncing would delete their texts in FieldWorks Lite. Create the fields again in FieldWorks with the same name and type, use Send/Receive, and sync again. Then the texts go back there.");
    }

    private static string Names(CustomFieldDefinition[] fields) => fields.Length == 0 ? "none" : string.Join(", ", fields.Select(f => $"'{f.Class}/{f.Type}/{f.Name}'"));

    private static Dictionary<Guid, CustomFieldValues> PrepareSnapshot(Entry[] entries, HashSet<Guid> fieldIds)
    {
        var texts = new Dictionary<Guid, CustomFieldValues>();
        foreach (var (id, obj) in entries.SelectMany(ObjectsWithCustomFields))
        {
            // From before custom fields were synced, so FW Lite had none, and all of FieldWorks' texts are new.
            // Anywhere else null means "not known", and nothing is synced.
            obj.CustomFields ??= new();
            foreach (var fieldId in obj.CustomFields.Texts.Keys.Except(fieldIds).ToArray()) obj.CustomFields.RemoveReference(fieldId);
            texts[id] = obj.CustomFields;
        }
        return texts;
    }

    /// <summary>
    /// Call this between the two halves of a sync. FW Lite now has everything that changed in FieldWorks. Where it differs from FieldWorks,
    /// somebody changed it in FW Lite, and so FieldWorks still has the text of the last sync. If it has another one, FW Lite didn't take it.
    /// That should never happen, but if it does, FieldWorks keeps its text.
    /// </summary>
    /// <param name="fwDataEntries">What the first half took as FieldWorks' entries, so with the merges that were made in FW Lite</param>
    public void KeepTextsThatCrdtDidNotTake(Entry[] fwDataEntries, Entry[] crdtEntries)
    {
        var crdtObjects = crdtEntries.SelectMany(ObjectsWithCustomFields).ToDictionary(o => o.Id, o => o.Object);
        foreach (var (id, fwDataObject) in fwDataEntries.SelectMany(ObjectsWithCustomFields))
        {
            if (fwDataObject.CustomFields is not { } fwDataTexts || crdtObjects.GetValueOrDefault(id)?.CustomFields is not { } crdtTexts) continue;
            foreach (var (fieldId, fwDataText) in fwDataTexts.Texts)
            {
                var crdtText = crdtTexts.Texts.GetValueOrDefault(fieldId) ?? [];
                var lastText = lastTexts.GetValueOrDefault(id)?.Texts.GetValueOrDefault(fieldId) ?? [];
                var notTaken = fwDataText.Where(t => !HasText(crdtText, t) && !HasText(lastText, t)).ToArray();
                if (notTaken.Length == 0) continue;
                logger.LogError("FW Lite didn't take {Count} texts of the custom field {FieldId} of {ObjectId} from FieldWorks", notTaken.Length, fieldId, id);
                // Another language would replace it
                if (singleTextFields.Contains(fieldId)) crdtText.Clear();
                foreach (var (ws, text) in notTaken) crdtText[ws] = text.Copy();
                crdtTexts.Texts[fieldId] = crdtText;
            }
        }
    }

    private static bool HasText(RichMultiString texts, KeyValuePair<WritingSystemId, RichString> text) =>
        texts.TryGetValue(text.Key, out var other) && other.Equals(text.Value);

    private static IEnumerable<(Guid Id, IHasCustomFields Object)> ObjectsWithCustomFields(Entry entry)
    {
        yield return (entry.Id, entry);
        foreach (var sense in entry.Senses)
        {
            yield return (sense.Id, sense);
            foreach (var example in sense.ExampleSentences) yield return (example.Id, example);
        }
    }
}
