using System.Text.Json.Nodes;
using FwHeadless.Services;
using LexCore.Sync;
using MiniLcm;
using MiniLcm.Models;

namespace Testing.FwHeadless.Services;

/// <summary>The same tests, with edits of the text in a custom field</summary>
[Collection(nameof(CustomFieldSimulationTemplate))]
public class InterruptedSyncOfCustomFieldsTests(CustomFieldSimulationTemplate template) : InterruptedSyncTests(template);

/// <inheritdoc cref="InterruptedSyncOfCustomFieldsTests"/>
[Collection(nameof(CustomFieldSimulationTemplate))]
public class MergeCustomFieldsInForkTests(CustomFieldSimulationTemplate template) : MergeInForkTests(template);

/// <inheritdoc cref="InterruptedSyncOfCustomFieldsTests"/>
[Collection(nameof(CustomFieldSimulationTemplate))]
public class CustomFieldSyncSimulationTests(CustomFieldSimulationTemplate template) : SyncSimulationTests(template);

/// <summary>What can go wrong only with custom fields</summary>
[Collection(nameof(CustomFieldSimulationTemplate))]
public class CustomFieldSyncWorkerTests(CustomFieldSimulationTemplate template)
{
    private static readonly SyncSimulation.Glosses Initial = new(SyncSimulation.InitialGloss, SyncSimulation.InitialGloss);
    private readonly string _field = template.CustomField!;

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

    [Fact]
    public async Task AFieldDeletedInLite_StopsTheSyncAndFieldWorksKeepsItsTexts()
    {
        await using var simulation = await template.StartSimulation();
        await simulation.InLexbox(async (api, _) =>
        {
            await api.CreateEntry(new Entry { LexemeForm = { { "en", "new" } } });
            await api.DeleteCustomFieldDefinition(SyncSimulation.CustomFieldId(_field));
        });

        await ShouldStopWithoutATrace(simulation, "they were deleted in FW Lite");

        simulation.GlossesInFieldWorks().Should().Be(Initial);
    }

    /// <summary>Then FwData is changed already, but only in memory</summary>
    [Fact]
    public async Task ASyncThatStopsInTheMiddle_SavesNothing()
    {
        await using var simulation = await template.StartSimulation();
        await simulation.InLexbox(async (api, _) =>
        {
            await api.UpdateEntry(simulation.LiteWord.EntryId, new UpdateObjectInput<Entry>().Set(e => e.LexemeForm["en"], "changed"));
            await api.UpdateSense(simulation.LiteWord.EntryId, simulation.LiteWord.SenseId, new UpdateObjectInput<Sense>().Set(s => s.Gloss["en"], "changed"));
            await SyncSimulation.SetCustomText(api, simulation.LiteWord, _field, "text", "aaa");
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
        await RemoveCustomFields(pending
            ? Path.Join(simulation.FwDataProject.ProjectsPath, "pending_merge", "snapshot.json")
            : Path.Join(simulation.FwDataProject.ProjectsPath, $"{simulation.FwDataProject.Name}_snapshot.json"));

        (await simulation.Sync()).Status.Should().Be(SyncJobStatusEnum.Success);

        (await simulation.GlossesEverywhere()).Should().AllBeEquivalentTo(pending ? Initial with { LiteWord = "lite" } : Initial);
        (await simulation.Sync()).Should().Be(new SyncJobResult(new SyncResult(0, 0)));
    }

    private static async Task RemoveCustomFields(string snapshotPath)
    {
        var json = JsonNode.Parse(await File.ReadAllTextAsync(snapshotPath))!.AsObject();
        json.Remove(nameof(ProjectSnapshot.CustomFieldDefinitions)).Should().BeTrue();
        foreach (var entry in json[nameof(ProjectSnapshot.Entries)]!.AsArray())
        {
            entry!.AsObject().Remove(nameof(Entry.CustomFields)).Should().BeTrue();
            foreach (var sense in entry[nameof(Entry.Senses)]!.AsArray()) sense!.AsObject().Remove(nameof(Sense.CustomFields)).Should().BeTrue();
        }
        await File.WriteAllTextAsync(snapshotPath, json.ToJsonString());
    }
}
