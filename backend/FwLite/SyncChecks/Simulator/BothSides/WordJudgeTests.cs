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

    private static List<string> Judge(string inFlex, string inFwLite, string result) =>
        new WordJudge(State("S0 S1 S1a:S1 S1b:S1 S2"), [new("x", true, State(inFlex)), new("l", false, State(inFwLite))], State(result), new(FlexWinsTexts: true, DeleteWins: true)).Judge();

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
}
