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
/// Three scripts would have too many of these. Ethiopic syllables go by their consonant, Tibetan stacks by their root
/// letter, and Chinese characters by the groups of the sort order: the first letter of the sound, or the number of strokes.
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
        var sections = new List<(string Letter, int Start, string OwnLetter)>();
        var chineseGroups = ChineseGroups.Of(comparer);
        var ethiopicConsonants = new EthiopicConsonants(comparer);
        var tibetanRoots = new TibetanRoots(comparer);
        // What the last section stands for. A Chinese group is not a letter that a word can start with.
        string? current = null, chineseGroup = null, currentConsonant = null;
        for (var i = 0; i < count; i++)
        {
            var word = headwords[ascending ? i : count - 1 - i];
            if (string.IsNullOrEmpty(word))
            {
                if (i == 0) sections.Add(("", 0, ""));
                continue;
            }
            if (chineseGroups?.Find(word) is { } group)
            {
                if (group == chineseGroup) continue;
                (current, chineseGroup, currentConsonant) = (null, group, null);
                sections.Add((group, i, group));
                continue;
            }
            if (current is not null && IsInSection(word, current, comparer)) continue;
            var letter = LetterOf(word, comparer);
            // Words without a letter come before the first one. Any others belong to the letter around them.
            if (letter is null)
            {
                if (i == 0) sections.Add(("", 0, ""));
                continue;
            }
            var ownLetter = letter;
            var consonant = ethiopicConsonants.Of(letter) ?? tibetanRoots.Of(letter) ?? TamilConsonantOf(letter);
            if (consonant is not null)
            {
                if (consonant == currentConsonant) continue;
                // A project can sort some forms of a consonant elsewhere. Those keep their own letter.
                var elsewhere = sections.FindIndex(s => s.Letter == consonant);
                if (elsewhere < 0) letter = consonant;
                else if (letter == consonant) sections[elsewhere] = sections[elsewhere] with { Letter = sections[elsewhere].OwnLetter };
            }
            // "æon" sorts as "aeon", so if it comes first, its letter is A once a word like "azure" follows
            if (current is not null && IsInSection(current, letter, comparer)) sections[^1] = (letter, sections[^1].Start, ownLetter);
            else sections.Add((letter, i, ownLetter));
            (current, chineseGroup, currentConsonant) = (letter, null, consonant);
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
        // The sort may skip the word's first characters, such as a hyphen or a glottal stop
        while (word.Length > 0 && IsSkipped(word[..FirstRuneLength(word)], comparer)) word = word[FirstRuneLength(word)..];
        var beginning = ShortestSectionOf(word, comparer);
        if (beginning is null) return null;
        // Characters that aren't letters to Unicode can still be letters of an alphabet that sorts them like one.
        if (!IsLetter(word, 0) && comparer.Compare(beginning, "9" + Highest) <= 0 && !IsInPlainAlphabet(beginning, comparer))
            return null;
        return WithoutOtherMarks(beginning, comparer).Normalize(NormalizationForm.FormC);
    }

    private static int FirstRuneLength(string text) => Rune.GetRuneAt(text, 0).Utf16SequenceLength;

    /// <summary>Whether the text makes no difference in front of something else.</summary>
    private static bool IsSkipped(string text, IComparer<string?> comparer) =>
        comparer.Compare(text + Highest + Highest, $"{Highest}{Lowest}") > 0;

    /// <summary>In "ậ" the dot, which isn't part of the letter, comes before the circumflex, which is.</summary>
    private static string WithoutOtherMarks(string letter, IComparer<string?> comparer)
    {
        for (var i = letter.Length - 1; i > 0; i--)
        {
            if (char.GetUnicodeCategory(letter[i]) != UnicodeCategory.NonSpacingMark) continue;
            var shorter = letter.Remove(i, 1);
            if (IsInSection(letter, shorter, comparer)) letter = shorter;
        }
        return letter;
    }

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

    /// <summary>Tamil sorts a consonant without a vowel, as in ஸ்ரீ, as a letter of its own right before the consonant.</summary>
    private static string? TamilConsonantOf(string letter) =>
        letter is [>= 'க' and <= 'ஹ'] or [>= 'க' and <= 'ஹ', '்'] ? letter[..1] : null;

    /// <summary>
    /// The first of the forms a consonant has with each vowel. Unicode has most of them in rows of eight.
    /// Consonants that the project sorts as one, such as ሀ and ሐ in Amharic, are one letter.
    /// </summary>
    private sealed class EthiopicConsonants(IComparer<string?> comparer)
    {
        private const string OaForms = "ለመረሰሸበተቸነኘአዘደዸጀጠጨጰፐ";
        private static readonly string[] Main = [..Enumerable.Range(0, 43).Select(row => $"{(char)(0x1200 + 8 * row)}")];
        private readonly Dictionary<string, string> _known = [];

        public string? Of(string letter)
        {
            if (letter is not [var syllable] || FirstForm(syllable) is not { } firstForm) return null;
            var consonant = firstForm.ToString();
            if (_known.TryGetValue(consonant, out var known)) return known;
            return _known[consonant] = Main.Where(other => IsInSection(consonant, other, comparer)).Order(comparer).FirstOrDefault(consonant);
        }

        private static char? FirstForm(char syllable) => syllable switch
        {
            >= '\u1200' and <= '\u1357' or >= '\u2DA0' and <= '\u2DDE' or >= '\uAB20' and <= '\uAB2E' => (char)(syllable & ~7),
            // the labialized forms of four consonants
            >= '\u1380' and <= '\u138F' => (char)(syllable & ~3),
            // one form each of nineteen consonants
            >= '\u2D80' and <= '\u2D92' => OaForms[syllable - 0x2D80],
            // these rows have no first form
            >= '\uAB01' and <= '\uAB16' => (char)((syllable & ~7) + 1),
            _ => null,
        };
    }

    /// <summary>
    /// The Tibetan sort order puts a stack or a prefixed letter, such as སྐ and དཀ, right after the letter it is built on (ཀ).
    /// A sort order that goes by the first letter instead has no letters for these.
    /// </summary>
    private sealed class TibetanRoots(IComparer<string?> comparer)
    {
        private const string Alphabet = "ཀཁགངཅཆཇཉཏཐདནཔཕབམཙཚཛཝཞཟའཡརལཤསཧཨ";
        private const int SubjoinedOffset = 'ྐ' - 'ཀ';
        // Letters for foreign words, each a mirrored one of the alphabet and sorted among its stacks
        private static readonly Dictionary<char, char> Mirrored = new() { ['ཊ'] = 'ཏ', ['ཋ'] = 'ཐ', ['ཌ'] = 'ད', ['ཎ'] = 'ན', ['ཥ'] = 'ཤ' };
        private readonly Dictionary<string, string?> _known = [];

        public string? Of(string letter)
        {
            if (letter[0] is < 'ཀ' or > 'ཬ') return null;
            if (_known.TryGetValue(letter, out var known)) return known;
            var root = Alphabet.Select(c => c.ToString()).Where(c => comparer.Compare(c, letter) <= 0).Max(comparer);
            return _known[letter] = root is not null && letter.Any(c => FullForm(c) == root[0]) ? root : null;
        }

        private static char FullForm(char c)
        {
            if (c is >= 'ྐ' and <= 'ྼ') c = (char)(c - SubjoinedOffset);
            return Mirrored.GetValueOrDefault(c, c);
        }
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
