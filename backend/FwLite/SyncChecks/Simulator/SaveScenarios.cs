namespace SyncChecks.Simulator;

/// <summary>The server's .fwdata file, which liblcm writes on another thread after saying that it is saved, and refuses to write if anyone else has.</summary>
public class SaveScenarios : IAsyncLifetime
{
    private const string FwLite = "FwLite";
    private const string X = "x";

    private World _world = null!;

    public Task InitializeAsync() => Task.CompletedTask;

    public async Task DisposeAsync() => await _world.DisposeAsync();

    /// <summary>In a large project liblcm needs long to write the file, and the server has to wait for it. Nothing here may do that instead.</summary>
    [FullRunFact]
    public async Task TheServerSendsALargeProjectOnlyWhenItIsWritten()
    {
        await StartWithEditsOnBothSides(StartProject.Sena3);

        await _world.Merge();
        _world.Simulation.Server.SendReceives.Reports[^1].FlexFileWasWritten.Should().BeTrue();

        await _world.SettleAndJudge(nameof(TheServerSendsALargeProjectOnlyWhenItIsWritten));
    }

    [Fact]
    public async Task SomethingElseChangesTheServersFlexFileDuringTheSync()
    {
        await StartWithEditsOnBothSides();

        await _world.FailToSaveBecauseTheFlexFileChanged();

        await _world.Merge();
        await _world.SettleAndJudge(nameof(SomethingElseChangesTheServersFlexFileDuringTheSync));
    }

    [Fact]
    public async Task AnotherProgramHasTheServersFlexProjectOpen()
    {
        await StartWithEditsOnBothSides();

        await _world.FailToOpenFlexProject();

        await _world.Merge();
        await _world.SettleAndJudge(nameof(AnotherProgramHasTheServersFlexProjectOpen));
    }

    private async Task StartWithEditsOnBothSides(StartProject project = StartProject.Small)
    {
        _world = await World.Start(project);
        await _world.AddFwLiteUser(FwLite);
        await _world.AddFlexUser(X);
        await _world.EditGloss(FwLite, 0, 0);
        await _world.AddSense(FwLite, 1);
        await _world.EditGloss(X, 2, 0);
        await _world.Sync(FwLite);
        await _world.Sync(X);
    }
}
