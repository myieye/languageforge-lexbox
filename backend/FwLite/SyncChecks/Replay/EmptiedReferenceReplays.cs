using Xunit.Abstractions;

namespace SyncChecks.Replay;

/// <summary>Only for this throwaway branch: every commit whose known failures the fix for emptied references takes off the lists</summary>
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
    [InlineData("c53a530d84e1")]
    [InlineData("8b74151edd13")]
    [InlineData("61e79327ccf5")]
    [InlineData("669b9af703c7")]
    [InlineData("416f0dcfee43")]
    [InlineData("2f6153c2226d")]
    [InlineData("b862c9104873")]
    [InlineData("1dfdb749997e")]
    [InlineData("f107578de4ff")]
    [InlineData("d4206a7769a6")]
    [InlineData("2e25a7bdc648")]
    [InlineData("3a915dd34cbc")]
    [InlineData("31c55fa6f091")]
    [InlineData("f531bb5eea10")]
    [InlineData("b86fb585b2f9")]
    [InlineData("dbd16b871c84")]
    [InlineData("7fb4f4fb1be3")]
    [InlineData("b7dc3f74e90d")]
    public Task SyncGivesWhatFlexMade(string after) => Replay(ReplayPairs.All.Single(p => p.After == after).Before, after);
}
