using System.Collections.Concurrent;
using System.Globalization;
using System.Text;

namespace LcmCrdt.FullTextSearch;

/// <summary>
/// The full-text index only narrows a search down: an ICU comparison (ContainsDiacriticMatch) decides what matches.
/// The index's own tokenizer equates far less than ICU does. It keeps Hebrew and Arabic vowel points, for example,
/// so a search without points never got to the comparison. Folding the text and the query the same way closes that gap.
/// It may equate more than ICU (the comparison still decides), but must not keep apart what ICU treats as equal.
/// </summary>
internal static class SearchTextFolding
{
    private static readonly ConcurrentDictionary<Rune, bool> Ignored = [];

    // letters and signs ICU gives no weight, such as Arabic tatweel and Indic visarga
    private static bool IsIgnored(Rune rune)
    {
        return Ignored.GetOrAdd(rune, static r => CultureInfo.InvariantCulture.CompareInfo
            .Compare(r.ToString(), "", CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace) == 0);
    }

    public static string Fold(string text)
    {
        var folded = new StringBuilder(text.Length);
        foreach (var rune in text.Normalize(NormalizationForm.FormKD).EnumerateRunes())
        {
            switch (Rune.GetUnicodeCategory(rune))
            {
                case UnicodeCategory.NonSpacingMark or UnicodeCategory.EnclosingMark or UnicodeCategory.Format:
                case UnicodeCategory.Control when rune.Value is not ('\t' or '\n' or '\r'):
                    continue;
                case UnicodeCategory.SpaceSeparator:
                    folded.Append(' ');
                    continue;
                case UnicodeCategory.DecimalDigitNumber:
                    folded.Append((int)Rune.GetNumericValue(rune));
                    continue;
            }
            if (!rune.IsAscii && IsIgnored(rune)) continue;
            var lower = Rune.ToLowerInvariant(rune);
            folded.Append(lower.Value switch
            {
                'ß' => "ss",
                'æ' => "ae",
                'œ' => "oe",
                'ð' or 'đ' => "d",
                'ħ' => "h",
                'ł' => "l",
                'ø' => "o",
                'ґ' => "г",
                'ς' => "σ",
                // Hebrew final forms
                'ך' => "כ",
                'ם' => "מ",
                'ן' => "נ",
                'ף' => "פ",
                'ץ' => "צ",
                '‘' or '’' or '‚' or '‛' or '\u05F3' /* geresh */ => "'",
                '“' or '”' or '„' or '‟' or '\u05F4' /* gershayim */ => "\"",
                _ => lower.ToString()
            });
        }
        return folded.ToString();
    }

    /// <summary>
    /// The folded values that the tokenizer doesn't already index the same way, which for plain Latin text is none.
    /// </summary>
    public static string FoldedDifferences(string separator, params IEnumerable<string> columns)
    {
        return string.Join(separator, columns
            .Select(column => (folded: Fold(column), tokenized: FoldLikeTokenizer(column)))
            .Where(c => c.folded != c.tokenized)
            .Select(c => c.folded));
    }

    private static string FoldLikeTokenizer(string text)
    {
        return string.Concat(text.Normalize(NormalizationForm.FormD)
            .Where(c => !TokenizerDropsMark(c))
            .Select(char.ToLowerInvariant));
    }

    // sqlite3Fts5UnicodeIsdiacritic: the only marks "trigram remove_diacritics 1" drops
    private static bool TokenizerDropsMark(char c)
    {
        return c switch
        {
            >= '\u0300' and < '\u0320' => (0x08029FDFu & (1u << (c - 0x300))) != 0,
            >= '\u0320' and <= '\u0331' => (0x000361F8u & (1u << (c - 0x320))) != 0,
            _ => false
        };
    }
}
