namespace SyncChecks.Simulator.BothSides;

/// <summary>The order of meanings and subsenses. The orders that are right are those that two FieldWorks users get from Chorus for the same edits.</summary>
public class WordJudgeTests
{
    [Theory]
    // FieldWorks swaps the subsenses of S1, and FwLite moves the first meaning to the end or the last one to the start
    [InlineData("S0 S1 S1b:S1 S1a:S1 S2", "S1 S1a:S1 S1b:S1 S2 S0", "S1 S1b:S1 S1a:S1 S2 S0")]
    [InlineData("S0 S1 S1b:S1 S1a:S1 S2", "S2 S0 S1 S1a:S1 S1b:S1", "S2 S0 S1 S1b:S1 S1a:S1")]
    // FieldWorks moves a subsense to S0, which takes it along
    [InlineData("S0 S1a:S0 S1 S1b:S1 S2", "S1 S1a:S1 S1b:S1 S2 S0", "S1 S1b:S1 S2 S0 S1a:S0")]
    // FieldWorks makes a subsense the last meaning
    [InlineData("S0 S1 S1b:S1 S2 S1a", "S2 S0 S1 S1a:S1 S1b:S1", "S2 S0 S1 S1b:S1 S1a")]
    public void BothChangesOfTheOrderCanStay(string inFlex, string inFwLite, string result) => Judge(inFlex, inFwLite, result).Should().BeEmpty();

    [Theory]
    [InlineData("S0 S1 S1b:S1 S1a:S1 S2", "S1 S1a:S1 S1b:S1 S2 S0", "S1 S1a:S1 S1b:S1 S2 S0", "ORDER of the subsenses of S1 is [S1a S1b], not [S1b S1a]")]
    [InlineData("S0 S1 S1b:S1 S1a:S1 S2", "S1 S1a:S1 S1b:S1 S2 S0", "S0 S1 S1b:S1 S1a:S1 S2", "ORDER of M is [S0 S1 S2], not [S1 S2 S0]")]
    [InlineData("S0 S1 S1b:S1 S2 S1a", "S0 S1 S1a:S1 S1b:S1 S2", "S1a S0 S1 S1b:S1 S2", "PLACE of S1a by x in M is behind nothing, not 'S2': [S1a S0 S1 S2]")]
    public void AChangeOfTheOrderThatIsGoneIsFound(string inFlex, string inFwLite, string result, string finding) => Judge(inFlex, inFwLite, result).Should().Equal(finding);

    [Theory]
    // S1a is a subsense of S1, but it isn't with it
    [InlineData("S1a:S1 S0 S1 S1b:S1 S2", "ORDER of M with its subsenses is [S1a S0 S1 S1b S2], not [S0 S1 S1a S1b S2]")]
    [InlineData("S0 S1 S2 S1a:S1 S1b:S1", "ORDER of M with its subsenses is [S0 S1 S2 S1a S1b], not [S0 S1 S1a S1b S2]")]
    public void ASubsenseAwayFromItsParentIsFound(string result, string finding) =>
        Judge("S0 S1 S1a:S1 S1b:S1 S2", "S0 S1 S1a:S1 S1b:S1 S2", result).Should().Equal(finding);

    [Theory]
    [InlineData("S1 S1b:S1 S1a:S1 S2 S0", true)]
    [InlineData("S1 S1a:S1 S1b:S1 S2 S0", false)]
    [InlineData("S0 S1 S1b:S1 S1a:S1 S2", false)]
    public void WhenBothMove_SubsensesAreJudgedAmongThemselves(string result, bool isRight) =>
        Judge("S0 S1 S1b:S1 S1a:S1 S2", "S1 S1a:S1 S1b:S1 S2 S0", result, bothMove: true).Should().HaveCount(isRight ? 0 : 1);

    private static List<string> Judge(string inFlex, string inFwLite, string result, bool bothMove = false) =>
        new WordJudge(State("S0 S1 S1a:S1 S1b:S1 S2"), [new("x", true, State(inFlex)), new("l", false, State(inFwLite))], State(result), new(FlexWinsTexts: true, DeleteWins: true, bothMove)).Judge();

    /// <param name="senses">The meanings of one word in FwLite's order, a subsense with its parent behind a colon</param>
    private static WordState State(string senses)
    {
        var state = new WordState(new() { ["M"] = "here" }, new() { ["M"] = [.. senses.Split(' ').Select(sense => sense.Split(':')[0])] });
        foreach (var parts in senses.Split(' ').Select(sense => sense.Split(':')))
        {
            state.Values[parts[0]] = "here";
            state.Values[$"{parts[0]}@"] = "M";
            if (parts.Length > 1) state.Values[$"{parts[0]}^"] = parts[1];
        }
        return state;
    }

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
