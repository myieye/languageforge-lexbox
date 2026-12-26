using FwDataMiniLcmBridge.Api;
using MiniLcm.Media;
using MiniLcm.Models;

namespace FwLiteProjectSync;

/// <summary>
/// Recordings and pictures whose files FieldWorks can't have yet, because the server knows no path for them.
/// Writing them to FwData is skipped (see ADR 0001), so FwData keeps what it had. If the snapshot said that FwData has them,
/// the next sync would take them for deleted in FieldWorks.
/// </summary>
internal static class UnresolvedMedia
{
    /// <summary>
    /// Replaces them with what FwData has instead. So comparing with FwData finds no difference, and the first sync that can resolve one writes it.
    /// An object that FwData doesn't have is left as it is.
    /// </summary>
    public static void UseFwDataValues(IEnumerable<Entry> crdtEntries, IEnumerable<Entry> fwDataEntries, FwDataMiniLcmApi fwDataApi) =>
        UseFwDataValues(crdtEntries, fwDataEntries, fwDataApi, onlyMissing: null);

    /// <summary>
    /// For snapshots that were made without <see cref="UseFwDataValues(Entry[], FwDataMiniLcmApi)"/>: from before it existed, or from the CRDT alone.
    /// What was never uploaded can't have been in FwData, so nobody deleted it there.
    /// If FwData has something else, that may be newer, so it's left to win.
    /// </summary>
    public static void RemoveNeverUploaded(IEnumerable<Entry> snapshotEntries, IEnumerable<Entry> fwDataEntries, FwDataMiniLcmApi fwDataApi, HashSet<Guid> neverUploaded)
    {
        if (neverUploaded.Count > 0) UseFwDataValues(snapshotEntries, fwDataEntries, fwDataApi, neverUploaded);
    }

    /// <param name="onlyMissing">If set, only replaces these files, and only where FwData has nothing</param>
    private static void UseFwDataValues(IEnumerable<Entry> crdtEntries, IEnumerable<Entry> fwDataEntries, FwDataMiniLcmApi fwDataApi, HashSet<Guid>? onlyMissing)
    {
        var fwDataObjects = fwDataEntries.SelectMany(WithParts).DistinctBy(o => o.Id).ToDictionary(o => o.Id);
        HashSet<Guid>? singleTextFields = null;
        foreach (var part in crdtEntries.SelectMany(WithParts))
        {
            if (!fwDataObjects.TryGetValue(part.Id, out var fwData)) continue;
            foreach (var (texts, fwDataTexts) in part.Texts.Zip(fwData.Texts)) UseFwDataValues(texts, fwDataTexts, fwDataApi, onlyMissing);
            foreach (var (texts, fwDataTexts) in part.RichTexts.Zip(fwData.RichTexts)) UseFwDataValues(texts, fwDataTexts, fwDataApi, onlyMissing);
            if (part.CustomFields is { } customFields && fwData.CustomFields is { } fwDataCustomFields && HasUnresolved(customFields, fwDataApi))
            {
                singleTextFields ??= fwDataApi.GetCustomFieldDefinitions().ToBlockingEnumerable().Where(f => f.Type == CustomFieldType.SingleText).Select(f => f.Id).ToHashSet();
                UseFwDataValues(customFields, fwDataCustomFields, singleTextFields, fwDataApi, onlyMissing);
            }
            if (part.Picture is { } picture && picture.MediaUri != fwData.Picture!.MediaUri && !fwDataApi.CanResolve(picture.MediaUri)
                && (onlyMissing is null || fwData.Picture.MediaUri == MediaUri.NotFound && onlyMissing.Contains(picture.MediaUri.FileId)))
                picture.MediaUri = fwData.Picture.MediaUri;
        }
    }

    /// <summary>For a snapshot of what has just been synced with <paramref name="fwDataApi"/></summary>
    public static async Task UseFwDataValues(Entry[] crdtEntries, FwDataMiniLcmApi fwDataApi)
    {
        var entries = crdtEntries.Where(e => WithParts(e).Any(part => HasUnresolved(part, fwDataApi))).ToArray();
        var fwDataEntries = new List<Entry>();
        foreach (var entry in entries)
        {
            if (await fwDataApi.GetEntry(entry.Id) is { } fwDataEntry) fwDataEntries.Add(fwDataEntry);
        }
        UseFwDataValues(entries, fwDataEntries, fwDataApi);
    }

