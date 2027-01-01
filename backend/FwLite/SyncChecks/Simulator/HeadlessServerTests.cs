using LexCore.Sync;
using SyncChecks.Checks;

namespace SyncChecks.Simulator;

/// <summary>FwHeadless when something goes wrong while it merges its own FLEx project with what a FLEx user has just sent.</summary>
public class HeadlessServerTests : IAsyncLifetime
{
    public const string RollbackSubject = "LfMergeBridgeResult.RollbackDetected";

    private const string FromFwLite = "from FwLite";
    private const string FromFlex = "from FLEx";
    private Simulation _simulation = null!;
    private FwLiteUser _fwLite = null!;
    private FlexUser _flex = null!;

    public async Task InitializeAsync()
    {
        _simulation = await Simulation.Start();
        _fwLite = await _simulation.AddFwLiteUser("fwlite");
        _flex = await _simulation.AddFlexUser("flex");
    }

    public async Task DisposeAsync() => await _simulation.DisposeAsync();

    [Theory]
    [InlineData(BrokenTool.MergeTool)]
    [InlineData(BrokenTool.RepairTool)]
    public async Task ARolledBackSendReceive_LosesNothing(string brokenTool)
    {
        await _fwLite.SetGloss(0, 0, FromFwLite);
        await _fwLite.Sync();
        _flex.Edit(cache => cache.SetGloss(0, 1, FromFlex));
        _simulation.Server.SendReceives.BeforeNextSendReceive(_flex.SendReceive);

        using (new BrokenTool(brokenTool)) await _simulation.Server.Merge();

        _simulation.Server.SendReceives.Reports.Should().ContainSingle().Which.ChorusRolledBack.Should().BeTrue("the scenario needs a real rollback");
        _simulation.ReadHub().Files.Glosses(0).Should().Equal("gloss 0.0", FromFlex, "gloss 0.2");
        List<Finding> findings = [];
        if (await _simulation.Server.IsBlocked()) await _simulation.Server.Unblock();
        else findings.Add(new Finding(FindingKind.WrongReport, RollbackSubject));

        await _simulation.RestartServer();
        await _simulation.Server.Merge();
        await _fwLite.Sync();
        await _flex.SendReceive();

        string[] both = [FromFwLite, FromFlex, "gloss 0.2"];
        _simulation.ReadHub().Files.Glosses(0).Should().Equal(both);
        _flex.ReadFiles().Glosses(0).Should().Equal(both);
        (await _fwLite.Glosses(0)).Should().Equal(both);
        Verdict.AssertOnlyKnownFailures(brokenTool, findings, SimulatorKnownFailures.All);
    }

    [Fact]
    public async Task LexboxIsDownWhenFlexHasTheMerge_AndTheServerSendsItLater()
    {
        await _fwLite.SetGloss(0, 0, FromFwLite);
        await _fwLite.Sync();
        _flex.Edit(cache => cache.SetGloss(0, 1, FromFlex));
        await _flex.SendReceive();
        var stored = _simulation.Lexbox.Commits.Count;
        _simulation.Server.Steps.At(MergeStep.Sent, () =>
        {
            _simulation.Lexbox.IsDown = true;
            return Task.CompletedTask;
        });

        (await _simulation.Server.Merge()).Status.Should().Be(SyncJobStatusEnum.CrdtSyncFailed);

        _simulation.Lexbox.IsDown = false;
        _simulation.Lexbox.Commits.Count.Should().Be(stored, "the scenario needs an upload that failed");
        // Nobody asks the server for it
        for (var i = 0; i < 60 && _simulation.Lexbox.Commits.Count == stored; i++) await Task.Delay(500);
        await _fwLite.Sync();
        string[] both = [FromFwLite, FromFlex, "gloss 0.2"];
        (await _fwLite.Glosses(0)).Should().Equal(both);
        _simulation.ReadHub().Files.Glosses(0).Should().Equal(both);
    }

    [Fact]
    public async Task DeletedInFwLite_EditedInFlexBeforeTheMerge_TheDeleteWins()
    {
        await _fwLite.Delete(0);
        await _fwLite.Sync();
        _flex.Edit(cache => cache.SetGloss(0, 0, FromFlex));
        await _flex.SendReceive();

        await _simulation.Server.Merge();

        await _fwLite.Sync();
        _simulation.ReadHub().Files.HasEntry(0).Should().BeFalse();
        (await _fwLite.Glosses(0)).Should().BeNull();
    }

    [Fact]
    public async Task BothMoveTheSameSense_AndTheServerMerges()
    {
        await _fwLite.MoveSense(entry: 0, sense: 0, targetEntry: 1);
        await _fwLite.Sync();
        _flex.Edit(cache => cache.Entry(2).SensesOS.Add(cache.Sense(0, 0)));
        _simulation.Server.SendReceives.BeforeNextSendReceive(_flex.SendReceive);
        await _simulation.Server.Merge();
        _simulation.ReadHub().Files.Glosses(2).Should().Contain("gloss 0.0", "FLEx has to have sent its move");

        // Something else, to see whether the project still syncs
        await _fwLite.SetGloss(3, 0, FromFwLite);
        await _fwLite.Sync();
        await _simulation.Server.Merge();

        List<Finding> findings = [];
        if (_simulation.ReadHub().Files.Gloss(3, 0) != FromFwLite) findings.Add(new Finding(FindingKind.Stuck, "LexSense.(owner)"));
        Verdict.AssertOnlyKnownFailures(nameof(BothMoveTheSameSense_AndTheServerMerges), findings, SimulatorKnownFailures.All);
    }
}
