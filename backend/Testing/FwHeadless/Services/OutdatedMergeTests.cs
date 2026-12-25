using System.Text.Json.Nodes;
using FwHeadless.Services;
using LexCore.Sync;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using MiniLcm.Models;

namespace Testing.FwHeadless.Services;

/// <summary>
/// A merge is left unfinished, FwHeadless is rolled back to a version that knows nothing about pending merges and syncs without it,
/// and is then deployed again. The merge is over by then: its snapshot would make everything that was synced since look like edits in FieldWorks.
/// </summary>
[Collection(nameof(SyncSimulationTemplate))]
public class OutdatedMergeTests(SyncSimulationTemplate template)
{
    private const string Initial = SyncSimulation.InitialGloss;

    public static TheoryData<SendReceiveFault?, CrashPoint?> Leftovers => new()
    {
        { SendReceiveFault.PullFails, null },
        { SendReceiveFault.PushFails, null },
        { SendReceiveFault.AnswerLost, null },
        { null, CrashPoint.BeforeSavingFwData },
        { null, CrashPoint.AfterSendReceive },
        { null, CrashPoint.BeforeUpload },
        { null, CrashPoint.AfterUpload },
        { null, CrashPoint.BeforeReplacingTheSnapshot },
        { null, CrashPoint.AfterReplacingTheSnapshot },
    };

    private static async Task LeaveAMerge(SyncSimulation simulation, SendReceiveFault? fault, CrashPoint? crash = null)
    {
        await simulation.EditInLite("one");
        simulation.EditInFieldWorks("fieldworks one");
        simulation.Hub.NextFault = fault;
        simulation.NextCrash = crash;
        (await simulation.SyncUnlessKilled())?.Status.Should().NotBe(SyncJobStatusEnum.Success);
        simulation.Hub.NextFault.Should().BeNull("the fault should have happened");
        simulation.NextCrash.Should().BeNull("the crash should have happened");
        PendingMergeService.Exists(simulation.FwDataProject).Should().BeTrue();
    }

    /// <summary>The older version sees the project without the folder, and leaves the folder as it is</summary>
    private static async Task WhileRolledBack(SyncSimulation simulation, Func<Task> action)
    {
        var folder = simulation.PendingMergeFolder;
        var hidden = Path.Join(simulation.FwDataProject.ProjectsPath, "hidden");
        Directory.Move(folder, hidden);
        await action();
        Directory.Exists(folder).Should().BeFalse("those syncs should have finished");
        Directory.Move(hidden, folder);
    }

    private static async Task SyncSuccessfully(SyncSimulation simulation, int times = 2)
    {
        for (var i = 0; i < times; i++) (await simulation.Sync()).Status.Should().Be(SyncJobStatusEnum.Success);
    }

    /// <summary>An FwHeadless from before the hash has recorded the merge</summary>
    private static async Task RemoveHash(SyncSimulation simulation)
    {
        var state = JsonNode.Parse(await File.ReadAllTextAsync(StatePath(simulation)))!.AsObject();
        state.Remove(nameof(PendingMerge.BaseSnapshotHash)).Should().BeTrue();
        await File.WriteAllTextAsync(StatePath(simulation), state.ToJsonString());
    }

    /// <summary>A copy of the project folder that didn't keep the times</summary>
    private static async Task LoseFileTimes(SyncSimulation simulation)
    {
        await Task.Delay(10);
        foreach (var file in Directory.GetFiles(simulation.FwDataProject.ProjectsPath, "*", SearchOption.AllDirectories))
            File.SetLastWriteTimeUtc(file, DateTime.UtcNow);
    }

    private static string StatePath(SyncSimulation simulation) => Path.Join(simulation.PendingMergeFolder, "state.json");

    private static string[] SetAside(SyncSimulation simulation) =>
        Directory.GetDirectories(simulation.FwDataProject.ProjectsPath, "pending_merge_outdated_*");

    [Theory]
    [MemberData(nameof(Leftovers))]
    [InlineData(SendReceiveFault.PushFails, null, true)]
    public async Task TheNewestEditsStay(SendReceiveFault? fault, CrashPoint? crash, bool deleteRepo = false)
    {
        await using var simulation = await template.StartSimulation();
        await LeaveAMerge(simulation, fault, crash);
        await WhileRolledBack(simulation, async () =>
        {
            await simulation.EditInLite("two");
            simulation.EditInFieldWorks("fieldworks two");
            await SyncSuccessfully(simulation);
        });
        await simulation.EditInLite("three");
        await simulation.EditInLite(simulation.FieldWorksWord, "corrected in lite");
        if (deleteRepo) simulation.DeleteRepo();

        await SyncSuccessfully(simulation);

        (await simulation.GlossesEverywhere()).Should().AllBeEquivalentTo(new SyncSimulation.Glosses("three", "corrected in lite"));
        PendingMergeService.Exists(simulation.FwDataProject).Should().BeFalse();
    }

