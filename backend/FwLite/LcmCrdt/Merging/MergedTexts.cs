using MiniLcm.Models;

namespace LcmCrdt.Merging;

/// <summary>
/// When one side merged two entries or senses, the other one can have changed their texts since the last sync.
/// The merge knows only the old ones, so what was written would be gone on both sides. Of lexeme forms only recordings are carried over: FieldWorks keeps the form of the merged entry.
/// </summary>
internal static class MergedTexts
{
    private const string Separator = "; ";

    /// <summary>The same entry or sense at the last sync, and as it is on the other side</summary>
    /// <param name="IsMergedToo">Whether that side merged the two as well, in either direction</param>
    /// <param name="HasJoinedText">Whether that side merged the other one into this one, so that its texts can be joined ones</param>
    /// <param name="IsOnlyInLite">Then the texts were joined with a separator. "house" isn't a part of "guest house", which FieldWorks could have made of two</param>
    public record struct Edit<T>(T Before, T Now, bool IsMergedToo = false, bool HasJoinedText = false, bool IsOnlyInLite = false);

    /// <summary>The entry or sense that stays: at the last sync, on the side that merged, and as the first diff gets it, which is changed here</summary>
    /// <param name="Edited">as it is on the side that didn't merge, the one of <see cref="Edit{T}"/></param>
    public record struct Target<T>(T Before, T Merged, T FwData, T Edited);

    /// <param name="singleTextFields">Custom fields with room for one text, whatever its language</param>
    /// <param name="withCitationForms">Without it, only recordings of them are carried over</param>
    /// <returns>whether anything was carried over</returns>
    public static bool CarryOver(Edit<Entry> edit, Target<Entry> into, IReadOnlySet<Guid> singleTextFields, bool withCitationForms = false)
    {
        return CarryOver(edit.Before.Note, edit.Now.Note, into.Before.Note, into.Merged.Note, into.FwData.Note, into.Edited.Note, edit.IsMergedToo, edit.HasJoinedText, edit.IsOnlyInLite)
            | CarryOver(edit.Before.LiteralMeaning, edit.Now.LiteralMeaning, into.Before.LiteralMeaning, into.Merged.LiteralMeaning, into.FwData.LiteralMeaning, into.Edited.LiteralMeaning, edit.IsMergedToo, edit.HasJoinedText, edit.IsOnlyInLite)
            | CarryOver(edit.Before.LexemeForm, edit.Now.LexemeForm, into.Before.LexemeForm, into.Merged.LexemeForm, into.FwData.LexemeForm, into.Edited.LexemeForm, edit.IsMergedToo, edit.HasJoinedText, edit.IsOnlyInLite, onlyRecordings: true)
            | CarryOver(edit.Before.CitationForm, edit.Now.CitationForm, into.Before.CitationForm, into.Merged.CitationForm, into.FwData.CitationForm, into.Edited.CitationForm, edit.IsMergedToo, edit.HasJoinedText, edit.IsOnlyInLite, onlyRecordings: !withCitationForms)
            | CarryOverCustomFields(edit.Before, edit.Now, into.Before, into.Merged, into.FwData, into.Edited, singleTextFields, edit.IsMergedToo, edit.HasJoinedText, edit.IsOnlyInLite);
    }

    /// <inheritdoc cref="CarryOver(Edit{Entry}, Target{Entry}, IReadOnlySet{Guid})"/>
    public static bool CarryOver(Edit<Sense> edit, Target<Sense> into, IReadOnlySet<Guid> singleTextFields)
    {
        return CarryOver(edit.Before.Gloss, edit.Now.Gloss, into.Before.Gloss, into.Merged.Gloss, into.FwData.Gloss, into.Edited.Gloss, edit.IsMergedToo, edit.HasJoinedText, edit.IsOnlyInLite)
            | CarryOver(edit.Before.Definition, edit.Now.Definition, into.Before.Definition, into.Merged.Definition, into.FwData.Definition, into.Edited.Definition, edit.IsMergedToo, edit.HasJoinedText, edit.IsOnlyInLite)
            | CarryOverCustomFields(edit.Before, edit.Now, into.Before, into.Merged, into.FwData, into.Edited, singleTextFields, edit.IsMergedToo, edit.HasJoinedText, edit.IsOnlyInLite);
    }

