using System.Text;
using LcmCrdt.Culture;
using MiniLcm.Culture;
using SIL.WritingSystems;

namespace LcmCrdt.Tests.Culture;

public class LetterFinderTests
{
    private static string Letters(IComparer<string?> collator, string words)
    {
        var sorted = words.Split(' ').Order(collator).ToArray();
        var ascending = LetterFinder.FindLetters(sorted, collator, true);
        var descending = LetterFinder.FindLetters([..sorted.Reverse()], collator, false);

        ascending.Select(l => l.Index).Should().BeInAscendingOrder().And.OnlyHaveUniqueItems();
        // both directions cut the list at the same places
        var ends = descending.Select(l => sorted.Length - l.Index).Reverse();
        ends.Should().Equal(ascending.Skip(1).Select(l => l.Index).Append(sorted.Length));
        return string.Join(' ', ascending.Select(l => l.Letter == "" ? "#" : l.Letter));
    }

    [Theory]
    [InlineData("en", "Ábel abc Zoo éa eb", "a e Z")]
    [InlineData("sv", "ab zoo ås äta öl", "a z å ä ö")]
    [InlineData("es", "nada ñu ocho", "n ñ o")]
    [InlineData("cs", "cep čaj ha cha ihned", "c č h ch i")]
    [InlineData("vi", "an ăn ấn âm bà đi da", "a ă â b d đ")]
    [InlineData("tr", "ılık iki hız", "h ı i")]
    [InlineData("hi", "कि कमल खा", "क ख")]
    [InlineData("ar", "ابن أب باب", "ا ب")]
    // the vowel is written first, but the word sorts by the consonant after it
    [InlineData("th", "กา เกาะ แก ขา ไข่", "ก ข")]
    public void FindLetters_FollowsTheLanguage(string locale, string words, string expected)
    {
        Letters(IcuCollator.FromLocale(locale), words).Should().Be(expected);
        Letters(IcuCollator.FromLocale(locale), words.Normalize(NormalizationForm.FormD)).Should().Be(expected);
    }

    [Theory]
    [InlineData("&g < g'' <<< G'' < gh", "ga g'a gha ha g'o", "g g' gh h")]
    [InlineData("&z < ''", "'a zoo ba", "b z '")]
    [InlineData("&n < ng < ngg", "nab nga ngga ngo oa", "n ng ngg o")]
    // characters without a standard meaning, which some fonts use for letters
    [InlineData("", "zoo \uF25Aa", "z \uF25A")]
    public void FindLetters_FollowsCustomRules(string rules, string words, string expected)
    {
        Letters(IcuCollator.FromRules(rules), words).Should().Be(expected);
    }

    [Theory]
    [InlineData("", "-ab -zo ba ca", "# b c")]
    [InlineData("[alternate shifted]", "ab -ac b -c d", "a b c d")]
    [InlineData("[alternate shifted]", "-aa ab", "a")]
    public void FindLetters_NeverMakesALetterOfAHyphen(string rules, string words, string expected)
    {
        Letters(IcuCollator.FromRules(rules), words).Should().Be(expected);
    }

    [Theory]
    // the sort puts stress and tone marks before the digits, away from the letters they are written with
    [InlineData("ˈaba ˌbala ꜜa aˈb ba", "# a b")]
    [InlineData("ʔa ʼa ʰa ha ŋa ǃa", "h ŋ ʔ ʼ ǃ")]
    public void FindLetters_NeverMakesALetterOfAStressMark(string words, string expected)
    {
        Letters(IcuCollator.Root(), words).Should().Be(expected);
    }

    [Fact]
    public void FindLetters_OfKorean_AreItsInitialConsonants()
    {
        Letters(IcuCollator.FromLocale("ko"), "가 각 거 까 나 노 하").Should().Be("\u1100 \u1101 \u1102 \u1112");
    }

    [Theory]
    [InlineData("a A|b B|ng Ng|n N|'|e E", "ab Ab ba nga na 'a ea -b", "# a b ng n ' e")]
    [InlineData("'|a|7|ˈ|b", "'a a 7a ˈa b -b", "# ' a 7 ˈ b")]
    // digits that aren't in the alphabet sort after it
    [InlineData("a|b", "a b 3a", "a b")]
    public void FindLetters_FollowsAnAlphabetGivenAsAPlainList(string alphabet, string words, string expected)
    {
        var collation = new SimpleRulesCollationDefinition("standard") { SimpleRules = alphabet.Replace('|', '\n') };
        collation.Validate(out var error).Should().BeTrue(error);
        Letters(IcuCollator.FromRules(collation.CollationRules), words).Should().Be(expected);
    }

    [Fact]
    public void FindLetters_OfNothing()
    {
        LetterFinder.FindLetters([], IcuCollator.Root(), true).Should().BeEmpty();
        LetterFinder.FindLetters([null, "", "12"], IcuCollator.Root(), true).Should().Equal(new EntryLetter("", 0));
    }

    [Fact]
    public void FindLetters_StaysInListOrder_WithAComparerThatKnowsNoSections()
    {
        string[] words = ["apple", "banana", "bean"];
        var letters = LetterFinder.FindLetters(words, StringComparer.InvariantCultureIgnoreCase, true);
        letters.Should().Equal(new EntryLetter("a", 0), new EntryLetter("b", 1));
    }
}
