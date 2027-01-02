using System.Globalization;
using System.Text;

namespace MiniLcm.Culture;

public static class StringExtensions
{
    /// <summary>
    /// Checks if <paramref name="str"/> contains <paramref name="search"/>, ignoring case.
    /// Diacritics are also ignored unless <paramref name="matchDiacritics"/> is set.
    /// </summary>
    public static bool ContainsDiacriticMatch(this string str, string search, bool matchDiacritics)
    {
        var options = DiacriticMatchOptions(matchDiacritics);
        return CultureInfo.InvariantCulture.CompareInfo.Contains(str, search, options);
    }

    /// <summary>
    /// Checks if <paramref name="str"/> starts with <paramref name="search"/>, ignoring case.
    /// Diacritics are also ignored unless <paramref name="matchDiacritics"/> is set.
    /// </summary>
    public static bool StartsWithDiacriticMatch(this string str, string search, bool matchDiacritics)
    {
        var options = DiacriticMatchOptions(matchDiacritics);
        return CultureInfo.InvariantCulture.CompareInfo.IsPrefix(str, search, options);
    }

    private static bool Contains(this CompareInfo compareInfo, string source, string value, CompareOptions options)
    {
        return compareInfo.IndexOf(source, value, options) >= 0;
    }

    public const int NoHeadwordMatch = 5;

    /// <summary>
    /// Search relevance of a headword, lower is better: prefix matches before other matches, and
    /// within each, exact diacritic matches first. One value so sorts need a single key.
    /// </summary>
    public static int HeadwordMatchRank(ReadOnlySpan<char> headword, ReadOnlySpan<char> search, bool matchDiacritics)
    {
        var compareInfo = CultureInfo.InvariantCulture.CompareInfo;
        var options = DiacriticMatchOptions(matchDiacritics);
        var exact = DiacriticMatchOptions(true);
        if (compareInfo.IsPrefix(headword, search, options))
        {
            if (matchDiacritics || compareInfo.IsPrefix(headword, search, exact)) return 0;
            return compareInfo.IndexOf(headword, search, exact) >= 0 ? 1 : 2;
        }
        if (compareInfo.IndexOf(headword, search, options) >= 0)
            return matchDiacritics || compareInfo.IndexOf(headword, search, exact) >= 0 ? 3 : 4;
        return NoHeadwordMatch;
    }

    // For entries whose word and glosses don't match; above any GlossMatchRank
    public const int DefinitionMatchRank = int.MaxValue - 1;
    public const int OtherFieldMatchRank = int.MaxValue;

    private const string GlossSeparators = ",;\u060C\u061B\u3001\uFF0C\uFF1B"; // Latin, Arabic and Chinese/Japanese

    /// <summary>
    /// Search relevance of a gloss, lower is better, null without a match. An exact gloss is 1, or 2 if its diacritics differ,
    /// an exact one in a list ("hut, house") is 3, and others follow by how much longer than the search they are. A match inside another word counts as longer.
    /// </summary>
    public static int? GlossMatchRank(ReadOnlySpan<char> gloss, ReadOnlySpan<char> search, bool matchDiacritics)
    {
        var options = DiacriticMatchOptions(matchDiacritics);
        if (LettersBesidesMatch(gloss, search, options) is not { } fewest) return null;
        if (fewest == 0) return LettersBesidesMatch(gloss, search, DiacriticMatchOptions(true)) is null ? 2 : 1;
        foreach (var part in gloss.SplitAny(GlossSeparators))
        {
            if (LettersBesidesMatch(gloss[part], search, options) is { } letters && letters < fewest) fewest = letters;
        }
        return fewest + 3;
    }

    // More than "to " or an article adds, so that searching "eat" finds "to eat" before "heat"
    private const int InsideWord = 5;

    private static int? LettersBesidesMatch(ReadOnlySpan<char> text, ReadOnlySpan<char> search, CompareOptions options)
    {
        text = text.Trim();
        int? fewest = null;
        for (var from = 0; from < text.Length;)
        {
            var start = CultureInfo.InvariantCulture.CompareInfo.IndexOf(text[from..], search, options, out var length);
            if (start < 0) break;
            var before = text[..(from + start)];
            var after = text[(from + start + length)..];
            var insideWord = (before.Length > 0 && IsPartOfWord(before[^1])) || (after.Length > 0 && IsPartOfWord(after[0]));
            var letters = CountLetters(before) + CountLetters(after) + (insideWord ? InsideWord : 0);
            if (!(letters >= fewest)) fewest = letters;
            if (!insideWord) break;
            from += start + Math.Max(length, 1);
        }
        return fewest;
    }

    private static bool IsPartOfWord(char c) =>
        char.IsLetterOrDigit(c) || char.IsSurrogate(c) || char.GetUnicodeCategory(c) is UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark;

    // The same for composed and decomposed text: FieldWorks stores accents as separate characters
    private static int CountLetters(ReadOnlySpan<char> text)
    {
        var count = 0;
        foreach (var c in text)
        {
            if (char.GetUnicodeCategory(c) is not (UnicodeCategory.NonSpacingMark or UnicodeCategory.Format)) count++;
        }
        return count;
    }

    public static CompareOptions DiacriticMatchOptions(bool matchDiacritics)
    {
        return matchDiacritics
            ? CompareOptions.IgnoreCase
            : CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace;
    }

    public static bool Equals(this string str,
        string value,
        CultureInfo cultureInfo,
        CompareOptions comparison = CompareOptions.None)
    {
        return cultureInfo.CompareInfo.Compare(str, value, comparison) == 0;
    }
}
