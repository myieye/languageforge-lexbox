using System.Diagnostics.CodeAnalysis;
using System.Text;
using MiniLcm.Models;

namespace MiniLcm.Normalization;

public static class StringNormalizer
{
    public const NormalizationForm Form = NormalizationForm.FormD;

    [return: NotNullIfNotNull(nameof(value))]
    public static string? Normalize(string? value)
    {
        return value?.Normalize(Form);
    }

    /// <summary>
    /// Nobody sees such a text, and FieldWorks loses it when the project is opened again (it does keep a formatted one).
    /// Only what counts as white space in XML: it keeps a non-breaking space
    /// </summary>
    public static bool IsOnlySpace(string? value) => !string.IsNullOrEmpty(value) && value.AsSpan().IndexOfAnyExcept(" \t\r\n") < 0;

    /// <summary>A text of only white space is none. An empty one stays, so that it can still be refused</summary>
    public static MultiString Normalize(MultiString multiString)
    {
        var normalized = new MultiString(multiString.Values.Count);
        foreach (var (key, value) in multiString.Values)
        {
            if (IsOnlySpace(value)) continue;
            normalized.Values[key] = string.IsNullOrEmpty(value) ? value : value.Normalize(Form);
        }
        return normalized;
    }

    [return: NotNullIfNotNull(nameof(richString))]
    public static RichString? Normalize(RichString? richString)
    {
        if (richString is null) return null;
        // FieldWorks doesn't keep pieces without text. A text that has no other ones stays, so that it can still be refused or cleared
        var spans = richString.IsEmpty ? richString.Spans : richString.Spans.Where(span => span.Text.Length > 0);
        return new RichString([.. spans.Select(span => span with
        {
            Text = span.Text.Normalize(Form)
        })]);
    }

    public static RichMultiString Normalize(RichMultiString richMultiString)
    {
        var normalized = new RichMultiString(richMultiString.Count);
        foreach (var (key, value) in richMultiString)
        {
            normalized[key] = Normalize(value);
        }
        return normalized;
    }
}
