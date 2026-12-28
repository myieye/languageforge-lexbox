using LexCore.Utils;

namespace SyncChecks.Simulator;

/// <summary>The server fails or is killed in the middle of a merge, or an edit comes at a bad moment. The next merge has to make up for it.</summary>
public class FaultScenarios : IAsyncLifetime
{
    private const string FwLite = "FwLite";
    private const string X = "x";
    private const string Y = "y";

    private World _world = null!;

    public Task InitializeAsync() => Task.CompletedTask;

    private async Task Start(Func<Task<World>>? start = null)
    {
        _world = await (start ?? (() => World.Start()))();
        await _world.AddFwLiteUser(FwLite);
        await _world.AddFlexUser(X);
    }

    public async Task DisposeAsync() => await _world.DisposeAsync();

    /// <summary>
    /// Past bug #2052: the server noted the edits as synced before it sent them. Chorus checks each file it commits, and if one is broken, it undoes the commit
    /// and puts the server's FLEx project back. The next merge took the old values for edits in FLEx, and took the edits back from FwLite too.
    /// </summary>
    [Fact]
    public async Task ChorusTakesTheServersFlexProjectBack_AndTheNextMergeWorks()
    {
        await Start();
        var edit = await EditOnBothSides();
        await _world.Sync(FwLite);
        await _world.Sync(X);

        var server = _world.Simulation.Server;
        string? merged = null;
        await _world.FailToSend(() => Task.CompletedTask, () =>
        {
            merged = server.ReadFlexFiles().Gloss(0, 0);
            server.CutSettingsShort();
            // Chorus puts the settings back too
            return Defer.Action(() => { });
        });
        merged.Should().Be(edit, "the server has to have the edit before it can lose it");
        server.ReadFlexFiles().Gloss(0, 0).Should().Be("gloss 0.0", "the scenario needs a FLEx project that lost the edit");

        await _world.Merge();
        await _world.SettleAndJudge(nameof(ChorusTakesTheServersFlexProjectBack_AndTheNextMergeWorks));
    }

    /// <summary>Here the server has committed already, so its FLEx project keeps the edits.</summary>
    [Fact]
    public async Task MergingWithAFlexUserFails_AndWorksTheNextTime()
    {
        await Start();
        await _world.AddFlexUser(Y);
        await EditOnBothSides();
        await _world.EditGloss(Y, 0, 1);
        await _world.Sync(FwLite);
        await _world.Sync(X);

        await _world.FailToSend(() => _world.Sync(Y), () => new BrokenTool(BrokenTool.MergeTool));
        _world.Simulation.Server.SendReceives.Reports[^1].ChorusRolledBack.Should().BeTrue("the scenario needs a real rollback");

        await _world.Merge();
        await _world.SettleAndJudge(nameof(MergingWithAFlexUserFails_AndWorksTheNextTime));
    }

    [Fact]
    public async Task TheHubIsUnreachableAfterTheSync_AndIsBackTheNextTime()
    {
        await Start();
        await EditOnBothSides();
        await _world.Sync(FwLite);
        await _world.Sync(X);

        await _world.FailToSend(() => Task.CompletedTask, _world.Simulation.Server.SendReceives.DisconnectHub);

        await _world.Merge();
        // As after a crash
        await _world.EditGloss(FwLite, 7, 0);
        await _world.Sync(FwLite);
        await _world.Merge();
        await _world.SettleAndJudge(nameof(TheHubIsUnreachableAfterTheSync_AndIsBackTheNextTime));
    }

    [Theory]
    [InlineData(CrashPoint.Pulled)]
    [InlineData(CrashPoint.PartOfFwLiteWritten)]
    [InlineData(CrashPoint.SyncedButNotWritten)]
    [InlineData(CrashPoint.Synced)]
    [InlineData(CrashPoint.Sent)]
    [InlineData(CrashPoint.HalfNoted)]
    [InlineData(CrashPoint.Noted)]
    public async Task TheServerIsKilled(CrashPoint point)
    {
        await Start();
        await EditOnBothSides();
        await _world.Sync(FwLite);
        await _world.Sync(X);

        await _world.CrashDuringMerge(point);

        await _world.Merge();
        // Whether the project still syncs. This also takes along what the merge left behind, so only the check right after it can find that.
        await _world.EditGloss(FwLite, 7, 0);
        await _world.Sync(FwLite);
        await _world.Merge();
        await _world.SettleAndJudge($"{nameof(TheServerIsKilled)} {point}");
    }

    /// <summary>Nobody may get half a project, or anything in it twice.</summary>
    [Fact]
    public async Task TheServerIsKilledDuringTheFirstMerge()
    {
        await Start(World.StartAfterCrashDuringFirstMerge);
        await EditOnBothSides();
        await _world.Sync(FwLite);
        await _world.Sync(X);
        await _world.Merge();
        await _world.SettleAndJudge(nameof(TheServerIsKilledDuringTheFirstMerge));
    }

    [Fact]
    public async Task AnFwLiteEditArrives_BeforeTheServerNotesWhatIsSynced()
    {
        await Start();
        await EditOnBothSides();
        await _world.Sync(FwLite);
        await _world.Sync(X);

        await _world.MergeWithLateEdit(FwLite, () => _world.EditGloss(FwLite, 9, 0));

        await _world.Merge();
        await _world.SettleAndJudge(nameof(AnFwLiteEditArrives_BeforeTheServerNotesWhatIsSynced));
    }

    // Different fields and entries, so nothing may lose
    /// <returns>The FwLite user's new gloss of the first sense</returns>
    private async Task<string> EditOnBothSides()
    {
        var edit = await _world.EditGloss(FwLite, 0, 0);
        await _world.AddSense(FwLite, 1);
        await _world.Delete(FwLite, 2);
        await _world.EditGloss(X, 3, 0);
        await _world.AddSense(X, 4);
        await _world.Delete(X, 5);
        await _world.EditGloss(X, 6, 0);
        return edit;
    }
}
