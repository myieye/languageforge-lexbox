using LcmCrdt.Changes;
using SIL.Harmony.Changes;

namespace LcmCrdt.Merging;

/// <summary>
/// The custom field texts of a merge, written like its other texts: as edits inside its change, from what their author has. What replays the merge knows nothing of them.
/// Those of the merged ones are added to those of the remaining one, unless the caller chose others. Only texts that become different are written, and those that the user chose instead of adding the others.
/// </summary>
internal class CustomTextMerge(IEnumerable<CustomFieldDefinition> fields)
{
    private readonly Dictionary<Guid, CustomFieldDefinition> _fields = fields.Where(f => f.IsText).ToDictionary(f => f.Id);

    /// <param name="senses">of both entries as they are now, those of the target first</param>
    public IEnumerable<IChange> MergeEntries(Entry[] entries, IEnumerable<Sense> senses, Entry source, Entry target, Entry result, IReadOnlyDictionary<Guid, Guid>? combinedSenses, bool areChosen)
    {
        var (into, from) = (entries.First(e => e.Id == target.Id), entries.First(e => e.Id == source.Id));
        foreach (var change in Changes(into, [from], target, result, areChosen && source.CustomFields is not null)) yield return change;

        var byResult = senses.ToLookup(s => combinedSenses?.TryGetValue(s.Id, out var id) is true ? id : (Guid?)null);
        foreach (var sense in byResult[null])
        {
            var before = target.Senses.Concat(source.Senses).FirstOrDefault(s => s.Id == sense.Id);
            var after = before is null ? null : result.Senses.FirstOrDefault(s => s.Id == sense.Id);
            var sawAll = byResult[sense.Id].All(merged => target.Senses.Concat(source.Senses).Any(s => s.Id == merged.Id && s.CustomFields is not null));
            foreach (var change in Changes(sense, byResult[sense.Id], before, after, areChosen && sawAll)) yield return change;
        }
    }

    /// <param name="before">the remaining one as the user saw it</param>
    /// <param name="chosen">what the user made of that. A text that is the same as before wasn't chosen</param>
    /// <param name="areChosen">the user saw the texts of the merged ones too, so what isn't in <paramref name="chosen"/> goes</param>
    private IEnumerable<IChange> Changes<T>(T into, IEnumerable<T> merged, T? before, T? chosen, bool areChosen) where T : class, IObjectWithId, IHasCustomFields
    {
        var joined = into.CustomFields?.Copy() ?? new();
        if (before?.CustomFields is null || chosen?.CustomFields is null) areChosen = false;
        foreach (var other in merged)
        {
            foreach (var (fieldId, otherTexts) in other.CustomFields?.Texts ?? [])
            {
                if (_fields.TryGetValue(fieldId, out var field)) Join(joined, field, otherTexts);
            }
        }
        var texts = areChosen ? into.CustomFields?.Copy() ?? new() : joined;
        foreach (var (fieldId, ws, text) in CustomFieldValues.Diff(before?.CustomFields, chosen?.CustomFields))
        {
            if (_fields.TryGetValue(fieldId, out var field)) texts.SetText(field, ws, text);
        }
        var edits = CustomFieldValues.Diff(into.CustomFields ?? new(), texts);
        // Also a text that stays, when the user left out what the others had there. Without it, the sync takes the merge for one
        // that didn't know the field, and joins the texts after all: CrdtMergeApi.FindCustomTextsLeftBehind
        var leftOut = areChosen ? CustomFieldValues.Diff(joined, texts) : [];
        return Edits<T>(into.Id, edits.UnionBy(leftOut, t => (t.FieldId, t.Ws)));
    }

    /// <summary>What the merged one has and the remaining one doesn't: what to set there</summary>
    public CustomFieldText[] Missing<T>(T merged, T into) where T : class, IHasCustomFields
    {
        var texts = into.CustomFields?.Copy() ?? new();
        foreach (var (fieldId, mergedTexts) in merged.CustomFields?.Texts ?? [])
        {
            if (_fields.TryGetValue(fieldId, out var field)) Join(texts, field, mergedTexts);
        }
        return CustomFieldValues.Diff(into.CustomFields ?? new(), texts);
    }

