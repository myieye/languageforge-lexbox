using SyncChecks.Projects;

namespace SyncChecks.Simulator;

/// <summary>
/// The server is killed while it has everything to do at once that a merge writes down in more than one place: both sides merged words,
/// custom texts changed on both sides, and a recording waits for its file.
/// </summary>
public class KilledMergeScenarios : IAsyncLifetime
{
    private const string FwLite = "FwLite";
    private const string X = "x";
    private const string Y = "y";
    private const int WithRecording = 7;

    private World _world = null!;
    private string _recording = null!;
    private string _recordingOfMerged = null!;

    public Task InitializeAsync() => Task.CompletedTask;

    private async Task Start(bool? repeatsMerges = null)
    {
        _world = await World.Start(repeatsMerges: repeatsMerges);
        await _world.AddFwLiteUser(FwLite);
        await _world.AddFlexUser(X);
        await _world.AddFlexUser(Y);
        foreach (var entry in new[] { 0, 1, 3, 4 }) await _world.EditCustomText(X, entry);
        await _world.Sync(X);
        await _world.Merge();
        await _world.Sync(FwLite);
        await _world.Sync(Y);
    }

    public async Task DisposeAsync() => await _world.DisposeAsync();

    // Nothing works after a kill while it is noting, see SimulatorKnownFailures
    private static readonly CrashPoint[] Points = [.. Enum.GetValues<CrashPoint>().Except([CrashPoint.HalfNoted])];

    /// <summary>All of them without repeating merges from FieldWorks, and also with that where the server has written only a part, or none of it is sent, or everywhere with <see cref="RepeatedMerges.Variable"/></summary>
    public static IEnumerable<object[]> MergeCases() =>
        from point in Points
        from editedAgain in new[] { false, true }
        from repeatsMerges in new[] { false, true }
        where !repeatsMerges || RepeatedMerges.ByDefault || (editedAgain && point is CrashPoint.PartOfFwLiteWritten or CrashPoint.SyncedButNotWritten or CrashPoint.Synced)
        select new object[] { point, editedAgain, repeatsMerges };

    /// <summary>The names of the scenarios, by whether the server had sent its merge to FLEx users</summary>
    public static IEnumerable<string> Killed(bool sent) =>
        from point in Points where point >= CrashPoint.Sent == sent from editedAgain in new[] { false, true } select $"{nameof(KilledInAMerge)} {point} {editedAgain}";

    /// <inheritdoc cref="Killed"/>
    public static IEnumerable<string> KilledInSendReceive(bool? afterAFailedOne = null) =>
        from step in FaultScenarios.SendReceiveSteps() where afterAFailedOne is null || (bool)step[0] == afterAFailedOne select $"{nameof(KilledInASendReceive)} {step[0]} {step[1]}";

    [Theory]
    [MemberData(nameof(MergeCases))]
    public async Task KilledInAMerge(CrashPoint point, bool editedAgain, bool repeatsMerges)
    {
        await Start(repeatsMerges);
        await EditEverything();

        await _world.CrashDuringMerge(point);

        // The server does this by itself
        if (point > CrashPoint.Pulled) await _world.Simulation.Server.SyncWithLexboxOnly();
        var newest = editedAgain ? await EditAgain() : null;
        await _world.Merge();
        await ShouldHaveEverything($"{nameof(KilledInAMerge)} {point} {editedAgain}", newest);
    }

    [Theory]
    [MemberData(nameof(FaultScenarios.SendReceiveSteps), MemberType = typeof(FaultScenarios))]
    public async Task KilledInASendReceive(bool afterAFailedOne, string message)
    {
        await Start();
        // Not in a word that is merged: Chorus takes what another user sends meanwhile for an edit of the whole word, and brings it back
        await EditEverything(flexEditsTheMergedWord: false);
        await _world.EditGloss(Y, 10, 0);
        var server = _world.Simulation.Server;
        if (afterAFailedOne) await _world.FailToSend(() => _world.Sync(Y), server.SendReceives.DisconnectHub);
        else
        {
            // The first Send/Receive only pulls, and the one after the merge is killed
            await _world.Merge();
            await _world.EditCustomText(FwLite, 11);
            await _world.Sync(FwLite);
            server.Steps.At(MergeStep.Synced, () => _world.Sync(Y));
        }

        await _world.Simulation.CrashDuringSendReceive(message);

        var newest = await EditAgain();
        await _world.MergeAfterUnknownCrash();
        await ShouldHaveEverything($"{nameof(KilledInASendReceive)} {afterAFailedOne} {message}", newest);
    }

    private async Task EditEverything(bool flexEditsTheMergedWord = true)
    {
        _recording = await _world.AddRecordingWithoutFile(FwLite, WithRecording);
        _recordingOfMerged = await _world.AddRecordingWithoutFile(FwLite, 1);
        await _world.EditGloss(FwLite, 3, 0);
        await _world.EditCustomText(FwLite, 6);
        await _world.MergeEntries(FwLite, 0, 1);

        await _world.EditDefinition(X, flexEditsTheMergedWord ? 0 : 1, 1);
        await _world.EditCustomText(X, 8);
        await _world.MergeEntries(X, 3, 4);

        await _world.Sync(FwLite);
        await _world.Sync(X);
    }

    /// <returns>The newest text of the word that others were merged into</returns>
    private async Task<string> EditAgain()
    {
        await _world.EditCustomText(FwLite, 6);
        await _world.EditGloss(FwLite, 1, 0);
        var newest = await _world.EditCustomText(FwLite, 1);
        await _world.Sync(FwLite);
        return newest;
    }

    private async Task ShouldHaveEverything(string scenario, string? newest)
    {
        var end = await _world.SettleAndJudge(scenario);

        CustomText(1).Should().Be(newest ?? "e2 by x; e1 by x");
        CustomText(4).Should().Be("e4 by x e3 by x", "FieldWorks joins with a space");
        end.Values[new(World.SenseName(0, 0), Field.Owner)].Should().Be(World.EntryName(1));
        end.Values[new(World.SenseName(3, 0), Field.Owner)].Should().Be(World.EntryName(4));
        (await _world.RecordingsOf(FwLite, WithRecording)).Should().AllBe(_recording);
        (await _world.RecordingsOf(FwLite, 1)).Should().AllBe(_recordingOfMerged);

        string? CustomText(int entry) => end.Values[new(World.EntryName(entry), FinalState.CustomText, "en")];
    }
}