    [Fact]
    public async Task AWordThatWasCreatedSince_StaysDeleted()
    {
        await using var simulation = await template.StartSimulation();
        await LeaveAMerge(simulation, SendReceiveFault.PushFails);
        var word = Guid.NewGuid();
        await WhileRolledBack(simulation, async () =>
        {
            await simulation.InLite(api => api.CreateEntry(new Entry { Id = word, LexemeForm = { { "en", "newer" } } }));
            await SyncSuccessfully(simulation);
            simulation.Hub.ServerFwData.Should().Contain(word.ToString());
        });
        await simulation.InLite(api => api.DeleteEntry(word));

        await SyncSuccessfully(simulation);

        await simulation.InLite(async api => (await api.GetEntry(word)).Should().BeNull());
        simulation.Hub.ServerFwData.Should().NotContain(word.ToString());
    }

    /// <summary>
    /// The merge is in FwData, but was never committed. The older version finds nothing to merge, so it sends nothing and is content.
    /// Uncommitted changes aren't counted, so nothing else would send them either.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task WhatWasNeverCommitted_IsSent(bool sendingFailsAtFirst)
    {
        await using var simulation = await template.StartSimulation();
        await simulation.EditInLite("one");
        simulation.Hub.NextFault = SendReceiveFault.PullFails;
        (await simulation.Sync()).Status.Should().Be(SyncJobStatusEnum.SendReceiveFailed);
        await WhileRolledBack(simulation, () => SyncSuccessfully(simulation));
        simulation.GlossesInFieldWorks().LiteWord.Should().Be(Initial, "the test needs something that wasn't sent");
        if (sendingFailsAtFirst)
        {
            simulation.Hub.NextFault = SendReceiveFault.PullFails;
            (await simulation.Sync()).Status.Should().Be(SyncJobStatusEnum.SendReceiveFailed);
        }

        await SyncSuccessfully(simulation, times: 1);

        (await simulation.GlossesEverywhere()).Should().AllBeEquivalentTo(new SyncSimulation.Glosses("one", Initial));
        SetAside(simulation).Should().ContainSingle();
    }

    /// <summary>Then the project's snapshot has the same content as when the merge started</summary>
    [Fact]
    public async Task TheNewestEditStays_EvenIfEverythingWasChangedBack()
    {
        await using var simulation = await template.StartSimulation();
        await simulation.EditInLite("one");
        simulation.Hub.NextFault = SendReceiveFault.PushFails;
        (await simulation.Sync()).Status.Should().Be(SyncJobStatusEnum.SendReceiveFailed);
        var snapshot = await File.ReadAllBytesAsync(simulation.SnapshotPath);
        await WhileRolledBack(simulation, async () =>
        {
            await SyncSuccessfully(simulation);
            await simulation.EditInLite(Initial);
            await SyncSuccessfully(simulation);
        });
        (await File.ReadAllBytesAsync(simulation.SnapshotPath)).Should().Equal(snapshot);
        await simulation.EditInLite("two");

        await SyncSuccessfully(simulation);

        (await simulation.GlossesEverywhere()).Should().AllBeEquivalentTo(new SyncSimulation.Glosses("two", Initial));
    }

    public enum RecordedBy { ThisVersion, AnOlderVersion, ThisVersionAndTheFileTimesAreLost }

    [Theory]
    [InlineData(RecordedBy.ThisVersion)]
    [InlineData(RecordedBy.AnOlderVersion)]
    [InlineData(RecordedBy.ThisVersionAndTheFileTimesAreLost)]
    public async Task AnOutdatedMerge_IsRecognized_AndKeptAside(RecordedBy recordedBy)
    {
        await using var simulation = await template.StartSimulation();
        await LeaveAMerge(simulation, SendReceiveFault.PushFails);
        if (recordedBy == RecordedBy.AnOlderVersion) await RemoveHash(simulation);
        var fork = await File.ReadAllBytesAsync(PendingMergeService.ForkPath(simulation.FwDataProject));
        await WhileRolledBack(simulation, () => SyncSuccessfully(simulation));
        if (recordedBy == RecordedBy.ThisVersionAndTheFileTimesAreLost) await LoseFileTimes(simulation);
        await simulation.EditInLite("two");

        await SyncSuccessfully(simulation);

        (await simulation.GlossesEverywhere()).Should().AllBeEquivalentTo(new SyncSimulation.Glosses("two", "fieldworks one"));
        var setAside = SetAside(simulation).Should().ContainSingle().Subject;
        Directory.GetFiles(setAside).Select(Path.GetFileName).Should().Contain(["state.json", "snapshot.json", "fork.sqlite"]);
        (await File.ReadAllBytesAsync(Path.Join(setAside, "fork.sqlite"))).Should().Equal(fork);
    }

