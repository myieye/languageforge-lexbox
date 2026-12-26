using System.Globalization;
using MiniLcm.Models;

namespace FwLiteProjectSync;

/// <summary>
/// When one side merged two entries or senses, the other one can have changed their texts since the last sync.
/// The merge knows only the old ones, so what was written would be gone on both sides. Headwords aren't carried over: FieldWorks keeps the form of the merged entry.
/// </summary>
internal static class MergedTexts
{
    private const string Separator = "; ";

    /// <summary>The same entry or sense at the last sync, and as it is on the side that didn't merge it</summary>
    public record struct Edit<T>(T Before, T Now);

    /// <summary>The entry or sense that stays: at the last sync, on the side that merged, and as the first diff gets it, which is changed here</summary>
    public record struct Target<T>(T Before, T Merged, T FwData);

    /// <param name="singleTextFields">Custom fields with room for one text, whatever its language</param>
    /// <returns>whether anything was carried over</returns>
    public static bool CarryOver(Edit<Entry> edit, Target<Entry> into, IReadOnlySet<Guid> singleTextFields)
    {
        return CarryOver(edit.Before.Note, edit.Now.Note, into.Before.Note, into.Merged.Note, into.FwData.Note)
            | CarryOver(edit.Before.LiteralMeaning, edit.Now.LiteralMeaning, into.Before.LiteralMeaning, into.Merged.LiteralMeaning, into.FwData.LiteralMeaning)
            | CarryOverCustomFields(edit.Before, edit.Now, into.Before, into.Merged, into.FwData, singleTextFields);
    }

    /// <inheritdoc cref="CarryOver(Edit{Entry}, Target{Entry}, IReadOnlySet{Guid})"/>
    public static bool CarryOver(Edit<Sense> edit, Target<Sense> into, IReadOnlySet<Guid> singleTextFields)
    {
        return CarryOver(edit.Before.Gloss, edit.Now.Gloss, into.Before.Gloss, into.Merged.Gloss, into.FwData.Gloss)
            | CarryOver(edit.Before.Definition, edit.Now.Definition, into.Before.Definition, into.Merged.Definition, into.FwData.Definition)
            | CarryOverCustomFields(edit.Before, edit.Now, into.Before, into.Merged, into.FwData, singleTextFields);
    }

    private static bool CarryOver(MultiString editBefore, MultiString editNow, MultiString before, MultiString merged, MultiString fwData)
    {
        var isChanged = false;
        foreach (var (ws, text) in editNow.Values)
        {
            if (string.IsNullOrEmpty(text) || text == Text(editBefore)) continue;
            // What FieldWorks changed in the one that stays wins as always
            var current = Text(fwData) == Text(before) ? Text(merged) : Text(fwData);
            if (Join(current, Text(editBefore), text, Text(before), ReferenceEquals(editBefore, before), ws.IsAudio) is not { } joined) continue;
            fwData[ws] = joined;
            isChanged = true;

            string? Text(MultiString texts) => texts.Values.TryGetValue(ws, out var value) ? value : null;
        }
        return isChanged;
    }

    private static bool CarryOverCustomFields(IHasCustomFields editBefore, IHasCustomFields editNow, IHasCustomFields before, IHasCustomFields merged, IHasCustomFields fwData, IReadOnlySet<Guid> singleTextFields)
    {
        // Null is "not known"
        if (editBefore.CustomFields is not { } oldValues || editNow.CustomFields is not { } newValues || before.CustomFields is not { } beforeValues
            || merged.CustomFields is not { } mergedValues || fwData.CustomFields is not { } fwDataValues) return false;
        var isChanged = false;
        foreach (var fieldId in newValues.Texts.Keys)
        {
            var isSingle = singleTextFields.Contains(fieldId);
            var texts = Of(fwDataValues);
            if (!CarryOver(Of(oldValues), Of(newValues), Of(beforeValues), Of(mergedValues), texts, ReferenceEquals(editBefore, before))) continue;
            Store(fwDataValues, fieldId, texts, isSingle);
            isChanged = true;

            RichMultiString Of(CustomFieldValues values) => TextsOf(values, fieldId, isSingle);
        }
        return isChanged;
    }

