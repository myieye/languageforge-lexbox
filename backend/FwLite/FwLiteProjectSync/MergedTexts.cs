using System.Globalization;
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
    /// <param name="HasJoinedText">Whether that side merged the other one into this one, so that its texts can be joined ones</param>
    public record struct Edit<T>(T Before, T Now, bool IsMergedToo = false, bool HasJoinedText = false);

    /// <summary>The entry or sense that stays: at the last sync, on the side that merged, and as the first diff gets it, which is changed here</summary>
    /// <param name="Edited">as it is on the side that didn't merge, the one of <see cref="Edit{T}"/></param>
    public record struct Target<T>(T Before, T Merged, T FwData, T Edited);

    /// <returns>whether anything was carried over</returns>
    public static bool CarryOver(Edit<Entry> edit, Target<Entry> into)
    {
        return CarryOver(edit.Before.Note, edit.Now.Note, into.Before.Note, into.Merged.Note, into.FwData.Note, into.Edited.Note, edit.IsMergedToo, edit.HasJoinedText)
            | CarryOver(edit.Before.LiteralMeaning, edit.Now.LiteralMeaning, into.Before.LiteralMeaning, into.Merged.LiteralMeaning, into.FwData.LiteralMeaning, into.Edited.LiteralMeaning, edit.IsMergedToo, edit.HasJoinedText)
            | CarryOver(edit.Before.LexemeForm, edit.Now.LexemeForm, into.Before.LexemeForm, into.Merged.LexemeForm, into.FwData.LexemeForm, into.Edited.LexemeForm, edit.IsMergedToo, edit.HasJoinedText, onlyRecordings: true)
            | CarryOver(edit.Before.CitationForm, edit.Now.CitationForm, into.Before.CitationForm, into.Merged.CitationForm, into.FwData.CitationForm, into.Edited.CitationForm, edit.IsMergedToo, edit.HasJoinedText, onlyRecordings: true);
    }

    /// <inheritdoc cref="CarryOver(Edit{Entry}, Target{Entry})"/>
    public static bool CarryOver(Edit<Sense> edit, Target<Sense> into)
    {
        return CarryOver(edit.Before.Gloss, edit.Now.Gloss, into.Before.Gloss, into.Merged.Gloss, into.FwData.Gloss, into.Edited.Gloss, edit.IsMergedToo, edit.HasJoinedText)
            | CarryOver(edit.Before.Definition, edit.Now.Definition, into.Before.Definition, into.Merged.Definition, into.FwData.Definition, into.Edited.Definition, edit.IsMergedToo, edit.HasJoinedText);
    }

    private static bool CarryOver(MultiString editBefore, MultiString editNow, MultiString before, MultiString merged, MultiString fwData, MultiString edited, bool isMergedToo, bool hasJoinedText, bool onlyRecordings = false)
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
            if (FindPlace(current, Text(editBefore), text, Text(before), isOwn, hasJoinedText, ws.IsAudio, isApart) is not { } place) continue;
            fwData[ws] = current?[..place.Start] + (place.IsAfterTheRest ? Separator : "") + text + current?[place.End..];
            isChanged = true;

            string? Text(MultiString texts) => texts.Values.TryGetValue(ws, out var value) ? value : null;
        }
        return isChanged;
    }

    private static bool CarryOver(RichMultiString editBefore, RichMultiString editNow, RichMultiString before, RichMultiString merged, RichMultiString fwData, RichMultiString edited, bool isMergedToo, bool hasJoinedText)
    {
        var isOwn = ReferenceEquals(editBefore, before);
        var isChanged = false;
        foreach (var (ws, text) in editNow)
        {
            if (text.IsEmpty) continue;
            var wasOverwritten = !isOwn && string.IsNullOrEmpty(Text(before)) && WasOverwritten(text.GetPlainText(), Text(merged), Text(fwData));
            if (text.Equals(Value(editBefore)) && !wasOverwritten) continue;
            var current = Equals(Value(fwData), Value(before)) || (isOwn && text.Equals(Value(fwData)) && IsJoinedPart(Text(merged), Text(editBefore))) ? Value(merged) : Value(fwData);
            if (!isOwn && current is not { IsEmpty: false } && !Equals(Value(edited), Value(before))) current = Value(edited);
            var isApart = !isOwn && !isMergedToo && !Equals(Value(edited), Value(before)) && !Equals(current, Value(merged)) && StartsWith(current?.GetPlainText(), Text(edited));
            if (FindPlace(current?.GetPlainText(), Text(editBefore), text.GetPlainText(), Text(before), isOwn, hasJoinedText, ws.IsAudio, isApart) is not { } place) continue;
            fwData[ws] = current is null ? text : Joined(current, text, place);
            isChanged = true;

            RichString? Value(RichMultiString texts) => texts.TryGetValue(ws, out var value) ? value : null;
            string? Text(RichMultiString texts) => Value(texts)?.GetPlainText();
        }
        return isChanged;
    }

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
        return new RichString([.. Part(0, place.Start), .. separator, .. edited.Spans, .. Part(place.End, int.MaxValue)]);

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
    /// <param name="isApart">The current text is what the side of the edit wrote for the one that stays, so nothing in it comes from a merge</param>
    /// <returns>null if nothing has to change</returns>
    private static Place? FindPlace(string? current, string? old, string edited, string? before, bool isOwn, bool hasJoinedText, bool isRecording, bool isApart)
    {
        if (string.IsNullOrEmpty(current)) return isOwn ? null : new(0, 0);
        if (isRecording && current != old) return null;
        if (isApart) return IsJoinedPart(current, edited) ? null : new(current.Length, current.Length);
        // Also after a sync that was killed. While the old text is still there, "dog" in "dog food" isn't the edited one
        if (IndexOfPart(current, edited) >= 0 && (isOwn || IsJoinedPart(current, edited) || !IsJoinedPart(current, old))) return null;
        if (isOwn && current == before) return null;
        var index = string.IsNullOrEmpty(old) ? -1 : IndexOfPart(current, old);
        // Each side joined the texts in its own way. Without that, "dog food" doesn't stand for "dog"
        if (hasJoinedText && index >= 0 && Parts(current.Remove(index, old!.Length)).All(part => HasWords(edited, part))) return new(0, current.Length);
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

    private static bool Has(string text, string other) => text == other || HasWords(text, other);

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

    /// <summary>Whether a merge replaced a text by another one, which is still there</summary>
    public static bool HasReplaced(Entry before, Entry left, Entry now) =>
        HasReplaced(before.LexemeForm, left.LexemeForm, now.LexemeForm) || HasReplaced(before.CitationForm, left.CitationForm, now.CitationForm)
        || HasReplaced(before.Note, left.Note, now.Note) || HasReplaced(before.LiteralMeaning, left.LiteralMeaning, now.LiteralMeaning);

    /// <inheritdoc cref="HasReplaced(Entry, Entry, Entry)"/>
    public static bool HasReplaced(Sense before, Sense left, Sense now) =>
        HasReplaced(before.Gloss, left.Gloss, now.Gloss) || HasReplaced(before.Definition, left.Definition, now.Definition);

    private static bool HasReplaced(MultiString before, MultiString left, MultiString now) => HasReplaced(before.Values, left.Values, now.Values, text => text);
    private static bool HasReplaced(RichMultiString before, RichMultiString left, RichMultiString now) => HasReplaced(before, left, now, text => text.GetPlainText());

    private static bool HasReplaced<T>(IDictionary<WritingSystemId, T> before, IDictionary<WritingSystemId, T> left, IDictionary<WritingSystemId, T> now, Func<T, string> plain) where T : class =>
        before.Any(b => plain(b.Value) is { Length: > 0 } old
            && (now.TryGetValue(b.Key, out var text) ? plain(text) : "") is var nowText && (left.TryGetValue(b.Key, out var leftText) ? plain(leftText) : "") == nowText
            && !Has(nowText, old));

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
