using LexCore.Sync;

namespace Testing.FwHeadless.Services;

/// <summary>What a sync does to the data when nothing goes wrong</summary>
[Collection(nameof(SyncSimulationTemplate))]
public class SyncSimulationTests(SyncSimulationTemplate template)
{
    [Fact]
    public async Task Sync_ExchangesTheEditsOfBothSides()
    {
        await using var simulation = await template.StartSimulation();
        await simulation.EditInLite("lite");
        simulation.EditInFieldWorks("fieldworks");

        var result = await simulation.Sync();

        result.Status.Should().Be(SyncJobStatusEnum.Success);
        (await simulation.GlossesEverywhere()).Should().AllBeEquivalentTo(new SyncSimulation.Glosses("lite", "fieldworks"));
    }

    [Fact]
    public async Task Sync_WithoutEdits_ChangesNothing()
    {
        await using var simulation = await template.StartSimulation();

        var result = await simulation.Sync();

        result.Should().Be(new SyncJobResult(new SyncResult(0, 0)));
        simulation.Hub.SendReceiveMessages.Should().BeEmpty();
        (await simulation.GlossesEverywhere()).Should()
            .AllBeEquivalentTo(new SyncSimulation.Glosses(SyncSimulation.InitialGloss, SyncSimulation.InitialGloss));
    }

    [Fact]
    public async Task Sync_BothSidesEditedTheSameField_FieldWorksWins()
    {
        await using var simulation = await template.StartSimulation();
        await simulation.EditInLite(simulation.FieldWorksWord, "lite");
        simulation.EditInFieldWorks("fieldworks");

        await simulation.Sync();

        (await simulation.GlossesEverywhere()).Should().AllBeEquivalentTo(new SyncSimulation.Glosses(SyncSimulation.InitialGloss, "fieldworks"));
    }
}
