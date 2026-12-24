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
        var texts = changes.SelectMany(c => c.Texts.Where(t => t.Text is { IsEmpty: false }).Select(t => (c.Class, Text: t))).ToArray();
        if (texts.Length == 0) return;
        var fields = await ReadApi.GetCustomFieldDefinitions().ToDictionaryAsync(f => f.Id);
        foreach (var (@class, text) in texts)
        {
            if (!fields.TryGetValue(text.FieldId, out var field) || field.Class != @class)
                throw new ValidationException($"There is no custom field {text.FieldId} of {@class}. It may have been deleted in FieldWorks.");
            if (!field.IsText)
                throw new ValidationException($"The custom field {text.FieldId} doesn't hold text, but {field.Type}. It can only be changed in FieldWorks.");
            // FieldWorks stores no language beside the text, so the next sync would move it to that of its first run
            if (field.Type == CustomFieldType.SingleText && text.Text!.Spans[0].Ws != text.Ws)
                throw new ValidationException($"The text of the custom field {text.FieldId} starts in '{text.Text.Spans[0].Ws}', so it can't be set for '{text.Ws}'.");
        }
    }

    private Task ValidateNewCustomFieldTexts(Entry entry) => ValidateCustomFieldTexts(
        [(CustomFieldClass.Entry, CustomFieldValues.All(entry.CustomFields)), .. entry.Senses.SelectMany(NewTexts)]);

    private Task ValidateNewCustomFieldTexts(Sense sense) => ValidateCustomFieldTexts(NewTexts(sense));

    private Task ValidateNewCustomFieldTexts(ExampleSentence example) => ValidateCustomFieldTexts([NewTexts(example)]);

    private Task ValidateCustomFieldTextChanges(Entry before, Entry after) => ValidateCustomFieldTexts(
        [ChangedTexts(before, after), .. ChangedTexts(before.Senses, after.Senses)]);

    private Task ValidateCustomFieldTextChanges(Sense before, Sense after) => ValidateCustomFieldTexts(ChangedTexts([before], [after]));

    private Task ValidateCustomFieldTextChanges(ExampleSentence before, ExampleSentence after) => ValidateCustomFieldTexts([ChangedTexts(before, after)]);

    private static IEnumerable<(string, IReadOnlyList<CustomFieldText>)> NewTexts(Sense sense) =>
        [(CustomFieldClass.Sense, CustomFieldValues.All(sense.CustomFields)), .. sense.ExampleSentences.Select(NewTexts)];

    private static (string, IReadOnlyList<CustomFieldText>) NewTexts(ExampleSentence example) =>
        (CustomFieldClass.ExampleSentence, CustomFieldValues.All(example.CustomFields));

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
                yield return examplesBefore.TryGetValue(example.Id, out var beforeExample) ? ChangedTexts(beforeExample, example) : NewTexts(example);
        }
    }

    private static (string, IReadOnlyList<CustomFieldText>) ChangedTexts<T>(T before, T after) where T : class, IHasCustomFields
    {
        // Nothing would be written, because nobody knows what was there
        if (before.CustomFields is null && after.CustomFields is not null)
            throw new ValidationException("The custom fields are only in the new version. Send them in the old one too, or leave them out of both.");
        return (CustomFieldClass.Of<T>(), CustomFieldValues.Diff(before.CustomFields, after.CustomFields));
    }

    private static void ThrowIfPatchesCustomFields<T>(UpdateObjectInput<T> update) where T : class, IHasCustomFields
    {
        if (update.Patch.ChangesCustomFields())
            throw new ValidationException("Custom fields can't be changed with a JSON patch.");
    }
}
