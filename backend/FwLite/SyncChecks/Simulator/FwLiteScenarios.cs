using SyncChecks.Checks;

namespace SyncChecks.Simulator;

/// <summary>What can go wrong between several FwLite users and Lexbox. The server merges at the end, because FLEx users have to get the same.</summary>
public class FwLiteScenarios : IAsyncLifetime
{
    private const string A = "a";
    private const string B = "b";
    private const string C = "c";
    private const string X = "x";
    private static readonly TimeSpan OneHour = TimeSpan.FromHours(1);

    private World _world = null!;

    public Task InitializeAsync() => Task.CompletedTask;

    public async Task DisposeAsync() => await _world.DisposeAsync();

    /// <summary>Their edits are older than what everybody else has done since, so everyone has to work out again what came after them.</summary>
    [Fact]
    public async Task SomeoneWhoWasOffline_ComesBackWithOlderEdits()
    {
        _world = await World.Start();
        var clock = new DeviceClock();
        await _world.AddFwLiteUser(A, clock);
        await _world.AddFwLiteUser(B);
        await _world.AddFlexUser(X);

        // All in the same moment, so only their order says which is the latest
        clock.Stop();
        await _world.EditGloss(A, 0, 0);
        await _world.EditGloss(A, 0, 0);
        var third = await _world.EditGloss(A, 0, 0);
        await _world.EditGloss(A, 1, 0);
        await _world.EditGloss(A, 2, 0);
        await _world.EditGloss(A, 3, 0);
        await _world.AddSense(A, 4);
        await _world.Delete(A, 5);

        var later = await _world.EditGloss(B, 1, 0);
        await _world.Delete(B, 2);
        await _world.EditGloss(B, 4, 0);
        var inFlex = await _world.EditGloss(X, 3, 0);
        await _world.EditGloss(X, 4, 1);
        await _world.Sync(B);
        await _world.Sync(X);
        await _world.Merge();
        await _world.Sync(B);
        await _world.EditGloss(B, 6, 0);
        await _world.Sync(B);

        var before = _world.Simulation.Lexbox.Commits;
        await _world.Sync(A);
        var after = _world.Simulation.Lexbox.Commits;
        after.ToList().FindLastIndex(commit => !before.Contains(commit)).Should().BeLessThan(after.Count - 3, "their edits have to be older than others that are already there");
        await _world.Merge();

        var end = await _world.SettleAndJudge(nameof(SomeoneWhoWasOffline_ComesBackWithOlderEdits),
            new(FindingKind.OverwrittenByConflict, "LexSense.Gloss", 2), new(FindingKind.OverwrittenByDelete, "LexEntry"));
        Gloss(end, 0).Should().Be(third);
        Gloss(end, 1).Should().Be(later);
        Gloss(end, 3).Should().Be(inFlex, "it came to FwLite after the offline edit was made");
    }

    /// <summary>An edit made after seeing another replaces it, whatever the clocks say. Of two edits that didn't know of each other, the clocks decide.</summary>
    [Theory]
    [InlineData(1)]
    [InlineData(-1)]
    public async Task AClockIsAnHourOff(int hours)
    {
        // Whole microseconds, because of the bug in the next test
        _world = await World.Start(serverClock: new DeviceClock(wholeMicroseconds: true));
        await _world.AddFwLiteUser(A, new DeviceClock(hours * OneHour, wholeMicroseconds: true));
        await _world.AddFwLiteUser(B, new DeviceClock(wholeMicroseconds: true));
        await _world.AddFlexUser(X);

        var first = await _world.EditGloss(A, 0, 0);
        var second = await _world.EditGloss(B, 0, 0);
        await _world.EditGloss(A, 1, 0);
        await _world.EditGloss(X, 2, 0);
        await _world.Sync(A);
        await _world.Sync(B);
        await _world.Sync(X);
        await _world.Merge();

        await _world.Sync(X);
        await _world.Sync(A);
        await _world.EditGloss(X, 1, 0);
        await _world.EditGloss(A, 2, 0);
        await _world.Sync(X);
        await _world.Sync(A);
        await _world.Merge();

        var end = await _world.SettleAndJudge(nameof(AClockIsAnHourOff), new Finding(FindingKind.OverwrittenByConflict, "LexSense.Gloss"));
        Gloss(end, 0).Should().Be(hours > 0 ? first : second);
    }

    [Fact]
    public async Task SomeoneWithASlowClock_CorrectsWhatCameFromFlex()
    {
        var server = new DeviceClock();
        _world = await World.Start(serverClock: server);
        await _world.AddFwLiteUser(A, new DeviceClock(-OneHour));
        await _world.AddFlexUser(X);
        server.StopBetweenMicroseconds();

        await _world.EditGloss(X, 0, 0);
        await _world.Sync(X);
        await _world.Merge();
        await _world.Sync(A);
        await _world.EditGloss(A, 0, 0);
        await _world.Sync(A);
        await _world.Merge();

        await _world.SettleAndJudge(nameof(SomeoneWithASlowClock_CorrectsWhatCameFromFlex));
    }

