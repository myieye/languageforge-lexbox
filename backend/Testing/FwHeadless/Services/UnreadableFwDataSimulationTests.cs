using LexCore.Sync;
using FwHeadless.Services;

namespace Testing.FwHeadless.Services;

/// <summary>A record in the project file that liblcm can only load in part, see UnreadableFwDataException</summary>
public class UnreadableFwDataSimulationTests(SyncSimulationTemplate template) : IClassFixture<SyncSimulationTemplate>
{
    private const string Undefined = """<Custom name="Deleted field"><AUni ws="en">text</AUni></Custom>""";

    private static void Break(SyncSimulation simulation) => simulation.Hub.EditInFieldWorks(fwdata =>
    {
        var start = fwdata.IndexOf($"guid=\"{simulation.FieldWorksWord.SenseId}\"", StringComparison.Ordinal);
        while (!fwdata[..start].EndsWith("<rt class=\"LexSense\" ", StringComparison.Ordinal))
            start = fwdata.IndexOf($"guid=\"{simulation.FieldWorksWord.SenseId}\"", start + 1, StringComparison.Ordinal);
        return fwdata.Insert(fwdata.IndexOf('>', start) + 1, Undefined);
    });

    [Theory]
    [InlineData(null)]
    [InlineData(CrashPoint.BeforeSavingFwData)]
    [InlineData(CrashPoint.AfterSendReceive)]
    [InlineData(CrashPoint.BeforeUpload)]
    public async Task AnUnreadableRecord_StopsTheMergeUntilItIsRepaired_AndNothingIsLost(CrashPoint? killedBefore)
    {
        await using var simulation = await template.StartSimulation();
        await simulation.EditInLite("one");
        if (killedBefore is not null)
        {
            simulation.NextCrash = killedBefore;
            (await simulation.SyncUnlessKilled()).Should().BeNull();
        }
        simulation.EditInFieldWorks("fieldworks");
        Break(simulation);

        for (var i = 0; i < 2; i++)
        {
            var result = await simulation.Sync();
            result.Status.Should().Be(SyncJobStatusEnum.ProjectIncompatible);
            result.Error.Should().Contain(simulation.FieldWorksWord.SenseId.ToString());
            simulation.Hub.ServerFwData.Should().Contain(Undefined);
            (await simulation.GlossesInLite()).LiteWord.Should().Be("one");
        }
        PendingMergeService.Exists(simulation.FwDataProject).Should().BeFalse("what FieldWorks already has can be finished without the project file");
        await simulation.EditInLite("two");

        simulation.Hub.EditInFieldWorks(fwdata => fwdata.Replace(Undefined, ""));
        (await simulation.Sync()).Status.Should().Be(SyncJobStatusEnum.Success);

        (await simulation.GlossesEverywhere()).Should().AllBeEquivalentTo(new SyncSimulation.Glosses("two", "fieldworks"));
    }
}
