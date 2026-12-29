using System.Globalization;

namespace LcmCrdt.Merging;

public static class JoinedTexts
{
    private const string Separator = "; ";

    /// <summary>Of two recordings the own one stays, because the text is the name of the file</summary>
    public static RichMultiString Join(RichMultiString own, RichMultiString other)
    {
        var joined = own.Copy();
        foreach (var (ws, text) in other)
        {
            if (text.IsEmpty) continue;
            if (!joined.TryGetValue(ws, out var ownText) || ownText.IsEmpty) joined[ws] = text;
            else if (!ws.IsAudio && !IsRecording(text) && !HasPart(ownText.GetPlainText(), text.GetPlainText()))
                joined[ws] = new RichString([.. ownText.Spans, new RichSpan { Text = Separator, Ws = ownText.Spans[^1].Ws }, .. text.Spans]);
        }
        return joined;
    }

    /// <summary>With more spans it is a text about one, see UnresolvedMedia</summary>
    public static bool IsRecording(RichString text) => text.Spans is [{ Ws.IsAudio: true }];

    private static bool HasPart(string text, string part) => $"{Separator}{text}{Separator}".Contains($"{Separator}{part}{Separator}");

    /// <summary>However the user joined them. "cat" isn't in "cats"</summary>
    public static bool HasWords(string text, string words)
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
}
