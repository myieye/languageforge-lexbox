using SyncChecks.Checks;

namespace SyncChecks.Simulator;

/// <summary>What FwLite users see of each other's edits. FLEx has no part in it.</summary>
public class FwLiteUserTests : IAsyncLifetime
{
    private static readonly TimeSpan OneHour = TimeSpan.FromHours(1);
    private Simulation _simulation = null!;

    public async Task InitializeAsync() => _simulation = await Simulation.Start();

    public async Task DisposeAsync() => await _simulation.DisposeAsync();

    [Fact]
    public async Task EditsOfDifferentFields_AllReachEveryone()
    {
        var a = await _simulation.AddFwLiteUser("a");
        var b = await _simulation.AddFwLiteUser("b");
        await a.SetGloss(0, 0, "by a");
        await b.SetGloss(0, 1, "by b");
        await b.SetGloss(0, 0, "por b", "pt");

        await SyncAll(a, b, a);

        foreach (var user in new[] { a, b, await _simulation.AddFwLiteUser("new device") })
        {
            (await user.Glosses(0)).Should().Equal("by a", "by b", "gloss 0.2");
            (await user.Api.GetSense(SimulatedProject.EntryId(0), SimulatedProject.SenseId(0, 0)))!.Gloss["pt"].Should().Be("por b");
        }
    }

    [Fact]
    public async Task SameField_TheLaterEditWins_EvenIfItSyncsFirst()
    {
        var a = await _simulation.AddFwLiteUser("a");
        var b = await _simulation.AddFwLiteUser("b");
        await a.SetGloss(0, 0, "earlier");
        await b.SetGloss(0, 0, "later");

        await SyncAll(b, a, b);

        await ShouldAllHave("later", a, b);
    }

    [Fact]
    public async Task SameField_AFastClockWinsOverALaterEdit()
    {
        var fast = await _simulation.AddFwLiteUser("fast", new DeviceClock(OneHour));
        var right = await _simulation.AddFwLiteUser("right");
        await fast.SetGloss(0, 0, "earlier, on a fast clock");
        await right.SetGloss(0, 0, "later");

        await SyncAll(fast, right, fast);

        await ShouldAllHave("earlier, on a fast clock", fast, right);
    }

    // Lexbox stores times in microseconds, so its copy of a commit can be slightly older than the author's own. See the next test.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AnEditMadeAfterSeeingTheOther_Wins_HoweverSlowTheClock(bool restart)
    {
        var fast = await _simulation.AddFwLiteUser("fast", new DeviceClock(OneHour, wholeMicroseconds: true));
        var slow = await _simulation.AddFwLiteUser("slow", new DeviceClock(-OneHour));

        await CorrectAfterSeeing(fast, slow, restart);

        await ShouldAllHave("correction", fast, slow, await _simulation.AddFwLiteUser("new device"));
    }

    [Fact]
    public async Task AnEditMadeAfterSeeingTheOther_DoesNotReachItsAuthor_KnownFailure()
    {
        var clock = new DeviceClock(OneHour);
        var fast = await _simulation.AddFwLiteUser("fast", clock);
        var slow = await _simulation.AddFwLiteUser("slow", new DeviceClock(-OneHour));
        clock.StopBetweenMicroseconds();

        await CorrectAfterSeeing(fast, slow, restart: false);

        await ShouldAllHave("correction", slow, await _simulation.AddFwLiteUser("new device"));
        List<Finding> findings = [];
        if ((await fast.Glosses(0))![0] != "correction") findings.Add(new Finding(FindingKind.Diverged, "LexSense.Gloss"));
        Verdict.AssertOnlyKnownFailures(nameof(AnEditMadeAfterSeeingTheOther_DoesNotReachItsAuthor_KnownFailure), findings, SimulatorKnownFailures.All);
    }

    private static async Task CorrectAfterSeeing(FwLiteUser first, FwLiteUser corrector, bool restart)
    {
        await first.SetGloss(0, 0, "seen");
        await SyncAll(first, corrector);
        (await corrector.Glosses(0))![0].Should().Be("seen");
        if (restart) await corrector.Restart();
        await corrector.SetGloss(0, 0, "correction");
        await SyncAll(corrector, first, corrector, first);
    }

    [Fact]
    public async Task EditsAtTheSameMoment_KeepTheirOrder()
    {
        var clock = new DeviceClock();
        var a = await _simulation.AddFwLiteUser("a", clock);
        var b = await _simulation.AddFwLiteUser("b");
        clock.Stop();
        await a.SetGloss(0, 0, "first");
        await a.SetGloss(0, 0, "second");
        await a.Restart();
        await a.SetGloss(0, 0, "third");

        await SyncAll(a, b);

        await ShouldAllHave("third", a, b);
    }

    [Fact]
    public async Task ADelete_WinsOverALaterEdit()
    {
        var a = await _simulation.AddFwLiteUser("a");
        var b = await _simulation.AddFwLiteUser("b");
        await a.Delete(0);
        await b.SetGloss(0, 0, "later");

        await SyncAll(b, a, b);

        (await a.Glosses(0)).Should().BeNull();
        (await b.Glosses(0)).Should().BeNull();
    }

    [Fact]
    public async Task EditsMadeOffline_AreStoredAndSentLater()
    {
        var a = await _simulation.AddFwLiteUser("a");
        await a.SetGloss(0, 0, "offline");
        await a.Restart();
        (await a.Glosses(0))![0].Should().Be("offline");
        var before = _simulation.Lexbox.Commits.Count;

        await a.Sync();
        await a.Sync();

        _simulation.Lexbox.Commits.Should().HaveCount(before + 1);
        await ShouldAllHave("offline", a, await _simulation.AddFwLiteUser("new device"));
    }

    private static async Task SyncAll(params FwLiteUser[] users)
    {
        foreach (var user in users) await user.Sync();
    }

    private static async Task ShouldAllHave(string gloss, params FwLiteUser[] users)
    {
        foreach (var user in users)
        {
            (await user.Glosses(0)).Should().Equal(gloss, "gloss 0.1", "gloss 0.2");
            await user.Restart();
            (await user.Glosses(0)).Should().Equal([gloss, "gloss 0.1", "gloss 0.2"], "it has to be stored too");
        }
    }
}
