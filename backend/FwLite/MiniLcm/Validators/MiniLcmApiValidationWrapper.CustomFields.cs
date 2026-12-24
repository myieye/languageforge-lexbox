using FluentValidation;
using MiniLcm.Models;

namespace MiniLcm.Validators;

public partial class MiniLcmApiValidationWrapper
{
    public async Task CreateCustomFieldDefinition(CustomFieldDefinition definition)
    {
        ThrowIfNotSync();
        await _api.CreateCustomFieldDefinition(definition);
    }

    public async Task UpdateCustomFieldDefinition(CustomFieldDefinition definition)
    {
        ThrowIfNotSync();
        await _api.UpdateCustomFieldDefinition(definition);
    }

    public async Task DeleteCustomFieldDefinition(Guid id)
    {
        ThrowIfNotSync();
        await _api.DeleteCustomFieldDefinition(id);
    }

    public async Task SetCustomFieldTexts<T>(Guid entryId, Guid objectId, IReadOnlyList<CustomFieldText> texts) where T : class, IHasCustomFields
    {
        await ValidateCustomFieldTexts([(CustomFieldClass.Of<T>(), texts)]);
        await _api.SetCustomFieldTexts<T>(entryId, objectId, texts);
    }

    private void ThrowIfNotSync()
    {
        if (!isSync)
            throw new ValidationException("Custom fields can only be created, changed and deleted in FieldWorks. They come here with the next sync.");
    }

    private async Task ValidateCustomFieldTexts(IEnumerable<(string Class, IReadOnlyList<CustomFieldText> Texts)> changes)
    {
        // Clearing is always fine: the field may have been deleted in the meantime
        var changesWithText = changes.Where(c => c.Texts.Any(HasText)).ToArray();
        if (changesWithText.Length == 0) return;
        ValidateCustomFieldTexts(changesWithText, await ReadApi.GetCustomFieldDefinitions().ToDictionaryAsync(f => f.Id));
    }

    private static void ValidateCustomFieldTexts(IEnumerable<(string Class, IReadOnlyList<CustomFieldText> Texts)> changes, Dictionary<Guid, CustomFieldDefinition> fields)
    {
        foreach (var (@class, texts) in changes)
        foreach (var fieldTexts in texts.Where(HasText).GroupBy(t => t.FieldId))
        {
            var fieldId = fieldTexts.Key;
            if (!fields.TryGetValue(fieldId, out var field) || field.Class != @class)
                throw new ValidationException($"There is no custom field {fieldId} of {@class}. It may have been deleted in FieldWorks.");
            if (!field.IsText)
                throw new ValidationException($"The custom field {fieldId} doesn't hold text, but {field.Type}. It can only be changed in FieldWorks.");
            if (field.Type != CustomFieldType.SingleText) continue;
            if (fieldTexts.Count() > 1)
                throw new ValidationException($"The custom field {fieldId} holds only one text, but there are texts for {string.Join(", ", fieldTexts.Select(t => $"'{t.Ws}'"))}.");
            // FieldWorks stores no language beside the text, so the next sync would move it to that of its first run
            var text = fieldTexts.Single();
            if (text.Text!.Spans[0].Ws != text.Ws)
                throw new ValidationException($"The text of the custom field {fieldId} starts in '{text.Text.Spans[0].Ws}', so it can't be set for '{text.Ws}'.");
        }
    }

    private static bool HasText(CustomFieldText text) => text.Text is { IsEmpty: false };

    /// <returns>
    /// The object to create, without texts of fields that no longer exist: a word that is restored may have some, and they must not prevent it.
    /// The sync may not leave them out, or it would later take them for deleted.
    /// </returns>
    private async Task<T> ValidateNewCustomFieldTexts<T>(T obj) where T : class, IObjectWithId<T>, IHasCustomFields
    {
        if (!NewTexts(obj).Any(o => o.Texts.Any(HasText))) return obj;
        var fields = await ReadApi.GetCustomFieldDefinitions().ToDictionaryAsync(f => f.Id);
        if (!isSync && NewTexts(obj).Any(o => o.Texts.Any(t => !fields.ContainsKey(t.FieldId))))
        {
            obj = obj.Copy();
            foreach (var part in WithChildren(obj))
            foreach (var fieldId in part.CustomFields?.Texts.Keys.Except(fields.Keys).ToArray() ?? [])
                part.CustomFields!.RemoveReference(fieldId);
        }
        ValidateCustomFieldTexts(NewTexts(obj), fields);
        return obj;
    }

    private static IEnumerable<IHasCustomFields> WithChildren(IHasCustomFields obj) => obj switch
    {
        Entry entry => [entry, .. entry.Senses.SelectMany(WithChildren)],
        Sense sense => [sense, .. sense.ExampleSentences],
        _ => [obj]
    };

    private static IEnumerable<(string Class, IReadOnlyList<CustomFieldText> Texts)> NewTexts(IHasCustomFields obj) =>
        WithChildren(obj).Select(o => (CustomFieldClass.Of(o), (IReadOnlyList<CustomFieldText>)CustomFieldValues.All(o.CustomFields)));

    private Task ValidateCustomFieldTextChanges(Entry before, Entry after) => ValidateCustomFieldTexts(
        [ChangedTexts(before, after), .. ChangedTexts(before.Senses, after.Senses)]);

    private Task ValidateCustomFieldTextChanges(Sense before, Sense after) => ValidateCustomFieldTexts(ChangedTexts([before], [after]));

    private Task ValidateCustomFieldTextChanges(ExampleSentence before, ExampleSentence after) => ValidateCustomFieldTexts([ChangedTexts(before, after)]);

    private static IEnumerable<(string, IReadOnlyList<CustomFieldText>)> ChangedTexts(IEnumerable<Sense> before, IEnumerable<Sense> after)
    {
        var sensesBefore = before.DistinctBy(s => s.Id).ToDictionary(s => s.Id);
        var examplesBefore = sensesBefore.Values.SelectMany(s => s.ExampleSentences).DistinctBy(e => e.Id).ToDictionary(e => e.Id);
        foreach (var sense in after)
        {
            yield return sensesBefore.TryGetValue(sense.Id, out var beforeSense)
                ? ChangedTexts(beforeSense, sense)
                : (CustomFieldClass.Sense, CustomFieldValues.All(sense.CustomFields));
            foreach (var example in sense.ExampleSentences)
                yield return examplesBefore.TryGetValue(example.Id, out var beforeExample) ? ChangedTexts(beforeExample, example) : NewTexts(example).Single();
        }
    }

    private static (string, IReadOnlyList<CustomFieldText>) ChangedTexts<T>(T before, T after) where T : class, IHasCustomFields
    {
        // Nothing would be written, because nobody knows what was there
        if (before.CustomFields is null && after.CustomFields is not null)
            throw new ValidationException("The custom fields are only in the new version. Send them in the old one too, or leave them out of both.");
        var changedFields = CustomFieldValues.Diff(before.CustomFields, after.CustomFields).Where(HasText).Select(t => t.FieldId).ToHashSet();
        // Also the other languages of a changed field: a single text can't have a second one
        return (CustomFieldClass.Of<T>(), [.. CustomFieldValues.All(after.CustomFields).Where(t => changedFields.Contains(t.FieldId))]);
    }

    private static void ThrowIfPatchesCustomFields<T>(UpdateObjectInput<T> update) where T : class, IHasCustomFields
    {
        if (update.Patch.ChangesCustomFields())
            throw new ValidationException("Custom fields can't be changed with a JSON patch.");
    }
}
