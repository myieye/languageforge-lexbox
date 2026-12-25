using FwHeadless.Services;
using LexCore.Sync;
using MiniLcm;
using MiniLcm.Models;

namespace Testing.FwHeadless.Services;

/// <summary>What can go wrong only with custom fields</summary>
[Collection(nameof(CustomFieldSimulationCollection))]
public class CustomFieldSyncWorkerTests(SyncSimulationTemplate template)
{
    private static readonly SyncSimulation.Glosses Initial = new(SyncSimulation.InitialGloss, SyncSimulation.InitialGloss);

    /// <summary>Nothing of a sync that was stopped may reach anyone, neither at once nor with a later sync</summary>
    private static async Task ShouldStopWithoutATrace(SyncSimulation simulation, string message)
    {
        var fwdata = await File.ReadAllBytesAsync(simulation.FwDataProject.FilePath);
        var commits = (await simulation.CommitsInLexbox()).Length;
        for (var i = 0; i < 2; i++)
        {
            var error = (await simulation.Invoking(s => s.Sync()).Should().ThrowAsync<Exception>()).Which;
            error.ToString().Should().Contain(message);

            (await File.ReadAllBytesAsync(simulation.FwDataProject.FilePath)).AsSpan().SequenceEqual(fwdata).Should().BeTrue("the FieldWorks file is the same");
            simulation.Hub.SendReceiveMessages.Should().BeEmpty();
            PendingMergeService.Exists(simulation.FwDataProject).Should().BeFalse();
            (await simulation.CommitsInLexbox()).Should().HaveCount(commits);
        }
    }

    /// <summary>Nothing in the app can do that. But then all texts look cleared, and FieldWorks must not lose them</summary>
    [Theory, InlineData(false), InlineData(true)]
    public async Task AFieldDeletedInLite_ComesBackWithTheTextsOfFieldWorks(bool duringAMerge)
    {
        await using var simulation = await template.StartSimulation();
        Task DeleteField() => simulation.InLexbox((api, _) => api.DeleteCustomFieldDefinition(SyncSimulation.CustomFieldId));
        if (duringAMerge)
        {
            await simulation.EditInLite("lite");
            simulation.DuringNextMerge = DeleteField;
            (await simulation.Sync()).Status.Should().Be(SyncJobStatusEnum.Success);
        }
        else
        {
            await simulation.InLexbox((api, _) => SyncSimulation.SetCustomText(api, simulation.LiteWord, "lost"));
            await DeleteField();
        }

        (await simulation.Sync()).Status.Should().Be(SyncJobStatusEnum.Success);

        (await simulation.GlossesEverywhere()).Should().AllBeEquivalentTo(duringAMerge ? Initial with { LiteWord = "lite" } : Initial);
        (await simulation.Sync()).Should().Be(new SyncJobResult(new SyncResult(0, 0)));
    }

    /// <summary>Then FwData is changed already, but only in memory</summary>
    [Fact]
    public async Task ASyncThatStopsInTheMiddle_SavesNothing()
    {
        await using var simulation = await template.StartSimulation();
        await simulation.InLexbox(async (api, _) =>
        {
            await api.UpdateEntry(simulation.LiteWord.EntryId, new UpdateObjectInput<Entry>().Set(e => e.LexemeForm["en"], "changed"));
            await api.UpdateSense(simulation.LiteWord.EntryId, simulation.LiteWord.SenseId, new UpdateObjectInput<Sense>().Set(s => s.Gloss["en"], "text"));
            await SyncSimulation.SetCustomText(api, simulation.LiteWord, "text", "aaa");
        });

        await ShouldStopWithoutATrace(simulation, "unable to find writing system with id 'aaa'");

        await simulation.InLexbox(async (api, _) => await api.CreateWritingSystem(new WritingSystem
        {
            Id = Guid.NewGuid(), WsId = "aaa", Name = "new", Abbreviation = "new", Font = "Arial", Type = WritingSystemType.Analysis
        }));
        (await simulation.Sync()).Status.Should().Be(SyncJobStatusEnum.Success);
        simulation.GlossesInFieldWorks().Should().Be(Initial with { LiteWord = "text" });
        simulation.Hub.ServerFwData.Should().Contain(">changed<", "the rest arrives too");
    }

    /// <summary>After an older server ran, or in a merge that it left pending</summary>
    [Theory, InlineData(false), InlineData(true)]
    public async Task ASnapshotFromAnOlderServer_ClearsNothing(bool pending)
    {
        await using var simulation = await template.StartSimulation();
        if (pending)
        {
            await simulation.EditInLite("lite");
            simulation.Hub.NextFault = SendReceiveFault.PullFails;
            (await simulation.Sync()).Status.Should().Be(SyncJobStatusEnum.SendReceiveFailed);
        }
        await simulation.RemoveCustomFieldsFromSnapshot(pending);

        (await simulation.Sync()).Status.Should().Be(SyncJobStatusEnum.Success);

        (await simulation.GlossesEverywhere()).Should().AllBeEquivalentTo(pending ? Initial with { LiteWord = "lite" } : Initial);
        (await simulation.Sync()).Should().Be(new SyncJobResult(new SyncResult(0, 0)));
    }
}
