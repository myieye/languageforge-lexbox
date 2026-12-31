namespace SyncChecks.Simulator.BothSides;

public class WordJudgeTests
{
    private static WordState Word(string order, string? parentOfS2 = null) =>
        new(parentOfS2 is null ? [] : new() { ["S2^"] = parentOfS2 }, new() { ["M"] = order.Split(' ') });

    private static List<string> Judge(string result, bool bothMove, WordState inFlex, WordState inFwLite) =>
        new WordJudge(Word("S0 S1 S1a S1b S2"), [new Author("x", true, inFlex), new Author("l", false, inFwLite)], Word(result), new Rules(true, true, bothMove)).Judge();

    [Theory]
    [InlineData("S2 S1 S1a S1b S0", true)]
    [InlineData("S2 S0 S1 S1a S1b", false)] // only the move to the front
    [InlineData("S1 S1a S1b S2 S0", false)] // only the move to the end
    [InlineData("S0 S1 S1a S1b S2", false)] // none
    [InlineData("S2 S1 S1b S1a S0", false)] // one that nobody moved
    public void WhenBothMove_EachIsWhereItWasPut(string result, bool isRight)
    {
        var (lastFirst, firstLast) = (Word("S2 S0 S1 S1a S1b"), Word("S1 S1a S1b S2 S0"));
        Judge(result, bothMove: true, lastFirst, firstLast).Should().HaveCount(isRight ? 0 : 1);
        Judge(result, bothMove: true, firstLast, lastFirst).Should().HaveCount(isRight ? 0 : 1);
    }

    [Theory]
    [InlineData("S2 S0 S1 S1a S1b", true)]
    [InlineData("S1 S1a S1b S2 S0", true)]
    [InlineData("S2 S1 S1a S1b S0", false)]
    public void Otherwise_OneOrderWins(string result, bool isRight) =>
        Judge(result, bothMove: false, Word("S2 S0 S1 S1a S1b"), Word("S1 S1a S1b S2 S0")).Should().HaveCount(isRight ? 0 : 1);

    [Fact]
    public void WhenBothMakeTheSameMove_ItIsDoneOnce() =>
        Judge("S2 S0 S1 S1a S1b", bothMove: true, Word("S2 S0 S1 S1a S1b"), Word("S2 S0 S1 S1a S1b")).Should().BeEmpty();

    [Fact]
    public void WhenAnItemGotAnotherParent_OneOrderWins() =>
        Judge("S1 S1a S1b S2 S0", bothMove: true, Word("S0 S2 S1 S1a S1b", parentOfS2: "S0"), Word("S1 S1a S1b S2 S0")).Should().NotContain(finding => finding.StartsWith("ORDER"));
}
