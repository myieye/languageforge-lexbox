using LexCore.Sync;
using LexCore.Utils;

namespace SyncChecks.Simulator;

/// <summary>The server fails or is killed in the middle of a merge, or an edit comes at a bad moment. The next merge has to make up for it.</summary>
public class FaultScenarios : IAsyncLifetime
{
    public enum SendFault { HubUnreachable, AnswerLost, RolledBack, NotValid }

    private const string FwLite = "FwLite";
    private const string X = "x";
    private const string Y = "y";

    private World _world = null!;

    public async Task InitializeAsync()
    {
        _world = await World.Start();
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

    /// <summary>
    /// The server's FLEx project has an edit from FwLite that the server hasn't noted as synced. Without the recovery, the next merge
    /// takes it for an edit in FLEx, and undoes the newer edit in FwLite.
    /// </summary>
    [Theory]
    [InlineData(SendFault.HubUnreachable, false)]
    [InlineData(SendFault.AnswerLost, false)]
    [InlineData(SendFault.RolledBack, false)]
    [InlineData(SendFault.NotValid, false)]
    [InlineData(SendFault.HubUnreachable, true)]
    [InlineData(SendFault.AnswerLost, true)]
    public async Task SendingFails_AndTheSameWordIsEditedAgain(SendFault fault, bool deleteRepo)
    {
        await _world.AddFlexUser(Y);
        await EditOnBothSides();
        await _world.EditGloss(Y, 0, 1);
        await _world.Sync(FwLite);
        await _world.Sync(X);
        var server = _world.Simulation.Server;
        await _world.FailToSend(() => fault == SendFault.RolledBack ? _world.Sync(Y) : Task.CompletedTask, () =>
        {
            switch (fault)
            {
                case SendFault.HubUnreachable: return server.SendReceives.DisconnectHub();
                case SendFault.RolledBack: return new BrokenTool(BrokenTool.MergeTool);
                case SendFault.NotValid: server.CutSettingsShort(); break;
                default: server.SendReceives.LoseNextAnswer = true; break;
            }
            return Defer.Action(() => { });
        }, arrived: fault == SendFault.AnswerLost);
        if (deleteRepo) Directory.Delete(server.FlexFolder, true);
        var newer = await _world.EditGloss(FwLite, 0, 0);
        await _world.Sync(FwLite);

        await _world.Merge();
        await _world.SettleAndJudge(nameof(SendingFails_AndTheSameWordIsEditedAgain));
        server.ReadFlexFiles().Gloss(0, 0).Should().Be(newer);
    }

    [Theory]
    [InlineData(CrashPoint.SyncedButNotWritten)]
    [InlineData(CrashPoint.Synced)]
    [InlineData(CrashPoint.Sent)]
    [InlineData(CrashPoint.Published)]
    public async Task TheServerIsKilled_AndTheSameWordIsEditedAgain(CrashPoint point)
    {
        await EditOnBothSides();
        await _world.Sync(FwLite);
        await _world.Sync(X);
        await _world.CrashDuringMerge(point);
        await _world.EditGloss(FwLite, 0, 0);
        await _world.Sync(FwLite);
        await _world.Merge();
        await _world.SettleAndJudge(nameof(TheServerIsKilled_AndTheSameWordIsEditedAgain));
    }

    /// <summary>A stop before that is no danger: then nobody has seen the edit from FLEx. After it, the merge has to be finished, and not done again.</summary>
    [Theory]
    [InlineData(CrashPoint.PartOfFwLiteWritten)]
    [InlineData(CrashPoint.SyncedButNotWritten)]
    [InlineData(CrashPoint.Synced)]
    [InlineData(CrashPoint.Sent)]
    [InlineData(CrashPoint.Published)]
    public async Task TheServerIsKilled_AndWhatFlexSentIsEditedInFwLite(CrashPoint point)
    {
        await EditOnBothSides();
        await _world.Sync(FwLite);
        await _world.Sync(X);
        await _world.CrashDuringMerge(point);
        // The server does this by itself
        await _world.Simulation.Server.SyncWithLexboxOnly();
        await _world.Sync(FwLite);
        if (point == CrashPoint.Published)
        {
            await _world.EditGloss(FwLite, 3, 0);
            await _world.Sync(FwLite);
        }
        await _world.Merge();
        await _world.SettleAndJudge(nameof(TheServerIsKilled_AndWhatFlexSentIsEditedInFwLite));
    }

    /// <summary>Otherwise the server would commit to the branch that FLEx users have left, and say that all is well.</summary>
    [Fact]
    public async Task FlexUsersUpgradeTheProjectDuringTheMerge_AndTheServerKeepsRefusing()
    {
        await _world.EditGloss(FwLite, 0, 0);
        await _world.Sync(FwLite);
        var server = _world.Simulation.Server;
        IReadOnlyList<string> headsAfterUpgrade = [];
        server.Steps.At(MergeStep.Synced, () =>
        {
            HgInHub($"update {HubSendReceive.Branch}");
            HgInHub("branch 7500002.7000073");
            HgInHub("commit -u flex -m upgraded");
            headsAfterUpgrade = [.. _world.Simulation.HgHub.Heads(SimulatedProject.Code)];
            return Task.CompletedTask;
        });

        for (var i = 0; i < 3; i++) (await server.Merge()).Status.Should().Be(SyncJobStatusEnum.SendReceiveFailed);

        headsAfterUpgrade.Should().NotBeEmpty();
        _world.Simulation.HgHub.Heads(SimulatedProject.Code).Should().BeEquivalentTo(headsAfterUpgrade);
        Directory.Exists(server.PendingMergeFolder).Should().BeTrue("the next merge has to finish it after an update of the server");
    }

    private void HgInHub(string arguments)
    {
        var hg = Chorus.VcsDrivers.Mercurial.HgRunner.Run("hg " + arguments, _world.Simulation.HgHub.RepositoryFolder(SimulatedProject.Code), 60, new SIL.Progress.NullProgress());
        hg.ExitCode.Should().Be(0, hg.StandardError + hg.StandardOutput);
    }

    [Theory]
    [InlineData(CrashPoint.Pulled)]
    [InlineData(CrashPoint.PartOfFwLiteWritten)]
    [InlineData(CrashPoint.SyncedButNotWritten)]
    [InlineData(CrashPoint.Synced)]
    [InlineData(CrashPoint.Sent)]
    [InlineData(CrashPoint.HalfNoted)]
    [InlineData(CrashPoint.Published)]
    [InlineData(CrashPoint.Noted)]
    public async Task TheServerIsKilled(CrashPoint point)
    {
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

    public static IEnumerable<object[]> SendReceiveSteps() =>
        from afterAFailedOne in new[] { false, true }
        from message in new[] { "Split up project file", "Storing changes", "Merging ", "Rebuild project file", "Checking project for merge problems", "Finished rebuilding" }
        select new object[] { afterAFailedOne, message };

    /// <summary>LfMergeBridge first merges the files in hg, and then rebuilds the fwdata file from them</summary>
    /// <param name="afterAFailedOne">The merge couldn't be sent before, and the Send/Receive that is killed is the one that finishes it</param>
    [Theory]
    [MemberData(nameof(SendReceiveSteps))]
    public async Task TheServerIsKilledInASendReceive_AndTheSameWordIsEditedAgain(bool afterAFailedOne, string message)
    {
        await _world.AddFlexUser(Y);
        await EditOnBothSides();
        await _world.EditGloss(Y, 0, 1);
        await _world.Sync(FwLite);
        await _world.Sync(X);
        var server = _world.Simulation.Server;
        if (afterAFailedOne)
        {
            await _world.FailToSend(() => _world.Sync(Y), server.SendReceives.DisconnectHub);
        }
        else
        {
            // so that the only Send/Receive is the one after the merge
            await _world.Merge();
            await _world.EditGloss(FwLite, 0, 0);
            await _world.Sync(FwLite);
            server.Steps.At(MergeStep.Synced, () => _world.Sync(Y));
        }

        await _world.Simulation.CrashDuringSendReceive(message);

        await _world.EditGloss(FwLite, 0, 0);
        await _world.Sync(FwLite);
        await _world.MergeAfterUnknownCrash();
        await _world.SettleAndJudge($"{nameof(TheServerIsKilledInASendReceive_AndTheSameWordIsEditedAgain)} {afterAFailedOne} {message}");
    }

    [Fact]
    public async Task AnFwLiteEditArrives_BeforeTheServerNotesWhatIsSynced()
    {
        await EditOnBothSides();
        await _world.Sync(FwLite);
        await _world.Sync(X);

        await _world.MergeWithLateEdit(FwLite, () => _world.EditGloss(FwLite, 9, 0));

        await _world.Merge();
        await _world.SettleAndJudge(nameof(AnFwLiteEditArrives_BeforeTheServerNotesWhatIsSynced));
    }

    /// <summary>
    /// A merge isn't finished, and FwHeadless is rolled back to a version that knows nothing about such merges. That one syncs for a while.
    /// After the next update, the merge is out of date: finishing it would undo newer edits in FwLite.
    /// </summary>
    [Theory]
    [InlineData(null)]
    [InlineData(CrashPoint.Synced)]
    [InlineData(CrashPoint.Sent)]
    [InlineData(CrashPoint.Published)]
    public async Task TheServerIsRolledBackAndUpdatedAgain_AndTheSameWordIsEdited(CrashPoint? killedAt)
    {
        await EditOnBothSides();
        await _world.Sync(FwLite);
        await _world.Sync(X);
        if (killedAt is { } point) await _world.CrashDuringMerge(point);
        else await _world.FailToSend(() => Task.CompletedTask, _world.Simulation.Server.SendReceives.DisconnectHub);
        var pendingMerge = _world.Simulation.Server.PendingMergeFolder;
        // The old version would leave the folder where it is
        Directory.Move(pendingMerge, pendingMerge + "-hidden");
        // It would never send what wasn't committed, unless there is something new
        await _world.EditGloss(FwLite, 7, 0);
        await _world.Sync(FwLite);
        await _world.Merge();
        await _world.EditGloss(FwLite, 0, 0);
        await _world.Sync(FwLite);
        await _world.Sync(X);
        await _world.EditGloss(X, 3, 0);
        await _world.Sync(X);
        await _world.Merge();
        Directory.Move(pendingMerge + "-hidden", pendingMerge);

        await _world.Sync(FwLite);
        var newest = await _world.EditGloss(FwLite, 0, 0);
        var corrected = await _world.EditGloss(FwLite, 3, 0);
        await _world.Sync(FwLite);
        await _world.Merge();
        await _world.SettleAndJudge($"{nameof(TheServerIsRolledBackAndUpdatedAgain_AndTheSameWordIsEdited)} {killedAt}");
        _world.Simulation.Server.ReadFlexFiles().Gloss(0, 0).Should().Be(newest);
        _world.Simulation.Server.ReadFlexFiles().Gloss(3, 0).Should().Be(corrected);
    }

    public static IEnumerable<object[]> CrashPairs() =>
        from first in Enum.GetValues<CrashPoint>() from second in Enum.GetValues<CrashPoint>()
        where first != CrashPoint.HalfNoted && second != CrashPoint.HalfNoted
        where second is CrashPoint.Synced or CrashPoint.Sent or CrashPoint.Published || first == second
        select new object[] { first, second };

    [Theory]
    [MemberData(nameof(CrashPairs))]
    public async Task SecondLook_TheServerIsKilledTwice_AndTheSameWordIsEditedAgain(CrashPoint first, CrashPoint second)
    {
        await EditOnBothSides();
        await _world.Sync(FwLite);
        await _world.Sync(X);
        await _world.CrashDuringMerge(first);
        await _world.EditGloss(FwLite, 0, 0);
        await _world.Sync(FwLite);
        // no claims about who has what after this one: how far it got depends on what the first crash left
        await _world.Simulation.CrashDuringMerge(second);
        await _world.EditGloss(FwLite, 0, 0);
        await _world.Sync(FwLite);
        await _world.MergeAfterUnknownCrash();
        await _world.SettleAndJudge($"twice {first} {second}");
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