    private static bool HasUnresolved(Part part, FwDataMiniLcmApi fwDataApi) =>
        part.Texts.SelectMany(t => t.Values).Any(t => IsUnresolved(t.Key, t.Value, fwDataApi))
        || part.RichTexts.SelectMany(t => t).Any(t => IsUnresolved(t.Key, t.Value, fwDataApi))
        || part.CustomFields is { } customFields && HasUnresolved(customFields, fwDataApi)
        || part.Picture is { } picture && !fwDataApi.CanResolve(picture.MediaUri);

    private static bool HasUnresolved(CustomFieldValues customFields, FwDataMiniLcmApi fwDataApi) =>
        customFields.Texts.Values.SelectMany(t => t).Any(t => IsUnresolved(t.Key, t.Value, fwDataApi));

    private static void UseFwDataValues(CustomFieldValues customFields, CustomFieldValues fwDataCustomFields, HashSet<Guid> singleTextFields, FwDataMiniLcmApi fwDataApi, HashSet<Guid>? onlyMissing)
    {
        foreach (var (fieldId, texts) in customFields.Texts.ToArray())
        {
            var fwDataTexts = fwDataCustomFields.Texts.GetValueOrDefault(fieldId) ?? [];
            // It has room for only one text
            var isTaken = singleTextFields.Contains(fieldId) && fwDataTexts.Count > 0;
            if (isTaken && onlyMissing is not null) continue;
            UseFwDataValues(texts, fwDataTexts, fwDataApi, onlyMissing);
            if (texts.Count > 0) continue;
            // The recording was to replace a text in another language, which FwData keeps until then
            if (isTaken) customFields.Texts[fieldId] = fwDataTexts.Copy();
            else customFields.Texts.Remove(fieldId);
        }
    }

    private static void UseFwDataValues(MultiString texts, MultiString fwDataTexts, FwDataMiniLcmApi fwDataApi, HashSet<Guid>? onlyMissing)
    {
        foreach (var (ws, text) in texts.Values.ToArray())
        {
            var hasFwDataText = fwDataTexts.Values.TryGetValue(ws, out var fwDataText);
            if (text == fwDataText || !IsUnresolved(ws, text, fwDataApi)) continue;
            if (onlyMissing is not null && (hasFwDataText || !onlyMissing.Contains(new MediaUri(text).FileId))) continue;
            if (hasFwDataText) texts[ws] = fwDataText!;
            else texts.Remove(ws);
        }
    }

    private static void UseFwDataValues(RichMultiString texts, RichMultiString fwDataTexts, FwDataMiniLcmApi fwDataApi, HashSet<Guid>? onlyMissing)
    {
        foreach (var (ws, text) in texts.ToArray())
        {
            var hasFwDataText = fwDataTexts.TryGetValue(ws, out var fwDataText);
            if (text.Equals(fwDataText) || !IsUnresolved(ws, text, fwDataApi)) continue;
            if (onlyMissing is not null && (hasFwDataText || !onlyMissing.Contains(new MediaUri(text.GetPlainText()).FileId))) continue;
            if (hasFwDataText) texts[ws] = fwDataText!.Copy();
            else texts.Remove(ws);
        }
    }

    private static bool IsUnresolved(WritingSystemId ws, string text, FwDataMiniLcmApi fwDataApi) =>
        ws.IsAudio && !string.IsNullOrEmpty(text) && !fwDataApi.CanResolve(new MediaUri(text));

    // With more spans it isn't a recording
    private static bool IsUnresolved(WritingSystemId ws, RichString text, FwDataMiniLcmApi fwDataApi) =>
        text.Spans.Count == 1 && IsUnresolved(ws, text.GetPlainText(), fwDataApi);

    private record Part(Guid Id, MultiString[] Texts, RichMultiString[] RichTexts, Picture? Picture = null, CustomFieldValues? CustomFields = null);

    private static IEnumerable<Part> WithParts(Entry entry)
    {
        yield return new(entry.Id, [entry.LexemeForm, entry.CitationForm], [entry.LiteralMeaning, entry.Note], CustomFields: entry.CustomFields);
        foreach (var sense in entry.Senses)
        {
            yield return new(sense.Id, [sense.Gloss], [sense.Definition], CustomFields: sense.CustomFields);
            foreach (var picture in sense.Pictures) yield return new(picture.Id, [], [picture.Caption], picture);
            foreach (var example in sense.ExampleSentences)
            {
                yield return new(example.Id, [], [example.Sentence], CustomFields: example.CustomFields);
                foreach (var translation in example.Translations) yield return new(translation.Id, [], [translation.Text]);
            }
        }
    }
}