    /// <summary>
    /// A sense is moved out of an entry that someone else deletes, while a third one edits the sense.
    /// It survives if it was moved before the delete, and nobody may see anything else because they got the edits in another order.
    /// </summary>
    [Theory]
    [InlineData(A, B, C)]
    [InlineData(B, C, A)]
    [FullRunData(A, C, B)]
    [FullRunData(B, A, C)]
    [FullRunData(C, A, B)]
    [FullRunData(C, B, A)]
    public async Task ASenseIsMoved_WhileItsOldEntryIsDeleted(params string[] order)
    {
        await MoveAndDelete();
        foreach (var user in order) await _world.Sync(user);
        await _world.Merge();
        await JudgeMoveAndDelete(nameof(ASenseIsMoved_WhileItsOldEntryIsDeleted));
    }

    /// <summary>The server has already deleted the sense from FLEx when it hears that it was moved before that.</summary>
    [Fact]
    public async Task ASenseIsMoved_AndTheServerGetsTheLaterDeleteFirst()
    {
        await MoveAndDelete();
        await _world.Sync(B);
        await _world.Merge();
        await _world.Sync(A);
        await _world.Merge();
        await _world.Sync(C);
        await _world.Merge();
        await JudgeMoveAndDelete(nameof(ASenseIsMoved_AndTheServerGetsTheLaterDeleteFirst));
    }

    // Entry 0: moved first. Entry 2: deleted first. Entry 4: deleted by someone who knew that the sense had moved.
    private async Task MoveAndDelete()
    {
        _world = await World.Start();
        foreach (var user in new[] { A, B, C }) await _world.AddFwLiteUser(user);
        await _world.MoveSense(A, 4, 0, targetEntry: 5);
        await _world.Sync(A);
        await _world.Sync(B);
        await _world.Delete(B, 4);

        await _world.EditGloss(C, 0, 0);
        await _world.EditGloss(C, 2, 0);
        await _world.EditGloss(C, 4, 0);
        await _world.MoveSense(A, 0, 0, targetEntry: 1);
        await _world.Delete(B, 0);
        await _world.Delete(B, 2);
        await _world.MoveSense(A, 2, 0, targetEntry: 3);
    }

    private async Task JudgeMoveAndDelete(string scenario)
    {
        // The move and the edit of the one that is gone
        var end = await _world.SettleAndJudge(scenario, new Finding(FindingKind.OverwrittenByDelete, "LexEntry", 2));
        end.Values[new(World.SenseName(0, 0), Field.Owner)].Should().Be(World.EntryName(1));
        end.Values[new(World.SenseName(4, 0), Field.Owner)].Should().Be(World.EntryName(5));
        end.Objects.Should().NotContain([World.EntryName(0), World.EntryName(2), World.SenseName(2, 0), World.EntryName(4)]);
    }

    [Fact]
    public async Task LexboxStoresAnUpload_AndTheAnswerGetsLost()
    {
        _world = await World.Start();
        await _world.AddFwLiteUser(A);
        await _world.AddFwLiteUser(B);
        await _world.EditGloss(A, 0, 0);
        await _world.EditGloss(A, 0, 1);
        await _world.AddSense(A, 1);
        await _world.Delete(A, 2);
        await _world.EditGloss(B, 3, 0);
        await _world.Sync(B);

        await _world.SyncAndLoseTheAnswer(A);
        await _world.CheckPendingCommits(A, 4);
        await _world.Sync(B);
        await _world.EditGloss(B, 0, 0);
        await _world.EditGloss(A, 0, 1);
        await _world.Sync(B);
        var stored = _world.Simulation.Lexbox.Commits.Count;
        await _world.Sync(A);
        var sentAgain = _world.Simulation.Lexbox.Commits.Count - stored;
        await _world.CheckPendingCommits(A, 0);

        await _world.Merge();
        await _world.SettleAndJudge(nameof(LexboxStoresAnUpload_AndTheAnswerGetsLost));
        sentAgain.Should().Be(1, "Lexbox has all but the last edit already");
    }

    [Fact]
    public async Task AnEditIsMadeDuringASync_WhenEverythingElseIsSent()
    {
        _world = await World.Start();
        await _world.AddFwLiteUser(A);
        await _world.EditGloss(A, 0, 0);
        await _world.CheckPendingCommits(A, 1);

        await _world.SyncAndEditBeforeItIsNoted(A, 1, 0);
        var stored = _world.Simulation.Lexbox.Commits.Count;
        await _world.CheckPendingCommits(A, 1);

        await _world.Sync(A);
        var sentLater = _world.Simulation.Lexbox.Commits.Count - stored;
        await _world.Merge();
        await _world.SettleAndJudge(nameof(AnEditIsMadeDuringASync_WhenEverythingElseIsSent));
        sentLater.Should().Be(1, "the edit can't have been sent with the others");
    }

    private static string? Gloss(PlaceState state, int entry) => state.Values[new(World.SenseName(entry, 0), FinalState.Gloss, "en")];
}