    public static TheoryData<RecordedBy, CrashPoint> NotOutdated
    {
        get
        {
            var data = new TheoryData<RecordedBy, CrashPoint>();
            foreach (var recordedBy in Enum.GetValues<RecordedBy>())
            foreach (var crash in new[] { CrashPoint.AfterSendReceive, CrashPoint.BeforeUpload, CrashPoint.BeforeReplacingTheSnapshot })
                data.Add(recordedBy, crash);
            return data;
        }
    }

    /// <summary>The project's snapshot is still the one that the merge started from, so the merge has to be finished</summary>
    [Theory]
    [MemberData(nameof(NotOutdated))]
    public async Task AMergeThatIsNotOutdated_IsFinished(RecordedBy recordedBy, CrashPoint crash)
    {
        await using var simulation = await template.StartSimulation();
        await LeaveAMerge(simulation, fault: null, crash);
        if (recordedBy == RecordedBy.AnOlderVersion) await RemoveHash(simulation);
        if (recordedBy == RecordedBy.ThisVersionAndTheFileTimesAreLost) await LoseFileTimes(simulation);
        await simulation.EditInLite("two");

        await SyncSuccessfully(simulation);

        (await simulation.GlossesEverywhere()).Should().AllBeEquivalentTo(new SyncSimulation.Glosses("two", "fieldworks one"));
        SetAside(simulation).Should().BeEmpty();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AStopWhileSettingItAside_CostsNothing(bool after)
    {
        await using var simulation = await template.StartSimulation();
        await LeaveAMerge(simulation, SendReceiveFault.PushFails);
        await WhileRolledBack(simulation, () => SyncSuccessfully(simulation));
        await simulation.EditInLite("two");
        simulation.KillAfterSettingAside = after;

        (await simulation.SyncUnlessKilled()).Should().BeNull();
        simulation.KillAfterSettingAside.Should().BeNull();
        await SyncSuccessfully(simulation);

        (await simulation.GlossesEverywhere()).Should().AllBeEquivalentTo(new SyncSimulation.Glosses("two", "fieldworks one"));
        SetAside(simulation).Should().ContainSingle();
    }

    public static TheoryData<CrashPoint> CrashPoints => new(Enum.GetValues<CrashPoint>());

    [Theory]
    [MemberData(nameof(CrashPoints))]
    public async Task AStopInTheSyncThatSetsItAside_CostsNothing(CrashPoint crash)
    {
        await using var simulation = await template.StartSimulation();
        await LeaveAMerge(simulation, SendReceiveFault.PushFails);
        await WhileRolledBack(simulation, () => SyncSuccessfully(simulation));
        await simulation.EditInLite("two");
        simulation.NextCrash = crash;
        (await simulation.SyncUnlessKilled()).Should().BeNull();
        await simulation.EditInLite("three");

        await SyncSuccessfully(simulation);

        (await simulation.GlossesEverywhere()).Should().AllBeEquivalentTo(new SyncSimulation.Glosses("three", "fieldworks one"));
        SetAside(simulation).Should().ContainSingle();
    }

    [Fact]
    public async Task RegeneratingTheSnapshot_LeavesItToTheNextSync()
    {
        await using var simulation = await template.StartSimulation();
        await LeaveAMerge(simulation, SendReceiveFault.PushFails);
        await WhileRolledBack(simulation, () => SyncSuccessfully(simulation));

        (await simulation.RegenerateSnapshot(discardPendingMerge: true)).Result.Should().BeOfType<Ok>();
        simulation.RequestedHarmonySyncs.Should().BeEmpty("nothing new has to go to Lexbox");
        await simulation.EditInLite("two");
        await SyncSuccessfully(simulation);

        (await simulation.GlossesEverywhere()).Should().AllBeEquivalentTo(new SyncSimulation.Glosses("two", "fieldworks one"));
        SetAside(simulation).Should().ContainSingle();
    }

    [Theory]
    [InlineData(SendReceiveFault.PullFails)]
    [InlineData(SendReceiveFault.PushFails)]
    public async Task AHarmonySync_LeavesItToTheNextSync(SendReceiveFault fault)
    {
        await using var simulation = await template.StartSimulation();
        await LeaveAMerge(simulation, fault);
        await WhileRolledBack(simulation, () => SyncSuccessfully(simulation));

        (await simulation.Sync(onlyHarmony: true)).Status.Should().Be(SyncJobStatusEnum.SuccessHarmonyOnly);

        PendingMergeService.Exists(simulation.FwDataProject).Should().BeTrue();
        await simulation.EditInLite("two");
        await SyncSuccessfully(simulation);
        (await simulation.GlossesEverywhere()).Should().AllBeEquivalentTo(new SyncSimulation.Glosses("two", "fieldworks one"));
        SetAside(simulation).Should().ContainSingle();
    }

    /// <summary>The snapshot that the admin asked for has to stay, not the one of the merge</summary>
    [Fact]
    public async Task AStopBetweenRegeneratingTheSnapshotAndRemovingTheMerge_CostsNothing()
    {
        await using var simulation = await template.StartSimulation();
        await LeaveAMerge(simulation, fault: null, CrashPoint.BeforeUpload);
        simulation.NextCrash = CrashPoint.AfterReplacingTheSnapshot;
        await simulation.Invoking(s => s.RegenerateSnapshot(discardPendingMerge: true, preserveAllFieldWorksCommits: true))
            .Should().ThrowAsync<SimulatedCrashException>();
        PendingMergeService.Exists(simulation.FwDataProject).Should().BeTrue();
        await simulation.EditInLite("two");
        await simulation.EditInLite(simulation.FieldWorksWord, "corrected in lite");

        await SyncSuccessfully(simulation);

        (await simulation.GlossesEverywhere()).Should().AllBeEquivalentTo(new SyncSimulation.Glosses("two", "corrected in lite"));
    }

    /// <summary>Whether the merge was sent can't be known then, so it may be the only one that has it</summary>
    [Theory]
    [InlineData("")]
    [InlineData("null")]
    [InlineData("{}")]
    [InlineData("""{"Id":"","Sent":true}""")]
    [InlineData("half")]
    public async Task AnUnreadableRecord_IsReported_AndNothingIsDeleted(string content)
    {
        await using var simulation = await template.StartSimulation();
        await LeaveAMerge(simulation, fault: null, CrashPoint.BeforeUpload);
        var state = await File.ReadAllTextAsync(StatePath(simulation));
        await File.WriteAllTextAsync(StatePath(simulation), content == "half" ? state[..(state.Length / 2)] : content);
        await simulation.EditInLite(simulation.FieldWorksWord, "corrected in lite");
        var before = (simulation.GlossesInFwDataFile(), await simulation.GlossesInSnapshot());

        await simulation.Invoking(s => s.Sync()).Should().ThrowAsync<UnreadablePendingMergeException>();
        await simulation.StartFwHeadless();
        var problem = (await simulation.RegenerateSnapshot(discardPendingMerge: true, preserveAllFieldWorksCommits: true))
            .Result.Should().BeOfType<ProblemHttpResult>().Subject;

        problem.StatusCode.Should().Be(StatusCodes.Status409Conflict);
        problem.ProblemDetails.Detail.Should().Contain("nothing was deleted");
        (simulation.GlossesInFwDataFile(), await simulation.GlossesInSnapshot()).Should().Be(before);
        await File.WriteAllTextAsync(StatePath(simulation), state);
        await SyncSuccessfully(simulation);
        (await simulation.GlossesEverywhere()).Should().AllBeEquivalentTo(new SyncSimulation.Glosses("one", "corrected in lite"));
    }

    /// <summary>Such a sync can't work until an admin regenerates the snapshot. An old snapshot in its place would cost edits without anyone noticing.</summary>
    [Fact]
    public async Task AHalfWrittenProjectSnapshot_IsNotReplacedWithTheOutdatedOne()
    {
        await using var simulation = await template.StartSimulation();
        await LeaveAMerge(simulation, SendReceiveFault.PushFails);
        await WhileRolledBack(simulation, () => SyncSuccessfully(simulation));
        await File.WriteAllTextAsync(simulation.SnapshotPath, (await File.ReadAllTextAsync(simulation.SnapshotPath))[..100]);

        await simulation.Invoking(s => s.Sync()).Should().ThrowAsync<System.Text.Json.JsonException>();

        SetAside(simulation).Should().ContainSingle();
        (await simulation.RegenerateSnapshot()).Result.Should().BeOfType<Ok>();
        await simulation.EditInLite("two");
        await SyncSuccessfully(simulation);
        (await simulation.GlossesEverywhere()).Should().AllBeEquivalentTo(new SyncSimulation.Glosses("two", "fieldworks one"));
    }
}
