using System.Runtime.InteropServices;
using MiniLcm.Models;

namespace MiniLcm.RichText;

/// <summary>
/// The ids in <see cref="RichTextObjectData.Value"/>.
/// FLEx keeps an id in a text as 8 UTF-16 code units, its raw form. We store it like that too, except when it can't be
/// stored: JSON replaces half a surrogate pair with U+FFFD, and Postgres refuses a zero. Those ids are stored as normal
/// guid text. The others stay raw, because FwHeadless versions that don't know the text form would write it to FLEx as is.
/// </summary>
public static class RichTextObjectId
{
    private const int RawLength = 8;
    private const char Damaged = '\uFFFD';

    public static string FromRaw(string raw)
    {
        return raw.Length != RawLength || CanBeStored(raw) ? raw : new Guid(MemoryMarshal.AsBytes(raw.AsSpan())).ToString();
    }

    public static string ToRaw(string value)
    {
        return Guid.TryParseExact(value, "D", out var id)
            ? new string(MemoryMarshal.Cast<byte, char>(id.ToByteArray()))
            : value;
    }

    /// <summary>
    /// Older versions stored some ids damaged. Takes those from <paramref name="other"/>, if it still has them.
    /// </summary>
    internal static RichString RestoreFrom(this RichString text, RichString other)
    {
        if (!text.Spans.Any(span => span.ObjData is { IsGuidType: true })) return text;
        return new RichString([.. text.Spans.Select(span => span.ObjData is { IsGuidType: true } data
            ? span with { ObjData = data with { Value = FromRaw(Restore(data, other)) } }
            : span)]);
    }

    private static string Restore(RichTextObjectData data, RichString other)
    {
        var raw = ToRaw(data.Value);
        if (!raw.Contains(Damaged)) return raw;
        var originals = other.Spans
            .Where(span => span.ObjData?.Type == data.Type)
            .Select(span => ToRaw(span.ObjData!.Value))
            .Where(candidate => IsDamagedFormOf(raw, candidate))
            .Distinct()
            .ToArray();
        return originals is [var original] ? original : raw;
    }

    private static bool IsDamagedFormOf(string raw, string original)
    {
        return raw.Length == original.Length &&
               raw.Zip(original).All(pair => pair.First == pair.Second || (pair.First == Damaged && char.IsSurrogate(pair.Second)));
    }

    private static bool CanBeStored(string raw)
    {
        for (var i = 0; i < raw.Length; i++)
        {
            if (raw[i] == '\0') return false;
            if (!char.IsSurrogate(raw[i])) continue;
            if (i + 1 == raw.Length || !char.IsSurrogatePair(raw[i], raw[i + 1])) return false;
            i++;
        }
        return true;
    }
}
