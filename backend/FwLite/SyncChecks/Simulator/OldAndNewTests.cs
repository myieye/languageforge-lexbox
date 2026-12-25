using Xunit.Abstractions;
using static SyncChecks.Simulator.CustomFieldWorld;

namespace SyncChecks.Simulator;

/// <summary>
/// Custom fields beside an app and a server from before them. The steps run in turn, some in the other build, and pass on their files with
/// SYNC_CHECKS_EXCHANGE. The other build is claude/atomic-sync-real-send-receive with Exchange.cs and OldBuildTests.cs.txt. In turn: 1 here, AnOldApp there, 2 here, 3 here, AnOldServer there, 4 here
/// </summary>
public class OldAndNewTests(ITestOutputHelper output)
{
    [ExchangeFact]
    public async Task Step1_ANewServerAndApp()
    {
        await using var world = await Start(output);
        await world.SetInLite(SingleText, 0, "lite");
        await world.SetInLite(MultiText, 2, "lite");
        await world.Lite.Sync();
        (await world.Merge()).Error.Should().BeNull();
        // Not merged yet when the old app arrives
        await world.SetInLite(MultiText, 0, "newer");
        await world.Lite.Sync();
        await world.Simulation.Export();
    }

    [ExchangeFact]
    public async Task Step2_AfterTheOldApp()
    {
        await using var world = await Import(output);
        var updated = await world.Simulation.ImportDevice("old");
        await world.SettleAndCompare();
        await world.Compare(updated, "the updated app");
        world.FlexText(0, SingleText).Should().Be("en=lite");
        world.FlexText(0, MultiText).Should().Be("en=newer");
        world.FlexText(1, SingleText).Should().Be("en=old");
        world.FlexText(2, MultiText).Should().Be("en=lite");
        world.ServerErrors.Should().BeEmpty();
    }

    /// <summary>One edit is merged before the server is rolled back, and the others wait</summary>
    [ExchangeFact]
    public async Task Step3_BeforeTheOldServer()
    {
        await using var world = await Start(output);
        await world.SetInLite(SingleText, 0, "merged");
        await world.Lite.Sync();
        (await world.Merge()).Error.Should().BeNull();
        await world.SetInLite(SingleText, 1, "waiting");
        await world.SetInLite(MultiText, 1, null);
        await world.SetInLite(MultiText, 4, "waiting");
        await world.Lite.SetGloss(6, 0, "gloss from lite");
        await world.Lite.Sync();
        await world.Simulation.Export();
    }

    [ExchangeFact]
    public async Task Step4_AfterTheOldServer()
    {
        await using var world = await Import(output);
        await world.SettleAndCompare();
        for (var entry = 0; entry < 5; entry++) output.WriteLine($"{entry}: {world.FlexText(entry, SingleText)} | {world.FlexText(entry, MultiText)}");
        world.FlexText(0, SingleText).Should().Be("en=merged");
        world.FlexText(0, MultiText).Should().Be("en=old");
        world.FlexText(3, SingleText).Should().EndWith("=flex beside the old server");
        world.FlexText(4, MultiText).Should().Be("en=waiting");
        world.ServerErrors.Should().BeEmpty();
    }

    private sealed class ExchangeFactAttribute : FactAttribute
    {
        public ExchangeFactAttribute()
        {
            if (Simulation.ExchangeFolder is null) Skip = "Needs the other build";
        }
    }
}
