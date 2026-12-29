using System.Globalization;
using System.Text;

namespace MiniLcm.Culture;

/// <summary>
/// Finds the letters that a sorted list of headwords starts with. Only the list's own comparer decides what a letter is,
/// so digraphs, diacritics and custom alphabets come out the way the list sorts them.
/// </summary>
/// <remarks>
/// A letter is the shortest beginning of a word whose section holds that word. The section of "a" is everything whose
/// primary weights start with those of "a": "a", "Ábel" and "azure", but not "å" in Swedish.
/// Two scripts would have too many of these. Ethiopic syllables go by their consonant, and Chinese characters by the
/// groups of the sort order: the first letter of the sound, or the number of strokes.
/// </remarks>
public static class LetterFinder
{
    // ICU sorts these two noncharacters before and after every other character
    // https://www.unicode.org/reports/tr35/tr35-collation.html#tailored-noncharacter-weights
    private const char Lowest = '\uFFFE';
    private const char Highest = '\uFFFF';

    // Longer than any digraph or trigraph with its marks. A comparer that knows nothing of the characters above ends up here.
    private const int MaxLetterLength = 8;

    /// <param name="headwords">In list order, ascending or descending. Null where an entry has none.</param>
    /// <param name="comparer">The comparer the headwords are sorted with.</param>
    public static EntryLetter[] FindLetters(IReadOnlyList<string?> headwords, IComparer<string?> comparer, bool ascending)
    {
        // Descending, a section is walked from its last word to its first, so it starts where the next one ended.
        var count = headwords.Count;
        var sections = new List<(string Letter, int Start)>();
        var chineseGroups = ChineseGroups.Of(comparer);
        string? current = null;
        for (var i = 0; i < count; i++)
        {
            var word = headwords[ascending ? i : count - 1 - i];
            var letter = string.IsNullOrEmpty(word) || (current is not null && IsInSection(word, current, comparer))
                ? null
                : chineseGroups?.Find(word) ?? LetterOf(word, comparer);
            // Words without a letter come before the first one. Any others belong to the letter around them.
            if (letter is null && i > 0) continue;
            if (letter is not null && EthiopicConsonant(letter) is { } consonant)
            {
                if (consonant == current) continue;
                // A project can sort some forms of a consonant elsewhere. Those keep their own letter.
                if (sections.All(s => s.Letter != consonant)) letter = consonant;
            }
            if (letter is not null && letter == current) continue;
            current = letter;
            sections.Add((letter ?? "", i));
        }

        if (ascending) return [..sections.Select(s => new EntryLetter(s.Letter, s.Start))];
        return
        [
            ..sections.Select((s, i) => new EntryLetter(s.Letter, count - (i + 1 < sections.Count ? sections[i + 1].Start : count)))
                .Reverse()
        ];
    }

    private static string? LetterOf(string word, IComparer<string?> comparer)
    {
        word = word.Normalize(NormalizationForm.FormD);
        var beginning = ShortestSectionOf(word, comparer);
        if (beginning is null) return null;
        // Characters that aren't letters to Unicode can still be letters of an alphabet that sorts them like one.
        if (IsLetter(word, 0) || comparer.Compare(beginning, "9" + Highest) > 0 || IsInPlainAlphabet(beginning, comparer))
            return beginning.Normalize(NormalizationForm.FormC);

        // The sort may skip the word's first characters, such as a hyphen. Then the word sits among the words without them.
        var firstLetter = 0;
        while (firstLetter < word.Length && !IsLetter(word, firstLetter))
            firstLetter += Rune.GetRuneAt(word, firstLetter).Utf16SequenceLength;
        if (firstLetter == word.Length) return null;
        var letter = ShortestSectionOf(word[firstLetter..], comparer);
        return letter is not null && IsInSection(word, letter, comparer) ? letter.Normalize(NormalizationForm.FormC) : null;
    }