    /// <summary>
    /// The one that stays had no text, so the merge gave it those of <paramref name="sources"/>, and on the other side somebody wrote its first one.
    /// Nobody chose between them, so all stay
    /// </summary>
    /// <param name="sources">what was merged, at the last sync</param>
    /// <param name="mergedThere">those of them that the other side merged the same way, so that its text can hold theirs in any form</param>
    public static bool KeepFirstTexts(IReadOnlyCollection<Entry> sources, IReadOnlyCollection<Entry> mergedThere, Target<Entry> into, IReadOnlySet<Guid> singleTextFields, bool withCitationForms = false)
    {
        return (withCitationForms && KeepFirstTexts(sources.Select(s => s.CitationForm), mergedThere.Select(s => s.CitationForm), into.Before.CitationForm, into.Merged.CitationForm, into.FwData.CitationForm, into.Edited.CitationForm))
            | KeepFirstTexts(sources.Select(s => s.Note), mergedThere.Select(s => s.Note), into.Before.Note, into.Merged.Note, into.FwData.Note, into.Edited.Note)
            | KeepFirstTexts(sources.Select(s => s.LiteralMeaning), mergedThere.Select(s => s.LiteralMeaning), into.Before.LiteralMeaning, into.Merged.LiteralMeaning, into.FwData.LiteralMeaning, into.Edited.LiteralMeaning)
            | KeepFirstCustomTexts(sources, mergedThere, into.Before, into.Merged, into.FwData, into.Edited, singleTextFields);
    }

    /// <inheritdoc cref="KeepFirstTexts(IReadOnlyCollection{Entry}, IReadOnlyCollection{Entry}, Target{Entry}, IReadOnlySet{Guid})"/>
    public static bool KeepFirstTexts(IReadOnlyCollection<Sense> sources, IReadOnlyCollection<Sense> mergedThere, Target<Sense> into, IReadOnlySet<Guid> singleTextFields)
    {
        return KeepFirstTexts(sources.Select(s => s.Definition), mergedThere.Select(s => s.Definition), into.Before.Definition, into.Merged.Definition, into.FwData.Definition, into.Edited.Definition)
            | KeepFirstTexts(sources.Select(s => s.Gloss), mergedThere.Select(s => s.Gloss), into.Before.Gloss, into.Merged.Gloss, into.FwData.Gloss, into.Edited.Gloss)
            | KeepFirstCustomTexts(sources, mergedThere, into.Before, into.Merged, into.FwData, into.Edited, singleTextFields);
    }

    private static bool KeepFirstTexts(IEnumerable<MultiString> sources, IEnumerable<MultiString> mergedThere, MultiString before, MultiString merged, MultiString fwData, MultiString edited)
    {
        var isChanged = false;
        foreach (var (ws, text) in edited.Values)
        {
            var current = Text(fwData);
            if (ws.IsAudio || PartsBeside(text, sources.Select(Text), mergedThere.Select(Text), Text(before), Text(merged), current) is not { } parts) continue;
            fwData[ws] = string.Join(Separator, [text, .. parts]);
            isChanged = true;

            string? Text(MultiString texts) => texts.Values.TryGetValue(ws, out var value) ? value : null;
        }
        return isChanged;
    }

    private static bool KeepFirstTexts(IEnumerable<RichMultiString> sources, IEnumerable<RichMultiString> mergedThere, RichMultiString before, RichMultiString merged, RichMultiString fwData, RichMultiString edited)
    {
        var isChanged = false;
        foreach (var (ws, text) in edited)
        {
            if (!fwData.TryGetValue(ws, out var current) || JoinedTexts.IsRecording(text)
                || PartsBeside(text.GetPlainText(), sources.Select(Text), mergedThere.Select(Text), Text(before), Text(merged), current.GetPlainText()) is not { } parts) continue;
            // In a field with room for one of the two, a text replaces a recording, as in a merge
            if (JoinedTexts.IsRecording(current)) parts = [];
            fwData[ws] = parts.Aggregate(text, (joined, part) => Joined(joined, Part(current, part), Place.After(joined)));
            isChanged = true;

            string? Text(RichMultiString texts) => texts.TryGetValue(ws, out var value) ? value.GetPlainText() : null;
        }
        return isChanged;
    }

