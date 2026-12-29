using System.Globalization;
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
        ascending.Select(l => l.Letter).Should().OnlyHaveUniqueItems();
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
    // hamza and vowel marks
    [InlineData("ar", "أحمد إبل آل ابن بَيت باب تَمر مؤمن", "ا ب ت م")]
    [InlineData("ur", "آم اب بات بھائی پانی ٹماٹر ہاتھ یہ", "ا آ ب بھ پ ٹ ہ ی")]
    [InlineData("fa", "آب اب پدر چای ژاله کتاب گل", "آ ا پ چ ژ ک گ")]
    // points
    [InlineData("he", "אָב אבא בַּיִת בית שָׁלוֹם שׂמח", "א ב ש")]
    [InlineData("hi", "आम इमली क्षमा कमल ख़बर खत ज्ञान श्री", "आ इ क ख ज श")]
    [InlineData("bn", "আম কমল ক্ষমা খবর ড ড়", "আ ক খ ড")]
    // a consonant without a vowel sorts before those with one
    [InlineData("ta", "அம்மா ஆடு க்ரீம் கல் கை ஸ்ரீ ஸகரம்", "அ ஆ க ஸ")]
    [InlineData("root", "ក្រ កា ខ្មែរ គោ អា", "ក ខ គ អ")]
    [InlineData("km", "ក្រ កា ខ្មែរ គោ", "ក ខ គ")]
    [InlineData("my", "ကောင်း ကျောင်း ခေါင်း ငါး", "က ခ င")]
    [InlineData("chr", "ᎠᎹ ᎡᎶᎯ ᎦᏙ ᎧᏫ", "Ꭰ Ꭱ Ꭶ Ꭷ")]
    [InlineData("nqo", "ߊ߬ ߋ ߓߊ ߞߏ", "ߊ ߋ ߓ ߞ")]
    [InlineData("ff-Adlm", "𞤢𞤣 𞤢𞤤 𞤦𞤢 𞤨𞤵", "𞤢 𞤦 𞤨")]
    [InlineData("ja", "あい アイ いぬ かき がく ガス はな ばら ぱん", "あ い か は")]
    // Tai Viet and New Tai Lue write vowels before their consonant like Thai
    [InlineData("root", "ꪵꪀ ꪶꪀ ꪵꪂ ꪻꪎ ꪶꪎ", "ꪀ ꪂ ꪎ")]
    [InlineData("root", "ᦵᦂ ᦶᦂ ᦷᦂ ᦵᦉ ᦷᦉ", "ᦂ ᦉ")]
    [InlineData("lo", "ແກະ ໂຕ ເຫຼົ້າ ຫຼາຍ ໝາ ເໝົາ ແຫນ", "ກ ຕ ຫ")]
    [InlineData("th", "เปล่า เพลง เหมา โหร ใจ เจอ ไทย โทร", "จ ท ป พ ห")]
    // the glottal stop and ejectives, in the characters that people type for them
    [InlineData("haw", "aloha ʻokina ʻai ka", "a k ʻ")]
    [InlineData("root", "ka kʼa kꞌa k'a ʔa ꞌa ʼa ʻa", "ʻ k ʔ ʼ ꞌ")]
    [InlineData("yo", "ẹ́ ẹ e è ọ o gba ga ṣe sa", "e ẹ g gb o ọ s ṣ")]
    // without rules of the project, ng is under n, as in the list
    [InlineData("root", "na nga nya oa", "n o")]
    public void FindLetters_WorksInEveryScript(string locale, string words, string expected)
    {
        Letters(IcuCollator.FromLocale(locale), words).Should().Be(expected);
        Letters(IcuCollator.FromLocale(locale), words.Normalize(NormalizationForm.FormD)).Should().Be(expected);
    }

    [Theory]
    [InlineData("bo", "ཀ་བ དཀར་པོ རྐང་པ སྐད བསྐུལ ཁ་བ འཁོར རྒྱ སྒོ བརྒྱད ང་རྒྱལ སྔོན་པོ ལམ ལྷ་ས", "ཀ ཁ ག ང ལ ཧ")]
    // no word that starts with the root letter itself
    [InlineData("bo", "སྐད རྐང་པ བརྒྱད སྔོན་པོ", "ཀ ག ང")]
    // the letters for foreign words sort among the stacks
    [InlineData("bo", "ཏ ཊ གཏ རྟ ཐ ཋ མཐ", "ཏ ཐ")]
    // an order that goes by the first letter, whatever is under it
    [InlineData("root", "ཀ་བ དཀར་པོ རྐང་པ སྐད ལྷ་ས ཊ ཏ", "ཀ ཊ ཏ ད ར ལ ས")]
    public void FindLetters_OfTibetan_AreItsRootLettersWhereItSortsByThem(string locale, string words, string expected)
    {
        Letters(IcuCollator.FromLocale(locale), words).Should().Be(expected);
    }

    [Theory]
    [InlineData("th", 0x0E01, 0x0E4E)]
    [InlineData("lo", 0x0E81, 0x0ECD)]
    [InlineData("root", 0xAA80, 0xAADD)] // Tai Viet
    [InlineData("root", 0x1980, 0x19C9)] // New Tai Lue
    [InlineData("bo", 0x0F40, 0x0F84, 0x0F90, 0x0FBC)]
    [InlineData("root", 0x0F40, 0x0F84, 0x0F90, 0x0FBC)]
    [InlineData("ar", 0x0621, 0x0655)]
    [InlineData("ur", 0x0621, 0x06D3)]
    [InlineData("he", 0x05B0, 0x05EA)]
    [InlineData("hi", 0x0900, 0x097F)]
    [InlineData("bn", 0x0980, 0x09CE)]
    [InlineData("ta", 0x0B82, 0x0BCD)]
    [InlineData("km", 0x1780, 0x17D3)]
    [InlineData("my", 0x1000, 0x104F)]
    [InlineData("am", 0x1200, 0x137F)]
    [InlineData("chr", 0x13A0, 0x13F5)]
    [InlineData("nqo", 0x07CA, 0x07F3)]
    [InlineData("ff-Adlm", 0x1E900, 0x1E94A)]
    [InlineData("ja", 0x3041, 0x30FE)]
    [InlineData("ko", 0x1100, 0x1112, 0xAC00, 0xAD00)]
    [InlineData("vi", 0x0061, 0x007A, 0x00E0, 0x00FD, 0x0300, 0x0331, 0x1EA0, 0x1EF9)]
    [InlineData("tr", 0x0041, 0x007A, 0x011E, 0x0131)]
    [InlineData("root", 0x0061, 0x007A, 0x0250, 0x02C1, 0x0300, 0x0331, 0xA78B, 0xA78C)] // phonetic letters, glottal stops
    [InlineData("ru", 0x0400, 0x04FF)]
    public void FindLetters_NeverGivesALetterTwice(string locale, params int[] ranges)
    {
        var characters = ranges.Chunk(2)
            .SelectMany(range => Enumerable.Range(range[0], range[1] - range[0] + 1))
            .Where(c => char.IsLetter(char.ConvertFromUtf32(c), 0) || IsMark(c))
            .ToArray();
        var letters = characters.Where(c => !IsMark(c)).ToArray();
        var collator = IcuCollator.FromLocale(locale);
        var random = new Random(1);
        for (var list = 0; list < 200; list++)
        {
            // short lists, so that a letter often has only words that begin with another character
            var words = Enumerable.Range(0, random.Next(2, 40)).Select(_ =>
                string.Concat(random.GetItems(letters, 1).Concat(random.GetItems(characters, random.Next(4))).Select(char.ConvertFromUtf32)));
            Letters(collator, string.Join(' ', words));
        }

        static bool IsMark(int c) => CharUnicodeInfo.GetUnicodeCategory(c)
            is UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark;
    }

    [Theory]
    [InlineData("&g < g'' <<< G'' < gh", "ga g'a gha ha g'o", "g g' gh h")]
    [InlineData("&z < ''", "'a zoo ba", "b z '")]
    [InlineData("&[last secondary ignorable] <<< ʔ", "ʔaba aca ʔabo ba ʔ", "# a b")]
    [InlineData("&n < ng < ngg", "nab nga ngga ngo oa", "n ng ngg o")]
    // one form of a consonant sorts away from the others, before them
    [InlineData("&z < ஸ்", "ஸ்ரீ கல் ஸகரம் ஸாதம்", "ஸ் க ஸ")]
    [InlineData("&z < ሉ", "ሉል ሀገር ለሊት ሊቅ", "ሉ ሀ ለ")]
    [InlineData("&z < སྐ", "སྐད ཀ་བ ཁ་བ", "སྐ ཀ ཁ")]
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
