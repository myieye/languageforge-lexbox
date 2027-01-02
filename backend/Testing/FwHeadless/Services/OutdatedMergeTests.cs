using System.Text.Json.Nodes;
using FwHeadless.Services;
using LexCore.Sync;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using MiniLcm;
using MiniLcm.Models;

namespace Testing.FwHeadless.Services;

/// <summary>
/// A merge is left unfinished, FwHeadless is rolled back to a version that knows nothing about pending merges and syncs without it,
/// and is then deployed again. The merge is over by then: its snapshot would make everything that was synced since look like edits in FieldWorks.
/// </summary>
public class OutdatedMergeTests(SyncSimulationTemplate template) : IClassFixture<SyncSimulationTemplate>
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

    /// <summary>The older version was killed while Send/Receive wrote the project file</summary>
    [Fact]
    public async Task ADamagedProjectFile_IsRebuiltFirst()
    {
        await using var simulation = await template.StartSimulation();
        await LeaveAMerge(simulation, SendReceiveFault.PushFails);
        await WhileRolledBack(simulation, async () =>
        {
            await simulation.EditInLite("two");
            await SyncSuccessfully(simulation);
        });
        await File.WriteAllTextAsync(simulation.FwDataProject.FilePath, "<languageproject");
        await simulation.EditInLite("three");
        simulation.EditInFieldWorks("fieldworks three");

        await SyncSuccessfully(simulation);

        (await simulation.GlossesEverywhere()).Should().AllBeEquivalentTo(new SyncSimulation.Glosses("three", "fieldworks three"));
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

    /// <summary>FieldWorks doesn't have a recording whose file wasn't uploaded yet, and the merge that is set aside knows that too</summary>
    [Theory]
    [InlineData(SendReceiveFault.PullFails)]
    [InlineData(SendReceiveFault.PushFails)]
    public async Task ARecordingThatWaitsForItsFile_Stays(SendReceiveFault fault)
    {
        const string audioWs = "en-Zxxx-x-audio";
        var recording = $"sil-media://localhost/{Guid.NewGuid()}";
        await using var simulation = await template.StartSimulation();
        await simulation.InLexbox(async (api, _) => await api.CreateWritingSystem(new WritingSystem
        {
            Id = Guid.NewGuid(), WsId = audioWs, Name = "audio", Abbreviation = "audio", Font = "Arial", Type = WritingSystemType.Vernacular
        }));
        // The older version can't merge a writing system that FieldWorks has already
        await SyncSuccessfully(simulation);
        await simulation.InLexbox(async (api, _) =>
            await api.UpdateEntry(simulation.LiteWord.EntryId, new UpdateObjectInput<Entry>().Set(e => e.CitationForm[audioWs], recording)));
        await LeaveAMerge(simulation, fault);
        await WhileRolledBack(simulation, () => SyncSuccessfully(simulation));
        await simulation.EditInLite("two");

        await SyncSuccessfully(simulation);

        SetAside(simulation).Should().ContainSingle();
        await simulation.InLexbox(async (api, _) =>
            (await api.GetEntry(simulation.LiteWord.EntryId))!.CitationForm[audioWs].Should().Be(recording));
        (await simulation.GlossesEverywhere()).Should().AllBeEquivalentTo(new SyncSimulation.Glosses("two", "fieldworks one"));
    }

    /// <summary>Then the project's snapshot has the same content as when the merge started</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task TheNewestEditStays_EvenIfEverythingWasChangedBack(bool clockWasAheadBefore)
    {
        await using var simulation = await template.StartSimulation();
        if (clockWasAheadBefore) File.SetLastWriteTimeUtc(simulation.SnapshotPath, DateTime.UtcNow.AddMinutes(5));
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

        var result = await simulation.Sync();
        result.Status.Should().Be(SyncJobStatusEnum.ProjectIncompatible);
        result.Error.Should().Contain("Nothing was synced").And.NotContain("state.json", "that is for an admin of the server");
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

    /// <summary>
    /// The message says how to give up such a merge. Without any record, nothing would send what it has left in FwData.
    /// A reset of the project deletes the repository, but not the record.
    /// </summary>
    [Theory]
    [InlineData(SendReceiveFault.PullFails, false)]
    [InlineData(SendReceiveFault.PullFails, true)]
    [InlineData(SendReceiveFault.PushFails, false)]
    [InlineData(SendReceiveFault.PushFails, true)]
    [InlineData(SendReceiveFault.AnswerLost, false)]
    [InlineData(SendReceiveFault.AnswerLost, true)]
    public async Task AnUnreadableRecord_CanBeGivenUp_WithoutLosingWhatLiteChanged(SendReceiveFault fault, bool deleteRepo)
    {
        await using var simulation = await template.StartSimulation();
        await LeaveAMerge(simulation, fault);
        await File.WriteAllTextAsync(StatePath(simulation), """{"Id":"0a1b""");
        if (deleteRepo) simulation.DeleteRepo();
        (await simulation.Sync()).Status.Should().Be(SyncJobStatusEnum.ProjectIncompatible);
        // For the log
        new UnreadablePendingMergeException().Message.Should().Contain(UnreadablePendingMergeException.GiveUp);

        await File.WriteAllTextAsync(StatePath(simulation), UnreadablePendingMergeException.GiveUp);
        await SyncSuccessfully(simulation);

        (await simulation.GlossesEverywhere()).Should().AllBeEquivalentTo(new SyncSimulation.Glosses("one", "fieldworks one"));
        SetAside(simulation).Should().ContainSingle();
    }

    /// <summary>
    /// A known limit: FW Lite's edit is only in the project file that is deleted, while the new snapshot says that FieldWorks has it.
    /// So the older value from the repository looks like an edit in FieldWorks. The docs tell admins to sync first.
    /// </summary>
    [Theory]
    [InlineData(SendReceiveFault.PullFails, false, false)]
    [InlineData(SendReceiveFault.PullFails, true, false)]
    [InlineData(SendReceiveFault.PushFails, true, false)]
    [InlineData(SendReceiveFault.PullFails, false, true)]
    [InlineData(SendReceiveFault.PullFails, true, true)]
    [InlineData(SendReceiveFault.PushFails, true, true)]
    public async Task WhatWasNotSent_IsReverted_IfTheRepoIsDeletedBeforeTheNextSync(SendReceiveFault fault, bool discarded, bool syncedFirst)
    {
        await using var simulation = await template.StartSimulation();
        await LeaveAMerge(simulation, fault);
        if (discarded) (await simulation.RegenerateSnapshot(discardPendingMerge: true)).Result.Should().BeOfType<Ok>();
        else await WhileRolledBack(simulation, () => SyncSuccessfully(simulation));
        if (syncedFirst) await SyncSuccessfully(simulation, times: 1);
        simulation.DeleteRepo();

        await SyncSuccessfully(simulation);

        (await simulation.GlossesEverywhere()).Should().AllBeEquivalentTo(new SyncSimulation.Glosses(syncedFirst ? "one" : Initial, "fieldworks one"));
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

    /// <summary>The last sync wrote the project's snapshot on a computer whose clock was ahead, or before the clock was corrected</summary>
    [Theory]
    [InlineData(CrashPoint.AfterSendReceive)]
    [InlineData(CrashPoint.BeforeUpload)]
    [InlineData(CrashPoint.BeforeReplacingTheSnapshot)]
    [InlineData(CrashPoint.BeforeReplacingTheSnapshot, true)]
    public async Task ASnapshotFromAClockThatWasAhead_DoesNotOutdateTheMerge(CrashPoint crash, bool roundFileTimes = false)
    {
        await using var simulation = await template.StartSimulation();
        File.SetLastWriteTimeUtc(simulation.SnapshotPath, DateTime.UtcNow.AddMinutes(5));
        await LeaveAMerge(simulation, fault: null, crash);
        if (roundFileTimes) RoundFileTimes(simulation);
        await simulation.EditInLite("two");
        await simulation.EditInLite(simulation.FieldWorksWord, "corrected in lite");

        await SyncSuccessfully(simulation);

        (await simulation.GlossesEverywhere()).Should().AllBeEquivalentTo(new SyncSimulation.Glosses("two", "corrected in lite"));
        SetAside(simulation).Should().BeEmpty();
    }

    /// <summary>
    /// The admin's snapshot ends the merge, but FwData still has something of it that was never committed. Uncommitted changes aren't counted,
    /// so nothing else would send them.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task WhatADiscardedMergeLeftUncommitted_IsSent(bool deleteRepoLater)
    {
        await using var simulation = await template.StartSimulation();
        await simulation.EditInLite("one");
        simulation.Hub.NextFault = SendReceiveFault.PullFails;
        (await simulation.Sync()).Status.Should().Be(SyncJobStatusEnum.SendReceiveFailed);
        (await simulation.RegenerateSnapshot(discardPendingMerge: true)).Result.Should().BeOfType<Ok>();

        await SyncSuccessfully(simulation, times: 1);
        if (deleteRepoLater)
        {
            simulation.DeleteRepo();
            await SyncSuccessfully(simulation, times: 1);
        }

        (await simulation.GlossesEverywhere()).Should().AllBeEquivalentTo(new SyncSimulation.Glosses("one", Initial));
    }

    /// <summary>A copy of the folder without the times makes FwData look saved, and what else is uncommitted would then be committed as this merge</summary>
    [Fact]
    public async Task AMergeThatWasNeverSaved_IsRecognized_EvenIfTheFileTimesAreLost()
    {
        await using var simulation = await template.StartSimulation();
        var fwDataFile = simulation.FwDataProject.FilePath;
        await File.WriteAllTextAsync(fwDataFile, (await File.ReadAllTextAsync(fwDataFile))
            .Replace("""<DoNotUseForParsing val="False" />""", """<DoNotUseForParsing val="True" />"""));
        await simulation.EditInLite("one");
        simulation.NextCrash = CrashPoint.BeforeSavingFwData;
        (await simulation.SyncUnlessKilled()).Should().BeNull();
        await LoseFileTimes(simulation);

        await SyncSuccessfully(simulation);

        (await simulation.GlossesEverywhere()).Should().AllBeEquivalentTo(new SyncSimulation.Glosses("one", Initial));
    }

    /// <summary>
    /// Random edits, faults, rollbacks and copies of the folder. Nobody edits a word before they have its latest gloss,
    /// so the result has to be the one of a run in which nothing goes wrong: the last edit of each word.
    /// </summary>
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    public async Task RandomSequence(int seed)
    {
        var random = new Random(seed);
        await using var simulation = await template.StartSimulation();
        var expected = new SyncSimulation.Glosses(Initial, Initial);
        var log = new List<string>();
        for (var i = 0; i < 25; i++)
        {
            switch (random.Next(10))
            {
                case < 4:
                    await Edit(i);
                    break;
                case < 8:
                    simulation.Hub.NextFault = random.Next(2) == 0 ? RandomValue<SendReceiveFault>() : null;
                    simulation.NextCrash = random.Next(2) == 0 ? RandomValue<CrashPoint>() : null;
                    if (random.Next(4) == 0) simulation.KillAfterSettingAside = random.Next(2) == 0;
                    log.Add($"sync with {simulation.Hub.NextFault}, {simulation.NextCrash}, {simulation.KillAfterSettingAside}");
                    await simulation.SyncUnlessKilled();
                    simulation.KillAfterSettingAside = null;
                    break;
                case 8 when PendingMergeService.Exists(simulation.FwDataProject):
                    simulation.Hub.NextFault = null;
                    simulation.NextCrash = null;
                    log.Add("rollback");
                    await WhileRolledBack(simulation, async () =>
                    {
                        // Before its first sync has finished, FwData can have something that the older version takes for edits in FieldWorks.
                        // That is what pending merges are for.
                        await SyncSuccessfully(simulation);
                        for (var j = random.Next(3); j > 0; j--)
                        {
                            await Edit(100 * i + j);
                            await SyncSuccessfully(simulation, random.Next(1, 3));
                        }
                    });
                    log.Add("forward");
                    break;
                case 9:
                    var what = random.Next(5);
                    log.Add($"something else {what}");
                    if (what == 0) await LoseFileTimes(simulation);
                    if (what == 1) RoundFileTimes(simulation);
                    if (what == 2) await simulation.StartFwHeadless();
                    if (what == 3 && Directory.Exists(simulation.FwDataProject.ProjectFolder)) await simulation.SyncUnlessKilled(onlyHarmony: true);
                    if (what == 4) File.SetLastWriteTimeUtc(simulation.SnapshotPath, File.GetLastWriteTimeUtc(simulation.SnapshotPath).AddMinutes(1));
                    break;
            }
        }
        simulation.Hub.NextFault = null;
        simulation.NextCrash = null;

        await SyncSuccessfully(simulation);

        (await simulation.GlossesEverywhere()).Should().AllBeEquivalentTo(expected, "the steps were: {0}", string.Join(", ", log));
        (await simulation.Sync()).Should().Be(new SyncJobResult(new SyncResult(0, 0)));

        T RandomValue<T>() where T : struct, Enum => Enum.GetValues<T>()[random.Next(Enum.GetValues<T>().Length)];

        async Task Edit(int number)
        {
            switch (random.Next(3))
            {
                case 0:
                    await simulation.EditInLite($"lite{number}");
                    expected = expected with { LiteWord = $"lite{number}" };
                    break;
                case 1 when (await simulation.GlossesInLite()).FieldWorksWord == expected.FieldWorksWord:
                    await simulation.EditInLite(simulation.FieldWorksWord, $"corrected{number}");
                    expected = expected with { FieldWorksWord = $"corrected{number}" };
                    break;
                case 2 when simulation.GlossesInFieldWorks().FieldWorksWord == expected.FieldWorksWord:
                    simulation.EditInFieldWorks($"fieldworks{number}");
                    expected = expected with { FieldWorksWord = $"fieldworks{number}" };
                    break;
                default:
                    return;
            }
            log.Add($"{expected}");
        }
    }

    /// <summary>What tar does</summary>
    private static void RoundFileTimes(SyncSimulation simulation)
    {
        foreach (var file in Directory.GetFiles(simulation.FwDataProject.ProjectsPath, "*", SearchOption.AllDirectories))
        {
            var time = File.GetLastWriteTimeUtc(file);
            File.SetLastWriteTimeUtc(file, new DateTime(time.Ticks - time.Ticks % TimeSpan.TicksPerSecond, DateTimeKind.Utc));
        }
    }
}