    /// <summary>The first of the forms a consonant has with each vowel. Unicode has them in rows of eight.</summary>
    private static string? EthiopicConsonant(string letter) =>
        letter is [>= '\u1200' and <= '\u1357'] ? ((char)(letter[0] & ~7)).ToString() : null;

    /// <summary>Not for modifier letters, such as the stress mark in "ˈaba", which may or may not be letters of the alphabet.</summary>
    private static bool IsLetter(string word, int index)
    {
        var rune = Rune.GetRuneAt(word, index);
        return Rune.IsLetter(rune) && Rune.GetUnicodeCategory(rune) != UnicodeCategory.ModifierLetter;
    }

    /// <summary>
    /// FieldWorks turns an alphabet given as a plain list ("a b ng '") into rules that put it between the punctuation,
    /// of which % is the last, and the symbols, of which ` is the first.
    /// </summary>
    private static bool IsInPlainAlphabet(string beginning, IComparer<string?> comparer) =>
        comparer.Compare(beginning, "%" + Highest) > 0 && comparer.Compare(beginning, "`") < 0;

    private static string? ShortestSectionOf(string word, IComparer<string?> comparer)
    {
        var length = 0;
        while (length < word.Length && length < MaxLetterLength)
        {
            var start = length;
            length += Rune.GetRuneAt(word, length).Utf16SequenceLength;
            // Thai and Lao write some vowels before the consonant that the word sorts by
            if (start > 0 && IsLetter(word, start) && IsInSection(word, word[start..length], comparer)) return word[start..length];
            if (IsInSection(word, word[..length], comparer)) return word[..length];
        }
        return null;
    }

    private static bool IsInSection(string word, string letter, IComparer<string?> comparer)
    {
        if (comparer.Compare(word, letter + Highest) >= 0) return false;
        // "a" sorts before "á" but belongs to its section: with something after both, only the primary weights count
        return comparer.Compare(word, letter) >= 0 || comparer.Compare(word + Highest, letter + Lowest) > 0;
    }

    /// <summary>
    /// ICU's Chinese sort orders have marks for an index, each right before the first character of its group.
    /// https://www.unicode.org/reports/tr35/tr35-collation.html#Collation_Indexes
    /// </summary>
    private sealed class ChineseGroups(IComparer<string?> comparer, (string Mark, string Letter)[] groups)
    {
        private const char MarkPrefix = '\uFDD0';
        // These follow the characters in every one of the orders, and marks an order doesn't have follow everything.
        private static readonly string[] After = ["a", "ㄅ"];

        private static readonly (string Mark, string Letter)[][] AllGroups =
        [
            [..Enumerable.Range('A', 26).Select(c => ($"{MarkPrefix}{(char)c}", $"{(char)c}"))],
            [..Enumerable.Range(1, 64).Select(strokes => ($"{MarkPrefix}{(char)(0x2800 + strokes)}", $"{strokes}劃"))],
            [..Enumerable.Range('ㄅ', 'ㄩ' - 'ㄅ' + 1).Select(c => ($"{MarkPrefix}{(char)c}", $"{(char)c}"))],
        ];

        public static ChineseGroups? Of(IComparer<string?> comparer)
        {
            var groups = AllGroups.FirstOrDefault(all => comparer.Compare(all[0].Mark, "一") < 0);
            if (groups is null || IsAfter("一", comparer)) return null;
            return new ChineseGroups(comparer,
                [..groups.Where(g => !IsAfter(g.Mark, comparer)).OrderBy(g => g.Mark, comparer)]);
        }

        private static bool IsAfter(string text, IComparer<string?> comparer) =>
            After.Any(after => comparer.Compare(text, after) >= 0);

        public string? Find(string word)
        {
            if (IsAfter(word, comparer)) return null;
            var (from, to) = (0, groups.Length);
            while (from < to)
            {
                var middle = (from + to) / 2;
                if (comparer.Compare(groups[middle].Mark, word) <= 0) from = middle + 1;
                else to = middle;
            }
            return from == 0 ? null : groups[from - 1].Letter;
        }
    }
}
