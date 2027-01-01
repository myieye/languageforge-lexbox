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
            else if (!ws.IsAudio && !HasPart(ownText.GetPlainText(), text.GetPlainText()))
                joined[ws] = new RichString([.. ownText.Spans, new RichSpan { Text = Separator, Ws = ws }, .. text.Spans]);
        }
        return joined;
    }

    internal static bool HasPart(string text, string part) => $"{Separator}{text}{Separator}".Contains($"{Separator}{part}{Separator}");
}
