using LcmCrdt.Merging;
using MiniLcm.Models;

namespace FwLiteProjectSync;

/// <summary>
/// When one side merged two entries or senses, the other one can have changed their texts since the last sync.
/// The merge knows only the old ones, so what was written would be gone on both sides. Of headwords only recordings are carried over: FieldWorks keeps the form of the merged entry.
/// </summary>
internal static class MergedTexts
{
    private const string Separator = "; ";

    /// <summary>The same entry or sense at the last sync, and as it is on the other side</summary>
    /// <param name="IsMergedToo">Whether that side merged the two as well, in either direction</param>
    public record struct Edit<T>(T Before, T Now, bool IsMergedToo = false);

    /// <summary>The entry or sense that stays: at the last sync, on the side that merged, and as the first diff gets it, which is changed here</summary>
    public record struct Target<T>(T Before, T Merged, T FwData);

    /// <param name="singleTextFields">Custom fields with room for one text, whatever its language</param>
    /// <returns>whether anything was carried over</returns>
    public static bool CarryOver(Edit<Entry> edit, Target<Entry> into, IReadOnlySet<Guid> singleTextFields)
    {
        return CarryOver(edit.Before.Note, edit.Now.Note, into.Before.Note, into.Merged.Note, into.FwData.Note, edit.IsMergedToo)
            | CarryOver(edit.Before.LiteralMeaning, edit.Now.LiteralMeaning, into.Before.LiteralMeaning, into.Merged.LiteralMeaning, into.FwData.LiteralMeaning, edit.IsMergedToo)
            | CarryOver(edit.Before.LexemeForm, edit.Now.LexemeForm, into.Before.LexemeForm, into.Merged.LexemeForm, into.FwData.LexemeForm, edit.IsMergedToo, onlyRecordings: true)
            | CarryOver(edit.Before.CitationForm, edit.Now.CitationForm, into.Before.CitationForm, into.Merged.CitationForm, into.FwData.CitationForm, edit.IsMergedToo, onlyRecordings: true)
            | CarryOverCustomFields(edit.Before, edit.Now, into.Before, into.Merged, into.FwData, singleTextFields, edit.IsMergedToo);
    }

    /// <inheritdoc cref="CarryOver(Edit{Entry}, Target{Entry}, IReadOnlySet{Guid})"/>
    public static bool CarryOver(Edit<Sense> edit, Target<Sense> into, IReadOnlySet<Guid> singleTextFields)
    {
        return CarryOver(edit.Before.Gloss, edit.Now.Gloss, into.Before.Gloss, into.Merged.Gloss, into.FwData.Gloss, edit.IsMergedToo)
            | CarryOver(edit.Before.Definition, edit.Now.Definition, into.Before.Definition, into.Merged.Definition, into.FwData.Definition, edit.IsMergedToo)
            | CarryOverCustomFields(edit.Before, edit.Now, into.Before, into.Merged, into.FwData, singleTextFields, edit.IsMergedToo);
    }

    private static bool CarryOver(MultiString editBefore, MultiString editNow, MultiString before, MultiString merged, MultiString fwData, bool isMergedToo, bool onlyRecordings = false)
    {
        var isOwn = ReferenceEquals(editBefore, before);
        var isChanged = false;
        foreach (var (ws, text) in editNow.Values)
        {
            if (string.IsNullOrEmpty(text) || (onlyRecordings && !ws.IsAudio)) continue;
            var wasOverwritten = !isOwn && string.IsNullOrEmpty(Text(before)) && WasOverwritten(text, Text(merged), Text(fwData));
            if (text == Text(editBefore) && !wasOverwritten) continue;
            // What FieldWorks changed in the one that stays wins as always, unless that is this edit: then it has to find its place in what Lite chose
            var current = Text(fwData) == Text(before) || (isOwn && Text(fwData) == text && IsJoinedPart(Text(merged), Text(editBefore))) ? Text(merged) : Text(fwData);
            if (FindPlace(current, Text(editBefore), text, Text(before), isOwn, isMergedToo, ws.IsAudio) is not { } place) continue;
            fwData[ws] = current?[..place.Start] + (place.IsAfterTheRest ? Separator : "") + text + current?[place.End..];
            isChanged = true;

            string? Text(MultiString texts) => texts.Values.TryGetValue(ws, out var value) ? value : null;
        }
        return isChanged;
    }