    /// <summary>However the texts were joined: FieldWorks joins some with only a space</summary>
    public static bool HasWords<T>(T into, T merged, CustomFieldText missing) where T : class, IHasCustomFields =>
        merged.CustomFields!.Texts.GetValueOrDefault(missing.FieldId) is { } texts
        && into.CustomFields?.Texts.GetValueOrDefault(missing.FieldId) is { } own && own.TryGetValue(missing.Ws, out var ownText)
        && JoinedTexts.HasWords(ownText.GetPlainText(), (texts.TryGetValue(missing.Ws, out var text) ? text : texts.First().Value).GetPlainText());

    public static void Join(CustomFieldValues values, CustomFieldDefinition field, RichMultiString other)
    {
        var own = values.Texts.GetValueOrDefault(field.Id) ?? [];
        if (field.Type == CustomFieldType.SingleText && own.Count > 0 && other.Count > 0)
        {
            // There is room for only one. The file of a recording is still there without it, but a text would be gone
            if (JoinedTexts.IsRecording(own.First().Value) && !JoinedTexts.IsRecording(other.First().Value)) own = [];
            // It is the same text in any language
            else other = new() { [own.First().Key] = other.First().Value };
        }
        foreach (var (ws, text) in JoinedTexts.Join(own, other)) values.SetText(field, ws, text);
    }

    /// <summary>For an undo: each text that the merge changed, and nobody since</summary>
    /// <param name="stillMerged">others that were merged into it. What they have too stays</param>
    /// <param name="onlyMissing">only those that the merge took out</param>
    public IEnumerable<IChange> Revert<T>(T now, T old, T left, IReadOnlyCollection<T> merged, IReadOnlyCollection<T> stillMerged, bool onlyMissing = false) where T : class, IObjectWithId, IHasCustomFields
    {
        var texts = now.CustomFields?.Copy() ?? new();
        foreach (var field in _fields.Values)
        {
            var (nowTexts, oldTexts, leftTexts) = (Of(now), Of(old), Of(left));
            if (field.Type != CustomFieldType.SingleText) EntryMergeUndo.Revert(nowTexts, oldTexts, leftTexts, [.. merged.Select(Of)], onlyMissing);
            else if (!(onlyMissing && leftTexts.Count > 0) && (IsSame(nowTexts, leftTexts) || merged.Any(m => MergedTexts.HasInstead(Single(nowTexts), Single(Of(m)), Single(leftTexts))))) nowTexts = oldTexts;
            foreach (var other in stillMerged.Where(_ => field.Type != CustomFieldType.SingleText || nowTexts.Count == 0)) EntryMergeUndo.Keep(nowTexts, Of(now), Of(other));
            if (nowTexts.Count == 0) texts.Texts.Remove(field.Id);
            else texts.Texts[field.Id] = nowTexts;

            RichMultiString Of(T obj) => obj.CustomFields?.Texts.GetValueOrDefault(field.Id)?.Copy() ?? [];
        }
        return Edits<T>(now.Id, CustomFieldValues.Diff(now.CustomFields ?? new(), texts));

        static bool IsSame(RichMultiString a, RichMultiString b) => a.Count == b.Count && a.All(t => b.TryGetValue(t.Key, out var text) && text.Equals(t.Value));
        static string Single(RichMultiString texts) => texts.Count == 0 ? "" : texts.First().Value.GetPlainText();
    }

    private static IEnumerable<IChange> Edits<T>(Guid id, IEnumerable<CustomFieldText> texts) where T : class, IHasCustomFields =>
        texts.Select(t => new SetCustomFieldTextChange<T>(id, t.FieldId, t.Ws, t.Text));
}
