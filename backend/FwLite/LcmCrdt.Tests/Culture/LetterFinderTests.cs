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
    [InlineData("th", "เกาะ แก ไข่ โขน เ", "ก ข เ")]
    [InlineData("lo", "ເກົ່າ ແກະ ໄຂ່", "ກ ຂ")]
    // the sort skips ฯ
    [InlineData("th", "ลา ฯลฯ เสือ หมา", "ล ส ห")]
    // the letter is without the tone, whichever word comes first
    [InlineData("vi", "ậm ộc ợt", "â ô ơ")]
    // these sort as "ae" and "oe"
    [InlineData("fr", "ærien azur œuf olive zéro", "a o z")]
    public void FindLetters_FollowsTheLanguage(string locale, string words, string expected)
    {
        Letters(IcuCollator.FromLocale(locale), words).Should().Be(expected);
        Letters(IcuCollator.FromLocale(locale), words.Normalize(NormalizationForm.FormD)).Should().Be(expected);
    }

    [Theory]
    [InlineData("&g < g'' <<< G'' < gh", "ga g'a gha ha g'o", "g g' gh h")]
    [InlineData("&z < ''", "'a zoo ba", "b z '")]
    [InlineData("&[last secondary ignorable] <<< ʔ", "ʔaba aca ʔabo ba ʔ", "# a b")]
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
    [InlineData("", "ሀገር ሁሉ ህዝብ ለሊት ልብ ቀን ቈላ", "ሀ ለ ቀ ቈ")]
    [InlineData("", "ሁሉ ህዝብ ልብ", "ሀ ለ")]
    // the project sorts one form elsewhere, so the consonant has words in two places
    [InlineData("&ለ < ሁ", "ሀገር ሁሉ ህዝብ ለሊት ልብ ሎሚ", "ሀ ለ ሁ ል")]
    // letters with the same sound sort as one
    [InlineData("&ሀ << ሐ << ኀ &ሁ << ሑ &ህ << ሕ &ሰ << ሠ &ሱ << ሡ", "ሑዳ ሀገር ሁሉ ኀይል ሕዝብ ህግ ሠላም ሰው ሡሳ ሱቅ", "ሀ ሰ")]
    // letters of other languages than Amharic
    [InlineData("", "ለሊት ⶀa መሬት ᎀa ᎁa ⶠa ⶡa ⶨa ሰው ꬁa ꬃa", "ለ መ ᎀ ሰ ꬁ ⶠ ⶨ")]
    public void FindLetters_OfEthiopic_AreItsConsonants(string rules, string words, string expected)
    {
        Letters(IcuCollator.FromRules(rules), words).Should().Be(expected);
    }

    [Theory]
    [InlineData("zh", "爱 八 丁 国 好 山 张 赵 中 abc 12", "# A B D G H S Z a")]
    [InlineData("zh-Hant", "一 丁 人 山 水 好 愛 abc", "1劃 2劃 3劃 4劃 6劃 13劃 a")]
    [InlineData("zh", "爱 中 zoo", "A Z z")]
    [InlineData("zh-u-co-zhuyin", "八 丁 你 国 abc", "ㄅ ㄉ ㄋ ㄍ a")]
    [InlineData("zh-u-co-zhuyin", "八 国 ㄇㄚ", "ㄅ ㄍ ㄇ")]
    [InlineData("zh-Hant", "一 ㄅㄚ ㄇㄚ", "1劃 ㄅ ㄇ")]
    // no order that has groups, so each character is its own
    [InlineData("zyb-Hani", "一 丁 人 山 山水", "一 丁 人 山")]
    public void FindLetters_OfChinese_AreTheGroupsOfTheSortOrder(string locale, string words, string expected)
    {
        Letters(IcuCollator.FromLocale(locale), words).Should().Be(expected);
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