    private static bool CarryOverCustomFields(IHasCustomFields editBefore, IHasCustomFields editNow, IHasCustomFields before, IHasCustomFields merged, IHasCustomFields fwData, IReadOnlySet<Guid> singleTextFields, bool isMergedToo)
    {
        // Null is "not known"
        if (editBefore.CustomFields is not { } oldValues || editNow.CustomFields is not { } newValues || before.CustomFields is not { } beforeValues
            || merged.CustomFields is not { } mergedValues || fwData.CustomFields is not { } fwDataValues) return false;
        var isChanged = false;
        foreach (var fieldId in newValues.Texts.Keys)
        {
            var isSingle = singleTextFields.Contains(fieldId);
            var texts = Of(fwDataValues);
            if (!CarryOver(Of(oldValues), Of(newValues), Of(beforeValues), Of(mergedValues), texts, ReferenceEquals(editBefore, before), isMergedToo)) continue;
            Store(fwDataValues, fieldId, texts, isSingle);
            isChanged = true;

            RichMultiString Of(CustomFieldValues values) => TextsOf(values, fieldId, isSingle);
        }
        return isChanged;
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

    private static bool CarryOver(RichMultiString editBefore, RichMultiString editNow, RichMultiString before, RichMultiString merged, RichMultiString fwData, bool isMergedToo) =>
        CarryOver(editBefore, editNow, before, merged, fwData, ReferenceEquals(editBefore, before), isMergedToo);

    private static bool CarryOver(RichMultiString editBefore, RichMultiString editNow, RichMultiString before, RichMultiString merged, RichMultiString fwData, bool isOwn, bool isMergedToo)
    {
        var isChanged = false;
        foreach (var (ws, text) in editNow)
        {
            if (text.IsEmpty) continue;
            // Where there is room for one, the merge puts a text in place of a recording
            var hadRoom = Value(before) is not { } textBefore || (EntryMerge.IsRecording(textBefore) && !EntryMerge.IsRecording(text));
            var wasOverwritten = !isOwn && hadRoom && WasOverwritten(text.GetPlainText(), Value(merged)?.GetPlainText(), Value(fwData)?.GetPlainText());
            if (text.Equals(Value(editBefore)) && !wasOverwritten) continue;
            var current = Equals(Value(fwData), Value(before)) || (isOwn && text.Equals(Value(fwData)) && IsJoinedPart(Value(merged)?.GetPlainText(), Value(editBefore)?.GetPlainText())) ? Value(merged) : Value(fwData);
            if (Joined(current, Value(editBefore), text, Value(before), isOwn, isMergedToo) is not { } joined) continue;
            fwData[ws] = joined;
            isChanged = true;

            RichString? Value(RichMultiString texts) => texts.TryGetValue(ws, out var value) ? value : null;
        }
        return isChanged;
    }

    /// <summary>
    /// The merge gave the text to the one that stays, which had none, and somebody wrote another one there on the other side. Nobody took this one out, so it must not go
    /// </summary>
    private static bool WasOverwritten(string text, string? merged, string? fwData) =>
        !string.IsNullOrEmpty(fwData) && fwData != merged && IsJoinedPart(merged, text);

    /// <inheritdoc cref="FindPlace"/>
    private static RichString? Joined(RichString? current, RichString? old, RichString edited, RichString? before, bool isOwn, bool isMergedToo)
    {
        // There is room for only one of them, see CustomTextMerge
        if (!isOwn && current is not null && EntryMerge.IsRecording(current) && !EntryMerge.IsRecording(edited)) return edited;
        var place = FindPlace(current?.GetPlainText(), old?.GetPlainText(), edited.GetPlainText(), before?.GetPlainText(), isOwn, isMergedToo, EntryMerge.IsRecording(edited));
        if (place is not { } found) return null;
        if (current is null || current.IsEmpty) return edited;
        RichSpan[] separator = found.IsAfterTheRest ? [new RichSpan { Text = Separator, Ws = current.Spans[^1].Ws }] : [];
        return new RichString([.. Part(0, found.Start), .. separator, .. edited.Spans, .. Part(found.End, int.MaxValue)]);

        IEnumerable<RichSpan> Part(int start, int end)
        {
            var spanStart = 0;
            foreach (var span in current.Spans)
            {
                var (from, to) = (Math.Max(start - spanStart, 0), Math.Min(end - spanStart, span.Text.Length));
                if (from < to) yield return span with { Text = span.Text[from..to] };
                spanStart += span.Text.Length;
            }
        }
    }

    /// <summary>What of the current text the edited one replaces</summary>
    private readonly record struct Place(int Start, int End)
    {
        public bool IsAfterTheRest => Start == End && Start > 0;
    }

    /// <summary>
    /// In place of the old text where the merge kept that, otherwise after the rest.
    /// </summary>
    /// <param name="before">the text of the one that stays, at the last sync</param>
    /// <param name="isOwn">the edit is of the one that stays. Then it only counts where it became part of a joined text</param>
    /// <param name="isRecording">The text is the name of a file, so two of them can't be joined. The one that is there stays</param>
    /// <returns>null if nothing has to change</returns>
    private static Place? FindPlace(string? current, string? old, string edited, string? before, bool isOwn, bool isMergedToo, bool isRecording)
    {
        if (string.IsNullOrEmpty(current)) return isOwn ? null : new(0, 0);
        if (isRecording && current != old) return null;
        // Also after a sync that was killed
        if (IndexOfPart(current, edited) >= 0) return null;
        if (isOwn && current == before) return null;
        var index = string.IsNullOrEmpty(old) ? -1 : IndexOfPart(current, old);
        // Each side joined the texts in its own way
        if ((isMergedToo || (!isOwn && string.IsNullOrEmpty(before))) && index >= 0 && Parts(current.Remove(index, old!.Length)).All(part => EntryMerge.HasWords(edited, part))) return new(0, current.Length);
        // The same text can have been in both
        if (index >= 0 && (isOwn || before is null || IndexOfPart(before, old!) < 0)) return new(index, index + old!.Length);
        return isOwn ? null : new(current.Length, current.Length);
    }

    private static IEnumerable<string> Parts(string text) => text.Split(Separator).Select(part => part.Trim()).Where(part => part.Length > 0);

    /// <summary>Whether each text is in the other ones, as after a merge</summary>
    public static bool HasAll(MultiString texts, MultiString others) =>
        others.Values.All(o => string.IsNullOrEmpty(o.Value) || (texts.Values.TryGetValue(o.Key, out var text) && Has(text, o.Value)));

    /// <inheritdoc cref="HasAll(MultiString, MultiString)"/>
    public static bool HasAll(RichMultiString texts, RichMultiString others) =>
        others.All(o => o.Value.IsEmpty || (texts.TryGetValue(o.Key, out var text) && Has(text.GetPlainText(), o.Value.GetPlainText())));

    private static bool Has(string text, string other) => text == other || EntryMerge.HasWords(text, other);

    /// <summary>Whether FieldWorks' own merge kept the custom texts</summary>
    /// <param name="singleTextFields">see <see cref="CarryOver(Edit{Entry}, Target{Entry}, IReadOnlySet{Guid})"/></param>
    /// <param name="droppedFields">Those whose texts FieldWorks loses when it merges</param>
    public static bool HasAll(IHasCustomFields into, IHasCustomFields merged, IReadOnlySet<Guid> singleTextFields, IReadOnlySet<Guid> droppedFields)
    {
        // Null is "not known"
        if (into.CustomFields is not { } texts || merged.CustomFields is not { } others) return true;
        return others.Texts.Keys.Where(id => !droppedFields.Contains(id))
            .All(id => HasAll(TextsOf(texts, id, singleTextFields.Contains(id)), TextsOf(others, id, singleTextFields.Contains(id))));
    }

    /// <summary>In a text that somebody chose, "cat" isn't a part of "cat food"</summary>
    private static bool IsJoinedPart(string? text, string? part) =>
        !string.IsNullOrEmpty(part) && (Separator + text + Separator).Contains(Separator + part + Separator, StringComparison.Ordinal);

    private static int IndexOfPart(string text, string part)
    {
        var index = (Separator + text + Separator).IndexOf(Separator + part + Separator, StringComparison.Ordinal);
        if (index >= 0) return index;
        // FieldWorks joins some texts with only a space, the one that stays first
        if (text.StartsWith(part + " ", StringComparison.Ordinal)) return 0;
        return text.EndsWith(" " + part, StringComparison.Ordinal) ? text.Length - part.Length : -1;
    }
}