    /// <summary>
    /// FieldWorks joins the custom texts of merged entries and senses, and a merge in FW Lite doesn't know them. So FW Lite gets what FieldWorks has now,
    /// with what somebody changed in FW Lite since the last sync.
    /// </summary>
    /// <param name="fwDataBefore">before FieldWorks merged</param>
    /// <param name="fwDataNow">after it did</param>
    /// <param name="firstDiff">as FW Lite was told that it is in FieldWorks. What differs from that was changed in FW Lite</param>
    /// <param name="crdt">as it is in FW Lite now</param>
    /// <param name="edits">those that were merged into it: at the last sync, and as FW Lite had them when it merged</param>
    /// <returns>null if the custom texts weren't read</returns>
    public static CustomFieldValues? CustomFieldsAfterMerge<T>(T fwDataBefore, T fwDataNow, T firstDiff, T crdt, IReadOnlyCollection<Edit<T>> edits, IReadOnlySet<Guid> singleTextFields)
        where T : IHasCustomFields
    {
        if (fwDataBefore.CustomFields is not { } oldValues || fwDataNow.CustomFields is not { } newValues || crdt.CustomFields is not { } crdtValues) return null;
        var result = crdtValues.Copy();
        foreach (var fieldId in newValues.Texts.Keys.Union(edits.SelectMany(e => e.Now.CustomFields?.Texts.Keys ?? Enumerable.Empty<Guid>())).ToArray())
        {
            var isSingle = singleTextFields.Contains(fieldId);
            var (old, crdtTexts, told, joined) = (Of(oldValues), Of(crdtValues), Of(firstDiff.CustomFields ?? oldValues), Of(newValues));
            // Only what the merge changed. The rest is compared as always
            var texts = crdtTexts.Copy();
            foreach (var (ws, text) in joined)
            {
                var before = Text(old);
                // FieldWorks joins the names of two recordings, which leads to neither. Then FW Lite's own goes back to FieldWorks
                if (text.Equals(before) || (before is { IsEmpty: false } && IsRecording(before))) continue;
                texts[ws] = text;
                if (Text(crdtTexts) is { IsEmpty: false } edited && !edited.Equals(Text(told)))
                    texts[ws] = Joined(text, before, edited, null, isOwn: before is { IsEmpty: false }) ?? text;

                RichString? Text(RichMultiString values) => values.TryGetValue(ws, out var value) ? value : null;
            }
            foreach (var edit in edits)
            {
                if (edit.Before.CustomFields is not { } snapshotValues || edit.Now.CustomFields is not { } editedValues) continue;
                CarryOver(Of(snapshotValues), Of(editedValues), [], texts, texts, isOwn: false);
            }
            Store(result, fieldId, texts, isSingle);

            RichMultiString Of(CustomFieldValues values) => TextsOf(values, fieldId, isSingle);
        }
        return result;
    }

    /// <summary>A copy. A single text is under the same key for everyone, because its language can differ and it is still the same text</summary>
    private static RichMultiString TextsOf(CustomFieldValues values, Guid fieldId, bool isSingle)
    {
        if (values.Texts.GetValueOrDefault(fieldId) is not { Count: > 0 } texts) return [];
        return isSingle ? new() { [SingleTextKey] = texts.First().Value.Copy() } : texts.Copy();
    }

    private static readonly WritingSystemId SingleTextKey = "en";

    private static void Store(CustomFieldValues values, Guid fieldId, RichMultiString texts, bool isSingle)
    {
        if (texts.Count == 0) values.Texts.Remove(fieldId);
        else values.Texts[fieldId] = isSingle ? new() { [texts.First().Value.Spans[0].Ws] = texts.First().Value } : texts;
    }

    private static bool CarryOver(RichMultiString editBefore, RichMultiString editNow, RichMultiString before, RichMultiString merged, RichMultiString fwData) =>
        CarryOver(editBefore, editNow, before, merged, fwData, ReferenceEquals(editBefore, before));

