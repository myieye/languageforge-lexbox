using System.Text;
using FluentValidation;
using MiniLcm.Exceptions;
using MiniLcm.Models;

namespace MiniLcm.Validators;

public partial class MiniLcmApiValidationWrapper
{
    public async Task<Allomorph> AddAllomorph(Guid entryId, Guid id, MultiString form, MorphTypeKind morphType)
    {
        // first, because Lite projects don't support them
        var existing = await ReadApi.GetAllomorphs(entryId).ToArrayAsync();
        var entry = await ReadApi.GetEntry(entryId) ?? throw NotFoundException.ForType<Entry>(entryId);
        if (id == Guid.Empty) throw new ValidationException("An allomorph needs an id");
        if (!entry.MorphType.AllomorphTypes(entry.Components.Count > 0).Contains(morphType))
            throw new ValidationException($"Cannot add an allomorph of type {morphType} to an entry of type {entry.MorphType}. Add it in FieldWorks instead.");
        await ValidateAllomorphForm(entry, form);
        if (existing.Any(a => a.MorphType == morphType && IsSameForm(a.Form, form)))
            throw new ValidationException("The entry already has this form with this morph type");
        return await _api.AddAllomorph(entryId, id, form, morphType);
    }

    private async Task ValidateAllomorphForm(Entry entry, MultiString form)
    {
        if (form.Values.Count == 0 || form.Values.Values.Any(string.IsNullOrWhiteSpace))
            throw new ValidationException("An allomorph needs a text, and none that is empty");
        var vernacular = (await ReadApi.GetWritingSystems()).Vernacular;
        var other = form.Values.Keys.FirstOrDefault(id => !vernacular.Any(ws => ws.WsId == id && !ws.IsAudio));
        if (other != default)
            throw new ValidationException($"An allomorph can't have text in '{other}', which isn't a vernacular writing system for text");
        // Without them, FieldWorks names the entry after its first allomorph and renumbers its homographs
        var main = vernacular[0].WsId;
        if (form.Values.ContainsKey(main) && string.IsNullOrEmpty(entry.LexemeForm[main]) && string.IsNullOrEmpty(entry.CitationForm[main]))
            throw new ValidationException("Fill in the lexeme form of the entry before adding allomorphs");
    }

    /// <summary>As in LibLCM: they share a text, and don't differ in any writing system both have.</summary>
    private static bool IsSameForm(MultiString a, MultiString b)
    {
        var shared = a.Values.Where(t => !string.IsNullOrEmpty(t.Value) && !string.IsNullOrEmpty(b[t.Key])).ToArray();
        return shared.Length > 0 && shared.All(t => t.Value.Normalize(NormalizationForm.FormD) == b[t.Key].Normalize(NormalizationForm.FormD));
    }
}
