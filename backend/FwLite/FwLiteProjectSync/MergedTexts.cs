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
    /// <param name="IsMergedToo">Whether that side merged the two as well</param>
    public record struct Edit<T>(T Before, T Now, bool IsMergedToo = false);

    /// <summary>The entry or sense that stays: at the last sync, on the side that merged, and as the first diff gets it, which is changed here</summary>
    /// <param name="Edited">as it is on the side that didn't merge, the one of <see cref="Edit{T}"/></param>
    public record struct Target<T>(T Before, T Merged, T FwData, T Edited);

    /// <returns>whether anything was carried over</returns>
    public static bool CarryOver(Edit<Entry> edit, Target<Entry> into)
    {
        return CarryOver(edit.Before.Note, edit.Now.Note, into.Before.Note, into.Merged.Note, into.FwData.Note, into.Edited.Note, edit.IsMergedToo)
            | CarryOver(edit.Before.LiteralMeaning, edit.Now.LiteralMeaning, into.Before.LiteralMeaning, into.Merged.LiteralMeaning, into.FwData.LiteralMeaning, into.Edited.LiteralMeaning, edit.IsMergedToo)
            | CarryOver(edit.Before.LexemeForm, edit.Now.LexemeForm, into.Before.LexemeForm, into.Merged.LexemeForm, into.FwData.LexemeForm, into.Edited.LexemeForm, edit.IsMergedToo, onlyRecordings: true)
            | CarryOver(edit.Before.CitationForm, edit.Now.CitationForm, into.Before.CitationForm, into.Merged.CitationForm, into.FwData.CitationForm, into.Edited.CitationForm, edit.IsMergedToo, onlyRecordings: true);
    }

    /// <inheritdoc cref="CarryOver(Edit{Entry}, Target{Entry})"/>
    public static bool CarryOver(Edit<Sense> edit, Target<Sense> into)
    {
        return CarryOver(edit.Before.Gloss, edit.Now.Gloss, into.Before.Gloss, into.Merged.Gloss, into.FwData.Gloss, into.Edited.Gloss, edit.IsMergedToo)
            | CarryOver(edit.Before.Definition, edit.Now.Definition, into.Before.Definition, into.Merged.Definition, into.FwData.Definition, into.Edited.Definition, edit.IsMergedToo);
    }

    private static bool CarryOver(MultiString editBefore, MultiString editNow, MultiString before, MultiString merged, MultiString fwData, MultiString edited, bool isMergedToo, bool onlyRecordings = false)
    {
        var isOwn = ReferenceEquals(editBefore, before);
        var isChanged = false;
        foreach (var (ws, text) in editNow.Values)
        {
            if (string.IsNullOrEmpty(text) || text == Text(editBefore) || (onlyRecordings && !ws.IsAudio)) continue;
            // What FieldWorks changed in the one that stays wins as always, unless that is this edit: then it has to find its place in what Lite chose
            var current = Text(fwData) == Text(before) || (isOwn && Text(fwData) == text && IsJoinedPart(Text(merged), Text(editBefore))) ? Text(merged) : Text(fwData);
            // Otherwise this text would replace the first one that the same side gave the one that stays
            if (!isOwn && string.IsNullOrEmpty(current) && Text(edited) != Text(before)) current = Text(edited);
            if (Join(current, Text(editBefore), text, Text(before), isOwn, isMergedToo, ws.IsAudio) is not { } joined) continue;
            fwData[ws] = joined;
            isChanged = true;

            string? Text(MultiString texts) => texts.Values.TryGetValue(ws, out var value) ? value : null;
        }
        return isChanged;
    }

    private static bool CarryOver(RichMultiString editBefore, RichMultiString editNow, RichMultiString before, RichMultiString merged, RichMultiString fwData, RichMultiString edited, bool isMergedToo)
    {
        var isOwn = ReferenceEquals(editBefore, before);
        var isChanged = false;
        foreach (var (ws, text) in editNow)
        {
            if (text.IsEmpty || text.Equals(Value(editBefore))) continue;
            var current = Equals(Value(fwData), Value(before)) || (isOwn && text.Equals(Value(fwData)) && IsJoinedPart(Text(merged), Text(editBefore))) ? Value(merged) : Value(fwData);
            if (!isOwn && current is not { IsEmpty: false } && !Equals(Value(edited), Value(before))) current = Value(edited);
            var joined = Join(current?.GetPlainText(), Text(editBefore), text.GetPlainText(), Text(before), isOwn, isMergedToo, ws.IsAudio);
            if (joined is null) continue;
            fwData[ws] = joined == text.GetPlainText() ? text
                : current!.Spans.Count == 1 && text.Spans.Count == 1 ? new RichString([current.Spans[0] with { Text = joined }])
                // Taking the old text out would be hard with formatting in it
                : new RichString([.. current.Spans, new RichSpan { Text = Separator, Ws = ws }, .. text.Spans]);
            isChanged = true;

            RichString? Value(RichMultiString texts) => texts.TryGetValue(ws, out var value) ? value : null;
            string? Text(RichMultiString texts) => Value(texts)?.GetPlainText();
        }
        return isChanged;
    }

    /// <summary>
    /// In place of the old text where the merge kept that, otherwise after the rest.
    /// </summary>
    /// <param name="before">the text of the one that stays, at the last sync</param>
    /// <param name="isOwn">the edit is of the one that stays. Then it only counts where it became part of a joined text</param>
    /// <param name="isRecording">The text is the name of a file, so two of them can't be joined. The one that is there stays</param>
    /// <returns>null if nothing has to change</returns>
    private static string? Join(string? current, string? old, string edited, string? before, bool isOwn, bool isMergedToo, bool isRecording)
    {
        if (string.IsNullOrEmpty(current)) return isOwn ? null : edited;
        if (isRecording && current != old) return null;
        // Also after a sync that was killed
        if (IndexOfPart(current, edited) >= 0) return null;
        if (isOwn && current == before) return null;
        var index = string.IsNullOrEmpty(old) ? -1 : IndexOfPart(current, old);
        // Each side joined the texts in its own way
        if (isOwn && isMergedToo && index >= 0 && Parts(current.Remove(index, old!.Length)).All(part => HasWords(edited, part))) return edited;
        // The same text can have been in both
        if (index >= 0 && (isOwn || before is null || IndexOfPart(before, old!) < 0)) return current[..index] + edited + current[(index + old!.Length)..];
        return isOwn ? null : current + Separator + edited;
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