    private static bool CarryOver(RichMultiString editBefore, RichMultiString editNow, RichMultiString before, RichMultiString merged, RichMultiString fwData, bool isOwn)
    {
        var isChanged = false;
        foreach (var (ws, text) in editNow)
        {
            if (text.IsEmpty || text.Equals(Value(editBefore))) continue;
            var current = Equals(Value(fwData), Value(before)) ? Value(merged) : Value(fwData);
            if (Joined(current, Value(editBefore), text, Value(before), isOwn) is not { } joined) continue;
            fwData[ws] = joined;
            isChanged = true;

            RichString? Value(RichMultiString texts) => texts.TryGetValue(ws, out var value) ? value : null;
        }
        return isChanged;
    }

    /// <summary>With more spans it is a text about one, see UnresolvedMedia</summary>
    private static bool IsRecording(RichString text) => text.Spans is [{ Ws.IsAudio: true }];

    /// <inheritdoc cref="Join"/>
    private static RichString? Joined(RichString? current, RichString? old, RichString edited, RichString? before, bool isOwn)
    {
        var joined = Join(current?.GetPlainText(), old?.GetPlainText(), edited.GetPlainText(), before?.GetPlainText(), isOwn, IsRecording(edited));
        if (joined is null) return null;
        if (joined == edited.GetPlainText()) return edited;
        if (current!.Spans.Count == 1 && edited.Spans.Count == 1 && current.Spans[0].Ws == edited.Spans[0].Ws) return new RichString([current.Spans[0] with { Text = joined }]);
        // Taking the old text out would be hard with formatting in it
        return new RichString([.. current.Spans, new RichSpan { Text = Separator, Ws = current.Spans[^1].Ws }, .. edited.Spans]);
    }

    /// <summary>
    /// In place of the old text where the merge kept that, otherwise after the rest.
    /// </summary>
    /// <param name="before">the text of the one that stays, at the last sync</param>
    /// <param name="isOwn">the edit is of the one that stays. Then it only counts where it became part of a joined text</param>
    /// <param name="isRecording">The text is the name of a file, so two of them can't be joined. The one that is there stays</param>
    /// <returns>null if nothing has to change</returns>
    private static string? Join(string? current, string? old, string edited, string? before, bool isOwn, bool isRecording)
    {
        if (string.IsNullOrEmpty(current)) return isOwn ? null : edited;
        if (isRecording && current != old) return null;
        // Also after a sync that was killed
        if (IndexOfPart(current, edited) >= 0) return null;
        if (isOwn && current == before) return null;
        var index = string.IsNullOrEmpty(old) ? -1 : IndexOfPart(current, old);
        // Both sides merged the two, and each joined the texts in its own way
        if (isOwn && index >= 0 && Parts(current.Remove(index, old!.Length)).All(part => HasWords(edited, part))) return edited;
        // The same text can have been in both
        if (index >= 0 && (isOwn || before is null || IndexOfPart(before, old!) < 0)) return current[..index] + edited + current[(index + old!.Length)..];
        return isOwn ? null : current + Separator + edited;
    }

    private static IEnumerable<string> Parts(string text) => text.Split(Separator).Select(part => part.Trim()).Where(part => part.Length > 0);

    /// <summary>However the user joined them. "cat" isn't in "cats"</summary>
    private static bool HasWords(string text, string words)
    {
        for (var i = text.IndexOf(words, StringComparison.Ordinal); i >= 0; i = text.IndexOf(words, i + 1, StringComparison.Ordinal))
        {
            var end = i + words.Length;
            if ((i == 0 || !IsInWord(text[i - 1])) && (end == text.Length || !IsInWord(text[end]))) return true;
        }
        return false;

        static bool IsInWord(char c) => char.IsLetterOrDigit(c) || char.IsSurrogate(c)
            || char.GetUnicodeCategory(c) is UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark;
    }

    private static int IndexOfPart(string text, string part)
    {
        var index = (Separator + text + Separator).IndexOf(Separator + part + Separator, StringComparison.Ordinal);
        if (index >= 0) return index;
        // FieldWorks joins some texts with only a space, the one that stays first
        if (text.StartsWith(part + " ", StringComparison.Ordinal)) return 0;
        return text.EndsWith(" " + part, StringComparison.Ordinal) ? text.Length - part.Length : -1;
    }
}