    private static bool KeepFirstCustomTexts(IEnumerable<IHasCustomFields> sources, IEnumerable<IHasCustomFields> mergedThere, IHasCustomFields before, IHasCustomFields merged, IHasCustomFields fwData, IHasCustomFields edited, IReadOnlySet<Guid> singleTextFields)
    {
        // Null is "not known"
        CustomFieldValues[] sourceValues = [.. sources.Select(s => s.CustomFields).OfType<CustomFieldValues>()];
        CustomFieldValues[] mergedThereValues = [.. mergedThere.Select(s => s.CustomFields).OfType<CustomFieldValues>()];
        if (before.CustomFields is not { } beforeValues || merged.CustomFields is not { } mergedValues
            || fwData.CustomFields is not { } fwDataValues || edited.CustomFields is not { } editedValues) return false;
        var isChanged = false;
        foreach (var fieldId in editedValues.Texts.Keys)
        {
            var isSingle = singleTextFields.Contains(fieldId);
            var texts = Of(fwDataValues);
            if (!KeepFirstTexts(sourceValues.Select(Of), mergedThereValues.Select(Of), Of(beforeValues), Of(mergedValues), texts, Of(editedValues))) continue;
            Store(fwDataValues, fieldId, texts, isSingle);
            isChanged = true;

            RichMultiString Of(CustomFieldValues values) => TextsOf(values, fieldId, isSingle);
        }
        return isChanged;
    }

    /// <summary>What of the current text goes after the first one: all that isn't in it</summary>
    /// <returns>null if it isn't a first text beside one that the merge brought, or if it is there already</returns>
    private static string[]? PartsBeside(string text, IEnumerable<string?> sources, IEnumerable<string?> mergedThere, string? before, string? merged, string? current)
    {
        if (string.IsNullOrEmpty(text) || !string.IsNullOrEmpty(before) || string.IsNullOrEmpty(merged) || string.IsNullOrEmpty(current)) return null;
        string[] brought = [.. sources.OfType<string>().Where(s => s.Length > 0 && IndexOfPart(merged, s) >= 0).OrderByDescending(s => s.Length)];
        if (brought.Length == 0 || IsJoinedPart(current, text) || (brought.Contains(text) && IndexOfPart(current, text) >= 0)) return null;
        // FieldWorks can have joined them with only a space
        var rest = current;
        foreach (var source in brought.Where(source => IsJoinedPart(text, source)))
        {
            if (IndexOfPart(rest, source) is >= 0 and var index) rest = string.Join(Separator, Parts(rest.Remove(index, source.Length)));
        }
        string[] missing = [.. Parts(rest).Where(part => !IsJoinedPart(text, part) && !(JoinedTexts.HasWords(text, part) && mergedThere.Any(source => IsJoinedPart(source, part))))];
        // As a whole where possible, with its own formatting and line breaks
        return missing.SequenceEqual(Parts(current)) ? [current] : missing;
    }

    private static bool CarryOver(MultiString editBefore, MultiString editNow, MultiString before, MultiString merged, MultiString fwData, MultiString edited, bool isMergedToo, bool hasJoinedText, bool isOnlyInLite, bool onlyRecordings = false)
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
            // Otherwise this text would replace the first one that the same side gave the one that stays
            if (!isOwn && string.IsNullOrEmpty(current) && Text(edited) != Text(before)) current = Text(edited);
            var isApart = !isOwn && !isMergedToo && Text(edited) != Text(before) && current != Text(merged) && StartsWith(current, Text(edited));
            if (FindPlace(current, Text(editBefore), text, Text(before), isOwn, hasJoinedText, isOnlyInLite, ws.IsAudio, isApart) is not { } place) continue;
            fwData[ws] = current?[..place.Start] + (place.IsAfterTheRest ? Separator : "") + text + current?[place.End..];
            isChanged = true;

