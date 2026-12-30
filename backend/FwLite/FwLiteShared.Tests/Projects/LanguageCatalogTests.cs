using FwLiteShared.Projects;
using SIL.WritingSystems;

namespace FwLiteShared.Tests.Projects;

public class LanguageCatalogTests(LanguageCatalogTests.Fixture fixture) : IClassFixture<LanguageCatalogTests.Fixture>
{
    public class Fixture
    {
        public LanguageCatalog Catalog { get; } = new();
    }

    private LanguageSuggestion[] Search(string query) => fixture.Catalog.Search(query);

    [Theory]
    [InlineData("German", "de")]
    [InlineData("deutsch", "de")]
    [InlineData("THAI", "th")]
    [InlineData("ไทย", "th")]
    [InlineData("Tok Pisin", "tpi")]
    [InlineData("francais", "fr")]
    [InlineData("Français", "fr")]
    [InlineData("cofan", "con")]
    [InlineData("swahili", "sw")]
    [InlineData("chinese", "zh")]
    [InlineData("seh", "seh")]
    [InlineData("deu", "de")]
    [InlineData("swh", "sw")]
    [InlineData("en", "en")]
    [InlineData("Mandarin", "zh")]
    [InlineData("cmn", "zh")]
    [InlineData("中文", "zh")]
    [InlineData("literary arabic", "ar")]
    [InlineData("arb", "ar")]
    [InlineData("kiche", "quc")]
    [InlineData("K\u02bciche\u02bc", "quc")]
    [InlineData("sena malawi", "swk")]
    public void FindsALanguageFirst(string query, string code)
    {
        Search(query).First().Code.Should().Be(code);
    }

    [Fact]
    public void SaysWhatTellsSimilarLanguagesApart()
    {
        var results = Search("sena");

        results.First().Should().Be(new LanguageSuggestion("seh", "Sena", null, "Mozambique", 0));
        results.Should().ContainSingle(l => l.Code == "swk").Which.Country.Should().Be("Malawi");
    }

    [Fact]
    public void SaysWhichOtherNameMatched()
    {
        Search("chisena").Should().Contain(l => l.Code == "seh" && l.Name == "Sena" && l.MatchedName == "Chisena");
    }

    [Fact]
    public void AMemberOfAMacrolanguageIsNotListedTwice()
    {
        Search("swahili").Should().NotContain(l => l.Code == "swh");
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("a")]
    [InlineData("'")]
    [InlineData(",")]
    [InlineData("''")]
    [InlineData("no language has this name")]
    [InlineData("qaa")]
    [InlineData("unlisted")]
    public void FindsNothing(string query)
    {
        Search(query).Where(l => l.Code is "qaa" || query != "qaa").Should().BeEmpty();
    }

    [Fact]
    public void AllResultsAreCodesThatAProjectCanUse()
    {
        foreach (var query in new[] { "an", "sw", "la", "zh", "qa" })
        {
            var results = Search(query);
            results.Should().HaveCountLessThanOrEqualTo(LanguageCatalog.MaxResults).And.OnlyHaveUniqueItems(l => l.Code);
            results.Should().OnlyContain(l => IetfLanguageTag.IsValid(l.Code) && !l.Code.Contains('-') && l.Name != "");
        }
    }
}
