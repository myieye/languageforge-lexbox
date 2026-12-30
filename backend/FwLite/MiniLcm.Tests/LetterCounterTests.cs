using MiniLcm.Culture;

namespace MiniLcm.Tests;

public class LetterCounterTests
{
    private static Dictionary<string, int> Count(params string[] words)
    {
        var counter = new LetterCounter();
        foreach (var word in words) counter.AddWord(new MultiString { { "en", word } }, []);
        return counter.GetResult().Single().Letters.ToDictionary(l => l.Letter, l => l.WordCount);
    }

    [Fact]
    public void CountsALetterOncePerWord_WhateverItsMarksAndCase()
    {
        // open o with an acute, a grave, and with a tilde and an acute
        Count("Ɔ\u0301ɔ\u0300", "ɔ\u0303\u0301").Should().BeEquivalentTo(new Dictionary<string, int>
        {
            ["ɔ"] = 2, ["ɔ\u0301"] = 1, ["ɔ\u0300"] = 1, ["ɔ\u0303"] = 1, ["ɔ\u0303\u0301"] = 1,
        });
    }

    [Fact]
    public void CountsLetters_ButNotPunctuationDigitsOrMarksWithoutALetter()
    {
        Count("-kʼa’ 12, \u0301ʔ").Keys.Should().BeEquivalentTo(["k", "ʼ", "a", "’", "ʔ"]);
    }

    [Fact]
    public void ReadsCharactersOutsideTheBasicPlane()
    {
        Count("𞤀𞤣").Keys.Should().BeEquivalentTo(["𞤢", "𞤣"]); // Adlam has capitals
    }

    [Fact]
    public void SkipsEmptyFormsAndRecordings()
    {
        var counter = new LetterCounter();
        counter.AddWord(new MultiString { { "en", " " }, { "en-Zxxx-x-audio", "abc.wav" } }, []);
        counter.GetResult().Should().BeEmpty();
    }

    [Fact]
    public void KeepsTheMostUsedLetters_WhenAWritingSystemHasThousands()
    {
        var characters = Enumerable.Range(0x4E00, LetterCounter.MaxLetters + 10).Select(c => ((char)c).ToString()).ToArray();
        var letters = Count([..characters, characters[^1]]);
        letters.Should().HaveCount(LetterCounter.MaxLetters);
        letters.First().Should().Be(new KeyValuePair<string, int>(characters[^1], 2));
    }
}
