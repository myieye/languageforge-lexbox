using MiniLcm;
using MiniLcm.Models;

namespace MiniLcmWeb;

/// <summary>
/// Finds what an entry in a request refers to that the project doesn't have. FieldWorks projects fail on most of
/// these halfway through, while FW Lite projects drop them or save text that nobody sees and that can't sync to FieldWorks.
/// </summary>
internal static class EntryRequestCheck
{
    /// <param name="before">What it refers to is left alone, so an entry with an old fault can still be edited.</param>
    /// <returns>Null when there is no problem.</returns>
    public static async Task<string?> FindProblem(IMiniLcmApi api, Entry entry, Entry? before = null)
    {
        var usedIds = new HashSet<Guid>();
        foreach (var id in ObjectIds(entry))
        {
            if (id != default && !usedIds.Add(id)) return $"The id '{id}' is used more than once";
        }

        foreach (var ws in WritingSystemIds(entry).Except(before is null ? [] : WritingSystemIds(before)))
        {
            // Text saved under "default" is never shown, and FieldWorks projects fail on it
            if (ws == default || !await HasWritingSystem(api, ws)) return $"The project has no writing system '{ws.Code}'";
        }

        foreach (var id in PartOfSpeechIds(entry).Except(before is null ? [] : PartOfSpeechIds(before)))
        {
            if (await api.GetPartOfSpeech(id) is null) return $"The project has no part of speech '{id}'";
        }

        foreach (var id in Ids(entry.ComplexFormTypes).Except(Ids(before?.ComplexFormTypes)))
        {
            if (await api.GetComplexFormType(id) is null) return $"The project has no complex form type '{id}'";
        }

        foreach (var id in VariantTypeIds(entry).Except(before is null ? [] : VariantTypeIds(before)))
        {
            if (await api.GetVariantType(id) is null) return $"The project has no variant type '{id}'";
        }

        foreach (var id in Ids(entry.PublishIn).Except(Ids(before?.PublishIn)))
        {
            if (await api.GetPublication(id) is null) return $"The project has no publication '{id}'";
        }

        return null;
    }

    public static async Task<bool> HasWritingSystem(IMiniLcmApi api, WritingSystemId ws)
    {
        // FieldWorks lets any field use any of the project's writing systems
        return ws == default
               || await api.GetWritingSystem(ws, WritingSystemType.Vernacular) is not null
               || await api.GetWritingSystem(ws, WritingSystemType.Analysis) is not null;
    }

    private static IEnumerable<Guid> ObjectIds(Entry entry)
    {
        yield return entry.Id;
        foreach (var sense in entry.Senses)
        {
            yield return sense.Id;
            foreach (var example in sense.ExampleSentences)
            {
                yield return example.Id;
                foreach (var translation in example.Translations)
                {
                    // Translations from before they had ids all share this one
                    if (!Translation.IsMissingTranslationId(translation.Id)) yield return translation.Id;
                }
            }
            foreach (var picture in sense.Pictures) yield return picture.Id;
        }
    }

    private static IEnumerable<Guid> Ids<T>(IEnumerable<T>? objects) where T : IObjectWithId => objects?.Select(o => o.Id) ?? [];

    private static IEnumerable<Guid> PartOfSpeechIds(Entry entry) =>
        entry.Senses.Select(s => s.PartOfSpeechId ?? s.PartOfSpeech?.Id).OfType<Guid>();

    private static IEnumerable<Variant> VariantLinks(Entry entry) => entry.VariantOf.Concat(entry.Variants);

    private static IEnumerable<Guid> VariantTypeIds(Entry entry) => VariantLinks(entry).SelectMany(v => v.Types).Select(t => t.Id);

    private static IEnumerable<WritingSystemId> WritingSystemIds(Entry entry)
    {
        return
        [
            ..entry.LexemeForm.Values.Keys,
            ..entry.CitationForm.Values.Keys,
            ..Used(entry.LiteralMeaning),
            ..Used(entry.Note),
            ..VariantLinks(entry).SelectMany(v => Used(v.Comment)),
            ..entry.Senses.SelectMany(sense => (IEnumerable<WritingSystemId>)
            [
                ..sense.Gloss.Values.Keys,
                ..Used(sense.Definition),
                ..sense.Pictures.SelectMany(p => Used(p.Caption)),
                ..sense.ExampleSentences.SelectMany(example => (IEnumerable<WritingSystemId>)
                [
                    ..Used(example.Sentence),
                    ..Used(example.Reference),
                    ..example.Translations.SelectMany(t => Used(t.Text))
                ])
            ])
        ];
    }

    private static IEnumerable<WritingSystemId> Used(RichMultiString text) => text.Keys.Concat(text.Values.SelectMany(Used));
    private static IEnumerable<WritingSystemId> Used(RichString? text) => text?.Spans.Select(s => s.Ws) ?? [];
}
