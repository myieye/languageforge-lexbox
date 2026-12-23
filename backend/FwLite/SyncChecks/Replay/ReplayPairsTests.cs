namespace SyncChecks.Replay;

public class ReplayPairsTests
{
    private static RevisionPair Pair(string after, params string[] changes) => new("before", after, changes);

    [Fact]
    public void ChooseVaried_StartsWithTheRarestKindAndPrefersCommitsThatCoverMore()
    {
        const string gloss = "LexSense.Gloss changed";
        const string definition = "LexSense.Definition changed";
        const string comment = "LexEntry.Comment changed";
        RevisionPair[] pairs = [Pair("a", gloss), Pair("b", gloss), Pair("c", comment), Pair("d", comment, gloss), Pair("e", definition)];
        ReplayPairs.ChooseVaried(pairs, 3).Select(p => p.After).Should().Equal("e", "d", "c");
        ReplayPairs.ChooseVaried(pairs, 100).Should().BeEquivalentTo(pairs);
    }

    [Fact]
    public void VariedPairs_CoverEveryKindOfSupportedChange()
    {
        ReplayPairs.Varied.Should().HaveCount(ReplayPairs.PairsPerRun).And.OnlyHaveUniqueItems();
        ReplayPairs.Varied.SelectMany(p => p.SupportedChanges).Distinct()
            .Should().BeEquivalentTo(ReplayPairs.All.SelectMany(p => p.SupportedChanges).Distinct());
    }
}
