using Xunit.Abstractions;

namespace SyncChecks.Replay;

/// <summary>Only for this throwaway branch: the commits whose known failures claude/lab-variant-links takes off the list</summary>
public class EmptiedReferenceReplays(ITestOutputHelper output) : ReplayTests(output)
{
    [Theory]
    [InlineData("2612c66affb0")]
    [InlineData("b6e15dc63109")]
    [InlineData("a57a55e0f7d1")]
    [InlineData("4cebe65071e9")]
    [InlineData("5f0db1e9c379")]
    [InlineData("cdaa868cb260")]
    [InlineData("89ec3eceb976")]
    public Task SyncGivesWhatFlexMade(string after) => Replay(ReplayPairs.All.Single(p => p.After == after).Before, after);
}