            string? Text(MultiString texts) => texts.Values.TryGetValue(ws, out var value) ? value : null;
        }
        return isChanged;
    }

    private static bool CarryOverCustomFields(IHasCustomFields editBefore, IHasCustomFields editNow, IHasCustomFields before, IHasCustomFields merged, IHasCustomFields fwData, IHasCustomFields edited, IReadOnlySet<Guid> singleTextFields, bool isMergedToo, bool hasJoinedText, bool isOnlyInLite)
    {
        // Null is "not known"
        if (editBefore.CustomFields is not { } oldValues || editNow.CustomFields is not { } newValues || before.CustomFields is not { } beforeValues
            || merged.CustomFields is not { } mergedValues || fwData.CustomFields is not { } fwDataValues || edited.CustomFields is not { } editedValues) return false;
        var isChanged = false;
        foreach (var fieldId in newValues.Texts.Keys)
        {
            var isSingle = singleTextFields.Contains(fieldId);
            var texts = Of(fwDataValues);
            if (!CarryOver(Of(oldValues), Of(newValues), Of(beforeValues), Of(mergedValues), texts, Of(editedValues), ReferenceEquals(editBefore, before), isMergedToo, hasJoinedText, isOnlyInLite)) continue;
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

    private static bool CarryOver(RichMultiString editBefore, RichMultiString editNow, RichMultiString before, RichMultiString merged, RichMultiString fwData, RichMultiString edited, bool isMergedToo, bool hasJoinedText, bool isOnlyInLite) =>
        CarryOver(editBefore, editNow, before, merged, fwData, edited, ReferenceEquals(editBefore, before), isMergedToo, hasJoinedText, isOnlyInLite);

    private static bool CarryOver(RichMultiString editBefore, RichMultiString editNow, RichMultiString before, RichMultiString merged, RichMultiString fwData, RichMultiString edited, bool isOwn, bool isMergedToo, bool hasJoinedText, bool isOnlyInLite)
    {
        var isChanged = false;
        foreach (var (ws, text) in editNow)
        {
            if (text.IsEmpty) continue;
            // Where there is room for one, the merge puts a text in place of a recording, see CustomTextMerge
            var hadRoom = string.IsNullOrEmpty(Text(before)) || IsRecordingBefore(text, Value(before));
            var wasOverwritten = !isOwn && hadRoom && WasOverwritten(text.GetPlainText(), Text(merged), Text(fwData));
            if (text.Equals(Value(editBefore)) && !wasOverwritten) continue;
            var current = Equals(Value(fwData), Value(before)) || (isOwn && text.Equals(Value(fwData)) && IsJoinedPart(Text(merged), Text(editBefore))) ? Value(merged) : Value(fwData);
            if (!isOwn && current is not { IsEmpty: false } && !Equals(Value(edited), Value(before))) current = Value(edited);
            if (!isOwn && IsRecordingBefore(text, current)) current = null;
            var isApart = !isOwn && !isMergedToo && !Equals(Value(edited), Value(before)) && !Equals(current, Value(merged)) && StartsWith(current?.GetPlainText(), Text(edited));
            if (FindPlace(current?.GetPlainText(), Text(editBefore), text.GetPlainText(), Text(before), isOwn, hasJoinedText, isOnlyInLite, JoinedTexts.IsRecording(text), isApart) is not { } place) continue;
            fwData[ws] = current is null ? text : Joined(current, text, place);
            isChanged = true;

            RichString? Value(RichMultiString texts) => texts.TryGetValue(ws, out var value) ? value : null;
            string? Text(RichMultiString texts) => Value(texts)?.GetPlainText();
        }
        return isChanged;
    }

    private static bool IsRecordingBefore(RichString text, RichString? before) =>
        before is not null && JoinedTexts.IsRecording(before) && !JoinedTexts.IsRecording(text);

    /// <summary>
    /// The merge gave this text to the one that stays, which had none, and somebody wrote another one there on the other side. Nobody took this one out, so it must not go
    /// </summary>
    private static bool WasOverwritten(string text, string? merged, string? fwData) =>
        !string.IsNullOrEmpty(fwData) && fwData != merged && IsJoinedPart(merged, text);

    private static bool StartsWith(string? text, string? start) =>
        text is not null && !string.IsNullOrEmpty(start) && (text + Separator).StartsWith(start + Separator, StringComparison.Ordinal);

    private static RichString Joined(RichString current, RichString edited, Place place)
    {
        RichSpan[] separator = place.IsAfterTheRest ? [new RichSpan { Text = Separator, Ws = current.Spans[^1].Ws }] : [];
        return new RichString([.. Spans(current, 0, place.Start), .. separator, .. edited.Spans, .. Spans(current, place.End, int.MaxValue)]);
    }

    private static RichString Part(RichString text, string part)
    {
        var start = text.GetPlainText().IndexOf(part, StringComparison.Ordinal);
        return new RichString([.. Spans(text, start, start + part.Length)]);
    }

    private static IEnumerable<RichSpan> Spans(RichString text, int start, int end)
    {
        var spanStart = 0;
        foreach (var span in text.Spans)
        {
            var (from, to) = (Math.Max(start - spanStart, 0), Math.Min(end - spanStart, span.Text.Length));
            if (from < to) yield return span with { Text = span.Text[from..to] };
            spanStart += span.Text.Length;
        }
    }

    /// <summary>What of the current text the edited one replaces</summary>
    private readonly record struct Place(int Start, int End)
    {
        public bool IsAfterTheRest => Start == End && Start > 0;
        public static Place After(RichString text) => new(text.GetPlainText().Length, text.GetPlainText().Length);
    }

    /// <summary>
    /// In place of the old text where the merge kept that, otherwise after the rest.
    /// </summary>
    /// <param name="before">the text of the one that stays, at the last sync</param>
    /// <param name="isOwn">the edit is of the one that stays. Then it only counts where it became part of a joined text</param>
    /// <param name="isRecording">The text is the name of a file, so two of them can't be joined. The one that is there stays</param>
    /// <param name="isApart">The current text is what the side of the edit wrote for the one that stays, so nothing in it comes from a merge</param>
    /// <returns>null if nothing has to change</returns>
    private static Place? FindPlace(string? current, string? old, string edited, string? before, bool isOwn, bool hasJoinedText, bool isOnlyInLite, bool isRecording, bool isApart)
    {
        if (string.IsNullOrEmpty(current)) return isOwn ? null : new(0, 0);
        if (isRecording && current != old) return null;
        if (isOnlyInLite)
        {
            if (string.IsNullOrWhiteSpace(edited) || HasPart(current, edited)) return null;
            if (!string.IsNullOrEmpty(old) && !IsJoinedPart(current, old)) old = WithoutExtraSpaces(old);
        }
        if (isApart) return IsJoinedPart(current, edited) ? null : new(current.Length, current.Length);
        // Also after a sync that was killed. While the old text is still there, "dog" in "dog food" isn't the edited one
        if (IndexOfPart(current, edited, isOnlyInLite) >= 0 && (IsJoinedPart(current, edited) || !IsJoinedPart(current, old))) return null;
        if (isOwn && current == before) return null;
        var index = string.IsNullOrEmpty(old) ? -1 : IndexOfPart(current, old, isOnlyInLite);
        // Each side joined the texts in its own way. Without that, "dog food" doesn't stand for "dog"
        if (hasJoinedText && index >= 0 && Parts(current.Remove(index, old!.Length)).All(part => JoinedTexts.HasWords(edited, part))) return new(0, current.Length);
        // The same text can have been in both
        if (index >= 0 && (isOwn || before is null || IndexOfPart(before, old!, isOnlyInLite) < 0)) return new(index, index + old!.Length);
        return isOwn ? null : new(current.Length, current.Length);
    }

    /// <summary>As Lite joins them, not only with a space. The page that joins two texts leaves out the spaces around them, so those make no difference</summary>
    public static bool HasPart(string text, string part) => IsJoinedPart(WithoutExtraSpaces(text), WithoutExtraSpaces(part));

    /// <summary>Whether a text is the earlier one with this part added or in place of another one, as <see cref="CarryOver(Edit{Entry}, Target{Entry}, IReadOnlySet{Guid}, bool)"/> puts it there</summary>
    public static bool HasInstead(string text, string part, string earlier)
    {
        if (part == "" || IndexOfPart(text, part, isOnlyInLite: true) is not (>= 0 and var start) || HasPart(earlier, part)) return false;
        var (before, after) = (text[..start], text[(start + part.Length)..]);
        return before == earlier + Separator && after == ""
            || (earlier.Length >= before.Length + after.Length && earlier.StartsWith(before, StringComparison.Ordinal) && earlier.EndsWith(after, StringComparison.Ordinal));
    }

    /// <summary>The texts that were joined into this one</summary>
    public static string[] PartsOf(string text) => [.. Parts(text)];

    private static string WithoutExtraSpaces(string text) => string.Join(Separator, Parts(text));

    private static IEnumerable<string> Parts(string text) => text.Split(Separator).Select(part => part.Trim()).Where(part => part.Length > 0);

    /// <summary>Whether one of these texts is exactly what FieldWorks makes when it merges the sense with <paramref name="added"/> into the one with <paramref name="before"/></summary>
    /// <param name="gone">of all that can have been merged into the same one, also the added</param>
    public static bool IsAnyJoined(MultiString now, MultiString before, MultiString added, MultiString[] gone) =>
        added.Values.Any(t => IsJoinOf(Text(now, t.Key), Text(before, t.Key), t.Value, [.. gone.Select(o => Text(o, t.Key))]));

    /// <inheritdoc cref="IsAnyJoined(MultiString, MultiString, MultiString, MultiString[])"/>
    public static bool IsAnyJoined(RichMultiString now, RichMultiString before, RichMultiString added, RichMultiString[] gone) =>
        added.Any(t => IsJoinOf(Text(now, t.Key), Text(before, t.Key), t.Value.GetPlainText(), [.. gone.Select(o => Text(o, t.Key))]));

    private static bool IsJoinOf(string now, string before, string added, string[] gone)
    {
        // FieldWorks leaves a text that is the same in both. And one that had none can have got its first text from anybody
        if (added == "" || added == before || !now.StartsWith(before + Separator, StringComparison.Ordinal)) return false;
        var rest = now[(before + Separator).Length..];
        // If the others can make the same text without this one, nothing tells whether it was merged
        return IsMadeOf(rest, gone) && !IsMadeOf(rest, Without(gone, added));

        // In any order: one can have been merged into another one first
        static bool IsMadeOf(string text, string[] parts) => parts.Distinct().Any(part =>
            part != "" && (text == part || (text.StartsWith(part + Separator, StringComparison.Ordinal) && IsMadeOf(text[(part + Separator).Length..], Without(parts, part)))));

        static string[] Without(string[] parts, string part)
        {
            var index = Array.IndexOf(parts, part);
            return [.. parts[..index], .. parts[(index + 1)..]];
        }
    }

    private static string Text(MultiString texts, WritingSystemId ws) => texts.Values.TryGetValue(ws, out var text) ? text ?? "" : "";
    private static string Text(RichMultiString texts, WritingSystemId ws) => texts.TryGetValue(ws, out var text) ? text.GetPlainText() : "";

    /// <summary>Whether each text is in the other ones, as after a merge</summary>
    public static bool HasAll(MultiString texts, MultiString others) =>
        others.Values.All(o => string.IsNullOrEmpty(o.Value) || (texts.Values.TryGetValue(o.Key, out var text) && Has(text, o.Value)));

    /// <inheritdoc cref="HasAll(MultiString, MultiString)"/>
    public static bool HasAll(RichMultiString texts, RichMultiString others) =>
        others.All(o => o.Value.IsEmpty || (texts.TryGetValue(o.Key, out var text) && Has(text.GetPlainText(), o.Value.GetPlainText())));

    /// <summary>
    /// Whether a form in FieldWorks is what a merge makes of this headword and perhaps another one. At least one text is the same as a whole:
    /// "snow" isn't a form of "snow storm". Where the two differed in another writing system, FieldWorks put this one after the other, with a space.
    /// </summary>
    public static bool IsFormWith(MultiString form, MultiString headword)
    {
        var texts = headword.Values.Where(t => !string.IsNullOrEmpty(t.Value)).ToArray();
        return texts.Any(t => Text(t.Key) == t.Value)
            && texts.All(t => Text(t.Key) is { } text && (text == t.Value || text.EndsWith(" " + t.Value, StringComparison.Ordinal)));

        string? Text(WritingSystemId ws) => form.Values.TryGetValue(ws, out var text) ? text : null;
    }

    private static bool Has(string text, string other) => text == other || JoinedTexts.HasWords(text, other);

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

    private static int IndexOfPart(string text, string part, bool isOnlyInLite = false)
    {
        var index = (Separator + text + Separator).IndexOf(Separator + part + Separator, StringComparison.Ordinal);
        if (index >= 0 || isOnlyInLite) return index;
        // FieldWorks joins some texts with only a space, the one that stays first
        if (text.StartsWith(part + " ", StringComparison.Ordinal)) return 0;
        return text.EndsWith(" " + part, StringComparison.Ordinal) ? text.Length - part.Length : -1;
    }
}
