using FwHeadless.Services;
using LexCore.Sync;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;

namespace Testing.FwHeadless.Services;

/// <summary>
/// A sync that fails or stops anywhere must not cost anyone an edit: after the next syncs, everything has to be
/// as if nothing had gone wrong.
/// </summary>
public class InterruptedSyncTests(SyncSimulationTemplate template) : IClassFixture<SyncSimulationTemplate>
{
    private static readonly SyncSimulation.Glosses BothEdits = new("two", "fieldworks");

    /// <summary>
    /// FW Lite edits a word, and the sync of that goes wrong while a FieldWorks user sends an edit of another word.
    /// Then FW Lite edits its word again.
    /// </summary>
    private static async Task FailASyncAndEditAgain(SyncSimulation simulation, SendReceiveFault? fault, CrashPoint? crash = null)
    {
        await simulation.EditInLite("one");
        simulation.Hub.NextFault = fault;
        simulation.NextCrash = crash;
        simulation.Hub.BeforeNextSend = () => simulation.EditInFieldWorks("fieldworks");

        var result = await simulation.SyncUnlessKilled();

        if (fault is not null || crash is not null)
        {
            (result?.Status).Should().NotBe(SyncJobStatusEnum.Success);
            simulation.Hub.NextFault.Should().BeNull("the fault should have happened");
            simulation.NextCrash.Should().BeNull("the crash should have happened");
        }
        await simulation.EditInLite("two");
    }

    private static async Task ShouldEndUpWithBothEdits(SyncSimulation simulation)
    {
        // a second sync, because an edit that arrives during a Send/Receive is only merged by the next sync
        (await simulation.Sync()).Status.Should().Be(SyncJobStatusEnum.Success);
        (await simulation.Sync()).Status.Should().Be(SyncJobStatusEnum.Success);
        (await simulation.GlossesEverywhere()).Should().AllBeEquivalentTo(BothEdits);
        PendingMergeService.Exists(simulation.FwDataProject).Should().BeFalse();
        // nothing is left that a later sync would still send back and forth
        (await simulation.Sync()).Should().Be(new SyncJobResult(new SyncResult(0, 0)));
    }

    [Fact]
    public async Task Undisturbed()
    {
        await using var simulation = await template.StartSimulation();
        await FailASyncAndEditAgain(simulation, fault: null);
        await ShouldEndUpWithBothEdits(simulation);
    }

    public static TheoryData<SendReceiveFault, bool> SendReceiveFaults => WithAndWithoutDeletingTheRepo(Enum.GetValues<SendReceiveFault>());
    public static TheoryData<CrashPoint, bool> CrashPoints => WithAndWithoutDeletingTheRepo(Enum.GetValues<CrashPoint>());

    private static TheoryData<T, bool> WithAndWithoutDeletingTheRepo<T>(T[] faults)
    {
        var data = new TheoryData<T, bool>();
        foreach (var fault in faults)
        {
            data.Add(fault, false);
            data.Add(fault, true);
        }
        return data;
    }

    [Theory]
    [MemberData(nameof(SendReceiveFaults))]
    public async Task SendReceiveFails(SendReceiveFault fault, bool deleteRepo)
    {
        await using var simulation = await template.StartSimulation();
        await FailASyncAndEditAgain(simulation, fault);
        if (deleteRepo) simulation.DeleteRepo();
        await ShouldEndUpWithBothEdits(simulation);
    }

    [Theory]
    [MemberData(nameof(CrashPoints))]
    public async Task FwHeadlessIsKilled(CrashPoint crash, bool deleteRepo)
    {
        await using var simulation = await template.StartSimulation();
        await FailASyncAndEditAgain(simulation, fault: null, crash);
        if (deleteRepo) simulation.DeleteRepo();
        await ShouldEndUpWithBothEdits(simulation);
    }

    public static TheoryData<SendReceiveFault?, CrashPoint?> AllInterruptions
    {
        get
        {
            var data = new TheoryData<SendReceiveFault?, CrashPoint?>();
            data.Add(null, null);
            foreach (var fault in Enum.GetValues<SendReceiveFault>()) data.Add(fault, null);
            foreach (var crash in Enum.GetValues<CrashPoint>()) data.Add(null, crash);
            return data;
        }
    }

    /// <summary>
    /// If the next sync only saw that FieldWorks has the merge, and not that the last one brought it there, it would delete the word again in Lite,
    /// with the gloss that the merge left out
    /// </summary>
    [Theory]
    [MemberData(nameof(AllInterruptions))]
    public async Task AMergeOfTwoWords_IsUndoneAfterTheSync(SendReceiveFault? fault, CrashPoint? crash)
    {
        await using var simulation = await template.StartSimulation();
        var (source, into) = (simulation.LiteWord, simulation.FieldWorksWord);
        await simulation.EditInLite("one");
        await simulation.Sync();
        await simulation.InLite(async api =>
        {
            var target = await api.GetEntry(into.EntryId);
            await api.MergeEntries((await api.GetEntry(source.EntryId))!, target!, target!.Copy(), new Dictionary<Guid, Guid> { [source.SenseId] = into.SenseId });
        });
        simulation.Hub.NextFault = fault;
        simulation.NextCrash = crash;
        // The other faults don't need it, but without it there is nothing for hg to merge
        if (fault is SendReceiveFault.MergeFails) simulation.Hub.BeforeNextSend = () => simulation.EditInFieldWorks(into, SyncSimulation.InitialGloss + "!");

        if (fault is null && crash is null) await simulation.Sync();
        else (await simulation.SyncUnlessKilled())?.Status.Should().NotBe(SyncJobStatusEnum.Success);

        simulation.Hub.NextFault.Should().BeNull("the fault should have happened");
        simulation.NextCrash.Should().BeNull("the crash should have happened");
        await simulation.InLite(api => api.UndoMergeEntries(source.EntryId));

        (await simulation.Sync()).Status.Should().Be(SyncJobStatusEnum.Success);
        (await simulation.GlossesEverywhere()).Should().AllBeEquivalentTo(new SyncSimulation.Glosses("one", SyncSimulation.InitialGloss));
        // FieldWorks still settles something about the word that is new again, also when nothing went wrong
        await simulation.Sync();
        (await simulation.Sync()).Should().Be(new SyncJobResult(new SyncResult(0, 0)));
    }

    [Theory]
    [InlineData(SendReceiveFault.CrashBefore)]
    [InlineData(SendReceiveFault.PullFails)]
    [InlineData(SendReceiveFault.ValidationFails)]
    [InlineData(SendReceiveFault.CrashAfterCommit)]
    [InlineData(SendReceiveFault.MergeFails)]
    [InlineData(SendReceiveFault.PushFails)]
    [InlineData(SendReceiveFault.AnswerLost)]
    public async Task FinishingTheMergeFailsToo(SendReceiveFault fault)
    {
        await using var simulation = await template.StartSimulation();
        // Nothing is committed yet, so every fault can still happen
        await FailASyncAndEditAgain(simulation, SendReceiveFault.PullFails);
        simulation.Hub.NextFault = fault;

        (await simulation.SyncUnlessKilled())?.Status.Should().Be(SyncJobStatusEnum.SendReceiveFailed);

        simulation.Hub.NextFault.Should().BeNull("the fault should have happened");
        PendingMergeService.Exists(simulation.FwDataProject).Should().BeTrue("it must never be given up while it can't be sent");
        await ShouldEndUpWithBothEdits(simulation);
    }

    [Fact]
    public async Task AskingHgForTheMergeFails()
    {
        await using var simulation = await template.StartSimulation();
        await FailASyncAndEditAgain(simulation, SendReceiveFault.PullFails);
        simulation.Hub.NextContainsCommitFails = true;

        await simulation.Invoking(s => s.Sync()).Should().ThrowAsync<InvalidOperationException>().WithMessage("hg failed");

        PendingMergeService.Exists(simulation.FwDataProject).Should().BeTrue("the merge may be in the repository");
        await ShouldEndUpWithBothEdits(simulation);
    }

    /// <summary>The merge didn't see that edit, so its snapshot may not have it either</summary>
    [Theory]
    [InlineData(null)]
    [InlineData(SendReceiveFault.PushFails)]
    public async Task AnEditReachesTheServerDuringTheSendReceive(SendReceiveFault? fault)
    {
        await using var simulation = await template.StartSimulation();
        await simulation.EditInLite("one");
        simulation.Hub.NextFault = fault;
        simulation.Hub.BeforeNextSend = () => simulation.EditOnServer("two").GetAwaiter().GetResult();
        await simulation.Sync();

        (await simulation.Sync()).Status.Should().Be(SyncJobStatusEnum.Success);

        (await simulation.GlossesEverywhere()).Should().AllBeEquivalentTo(new SyncSimulation.Glosses("two", SyncSimulation.InitialGloss));
    }

    [Fact]
    public async Task AFailedSync_IsFinishedWithTheSameMessage()
    {
        await using var simulation = await template.StartSimulation();
        await simulation.EditInLite("one");
        simulation.Hub.NextFault = SendReceiveFault.PullFails;
        await simulation.Sync();

        await simulation.Sync();

        simulation.Hub.SendReceiveMessages.Should().HaveCount(2).And.OnlyContain(m => m == simulation.Hub.SendReceiveMessages[0])
            .And.OnlyContain(m => m.StartsWith("FieldWorks Lite sync "));
    }

    /// <summary>Some file systems keep only whole seconds, so a save right after the last write doesn't change the file's time</summary>
    [Fact]
    public async Task ASaveInTheSameSecondAsTheLastWrite_IsStillNoticed()
    {
        await using var simulation = await template.StartSimulation();
        var fwDataFile = simulation.FwDataProject.FilePath;
        // As if a Send/Receive had just written the file, at the start of the second in which it's saved again.
        // The time has to be set before the project is loaded, because liblcm doesn't save a file that was changed since.
        var lastWrite = WholeSeconds(DateTime.UtcNow.AddSeconds(15));
        File.SetLastWriteTimeUtc(fwDataFile, lastWrite);
        simulation.DuringNextMerge = async () =>
        {
            DateTime.UtcNow.Should().BeBefore(lastWrite, "the merge has to be ready to save by then");
            while (DateTime.UtcNow < lastWrite) await Task.Delay(10);
        };

        await FailASyncAndEditAgain(simulation, SendReceiveFault.PullFails);
        File.SetLastWriteTimeUtc(fwDataFile, WholeSeconds(File.GetLastWriteTimeUtc(fwDataFile)));

        await ShouldEndUpWithBothEdits(simulation);
    }

    private static DateTime WholeSeconds(DateTime time) => new(time.Ticks - time.Ticks % TimeSpan.TicksPerSecond, time.Kind);

    [Fact]
    public async Task AMergeThatWasNeverSaved_IsNotMistakenForWhatElseIsUncommitted()
    {
        await using var simulation = await template.StartSimulation();
        // An earlier sync can leave something in FwData that wasn't counted as a change, and so wasn't sent
        await File.WriteAllTextAsync(simulation.FwDataProject.FilePath, (await File.ReadAllTextAsync(simulation.FwDataProject.FilePath))
            .Replace("""<DoNotUseForParsing val="False" />""", """<DoNotUseForParsing val="True" />"""));
        await simulation.EditInLite("one");
        simulation.NextCrash = CrashPoint.BeforeSavingFwData;
        (await simulation.SyncUnlessKilled()).Should().BeNull();

        (await simulation.Sync()).Status.Should().Be(SyncJobStatusEnum.Success);

        (await simulation.GlossesEverywhere()).Should().AllBeEquivalentTo(new SyncSimulation.Glosses("one", SyncSimulation.InitialGloss));
    }

    /// <summary>
    /// Random edits, faults and repairs. FW Lite and FieldWorks each edit their own word, so the last edit of each has to win.
    /// </summary>
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    [InlineData(7)]
    [InlineData(8)]
    public async Task RandomSequence(int seed)
    {
        var random = new Random(seed);
        await using var simulation = await template.StartSimulation();
        var expected = new SyncSimulation.Glosses(SyncSimulation.InitialGloss, SyncSimulation.InitialGloss);
        var log = new List<string>();
        for (var i = 0; i < 12; i++)
        {
            var edit = $"lite{i}";
            switch (random.Next(8))
            {
                case 0 or 1:
                    await simulation.EditInLite(edit);
                    expected = expected with { LiteWord = edit };
                    log.Add(edit);
                    break;
                case 7:
                    var onServer = random.Next(2) == 0;
                    log.Add($"{edit} {(onServer ? "on server " : "")}when merging");
                    simulation.DuringNextMerge = async () =>
                    {
                        await (onServer ? simulation.EditOnServer(edit) : simulation.EditInLite(edit));
                        expected = expected with { LiteWord = edit };
                        log.Add($"({edit})");
                    };
                    break;
                case 2:
                    simulation.EditInFieldWorks($"fieldworks{i}");
                    expected = expected with { FieldWorksWord = $"fieldworks{i}" };
                    log.Add($"fieldworks{i}");
                    break;
                case 3:
                    if (Directory.Exists(simulation.FwDataProject.ProjectFolder)) simulation.DeleteRepo();
                    log.Add("delete repo");
                    break;
                default:
                    simulation.Hub.NextFault = random.Next(3) > 0 ? RandomValue<SendReceiveFault>(random) : null;
                    simulation.NextCrash = random.Next(3) == 0 ? RandomValue<CrashPoint>(random) : null;
                    log.Add($"sync with {simulation.Hub.NextFault}, {simulation.NextCrash}");
                    await simulation.SyncUnlessKilled();
                    break;
            }
        }
        simulation.Hub.NextFault = null;
        simulation.NextCrash = null;
        simulation.DuringNextMerge = null;

        (await simulation.Sync()).Status.Should().Be(SyncJobStatusEnum.Success);
        (await simulation.Sync()).Status.Should().Be(SyncJobStatusEnum.Success);

        (await simulation.GlossesEverywhere()).Should().AllBeEquivalentTo(expected, "the steps were: {0}", string.Join(", ", log));
    }

    private static T RandomValue<T>(Random random) where T : struct, Enum
    {
        var values = Enum.GetValues<T>();
        return values[random.Next(values.Length)];
    }

    [Fact]
    public async Task RegeneratingTheSnapshot_IsRefusedWhileAMergeIsPending()
    {
        await using var simulation = await template.StartSimulation();
        await FailASyncAndEditAgain(simulation, SendReceiveFault.PushFails);

        var result = await simulation.RegenerateSnapshot();

        result.Result.Should().BeOfType<ProblemHttpResult>().Which.StatusCode.Should().Be(StatusCodes.Status409Conflict);
        await ShouldEndUpWithBothEdits(simulation);
    }

    [Fact]
    public async Task RegeneratingTheSnapshot_CanDiscardThePendingMerge()
    {
        await using var simulation = await template.StartSimulation();
        await FailASyncAndEditAgain(simulation, SendReceiveFault.PushFails);

        var result = await simulation.RegenerateSnapshot(discardPendingMerge: true);

        result.Result.Should().BeOfType<Ok>();
        (await simulation.GlossesInSnapshot()).LiteWord.Should().Be("one");
        // the next sync still has to send what FwData has of it, but doesn't finish it
        await ShouldEndUpWithBothEdits(simulation);
        Directory.GetDirectories(simulation.FwDataProject.ProjectsPath, "pending_merge_outdated_*").Should().ContainSingle();
    }

    /// <summary>A sync that stopped after the merge's snapshot became the project's leaves only the record, which means nothing any more</summary>
    [Fact]
    public async Task RegeneratingTheSnapshot_WorksAfterAStopAtTheEndOfAMerge()
    {
        await using var simulation = await template.StartSimulation();
        await FailASyncAndEditAgain(simulation, fault: null, CrashPoint.AfterReplacingTheSnapshot);

        var result = await simulation.RegenerateSnapshot(discardPendingMerge: true);

        result.Result.Should().BeOfType<Ok>();
        PendingMergeService.Exists(simulation.FwDataProject).Should().BeFalse();
        (await simulation.Sync()).Status.Should().Be(SyncJobStatusEnum.Success);
    }

    [Fact]
    public async Task RegeneratingTheSnapshot_KeepsSyncsOutUntilItIsDone()
    {
        await using var simulation = await template.StartSimulation();
        await FailASyncAndEditAgain(simulation, fault: null, CrashPoint.BeforeSavingFwData);
        QueueJobResult? whileRegenerating = null;
        simulation.BeforeRemovingPendingMerge = () => whileRegenerating = simulation.SyncHostedService.QueueJob(simulation.ProjectId);

        await simulation.RegenerateSnapshot(discardPendingMerge: true);

        whileRegenerating.Should().Be(QueueJobResult.SyncAlreadyRunning);
        simulation.SyncHostedService.QueueJob(simulation.ProjectId).Should().Be(QueueJobResult.Queued);
    }

    /// <summary>An admin may need it because the merge can't be sent. The merge has to survive it, for the next full sync.</summary>
    [Theory]
    [MemberData(nameof(PendingMergesForHarmonySync))]
    public async Task HarmonySync_WorksAndKeepsThePendingMerge(SendReceiveFault? fault, CrashPoint? crash, bool deleteRepo)
    {
        await using var simulation = await template.StartSimulation();
        await FailASyncAndEditAgain(simulation, fault, crash);
        if (deleteRepo) simulation.DeleteRepo();
        simulation.Hub.NextFault = SendReceiveFault.PullFails;
        // Once FieldWorks has the merge, nothing is left that the Harmony sync would have to wait with
        simulation.Hub.CannotRecover = crash != CrashPoint.BeforeUpload;

        (await simulation.Sync(onlyHarmony: true)).Status.Should().Be(SyncJobStatusEnum.SuccessHarmonyOnly);

        PendingMergeService.Exists(simulation.FwDataProject).Should().BeTrue();
        simulation.Hub.NextFault = null;
        simulation.Hub.CannotRecover = false;
        await ShouldEndUpWithBothEdits(simulation);
    }

    public static TheoryData<SendReceiveFault?, CrashPoint?, bool> PendingMergesForHarmonySync => new()
    {
        { SendReceiveFault.PullFails, null, false },
        { SendReceiveFault.PushFails, null, false },
        { SendReceiveFault.PushFails, null, true },
        { SendReceiveFault.AnswerLost, null, true },
        { SendReceiveFault.ValidationFails, null, false },
        { null, CrashPoint.BeforeSavingFwData, false },
        { null, CrashPoint.BeforeSavingFwData, true },
        { null, CrashPoint.WhileReplacingFwData, false },
        { null, CrashPoint.AfterSendReceive, true },
        { null, CrashPoint.BeforeUpload, false },
        { null, CrashPoint.AfterUpload, true },
    };

    /// <summary>
    /// FwData doesn't have the merge any more, so whatever is committed next isn't the merge. If it got the merge's id, the merge would seem
    /// to have reached FieldWorks, and the next one would undo FW Lite's edits.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AFileThatIsUncommittedAfterAClone_IsNotMistakenForTheMerge(bool clonedByAHarmonySync)
    {
        await using var simulation = await template.StartSimulation();
        await FailASyncAndEditAgain(simulation, SendReceiveFault.PullFails);
        simulation.DeleteRepo();
        if (clonedByAHarmonySync)
        {
            (await simulation.Sync(onlyHarmony: true)).Status.Should().Be(SyncJobStatusEnum.SuccessHarmonyOnly);
        }
        else
        {
            simulation.Hub.NextContainsCommitFails = true;
            await simulation.Invoking(s => s.Sync()).Should().ThrowAsync<InvalidOperationException>().WithMessage("hg failed");
        }
        simulation.Hub.HasOtherUncommittedFile = true;

        await ShouldEndUpWithBothEdits(simulation);
    }

    /// <summary>The clone is then the same file as before the merge, but the merge was sent, and somebody undid it on purpose</summary>
    [Fact]
    public async Task AMergeThatWasUndoneInFieldWorks_IsNotDoneAgainAfterAClone()
    {
        await using var simulation = await template.StartSimulation();
        var beforeMerge = await File.ReadAllTextAsync(simulation.FwDataProject.FilePath);
        await simulation.EditInLite("one");
        simulation.Hub.NextFault = SendReceiveFault.AnswerLost;
        (await simulation.Sync()).Status.Should().Be(SyncJobStatusEnum.SendReceiveFailed);
        simulation.GlossesInFieldWorks().LiteWord.Should().Be("one");
        simulation.Hub.EditInFieldWorks(_ => beforeMerge);
        simulation.DeleteRepo();
        (await simulation.Sync(onlyHarmony: true)).Status.Should().Be(SyncJobStatusEnum.SuccessHarmonyOnly);

        (await simulation.Sync()).Status.Should().Be(SyncJobStatusEnum.Success);

        (await simulation.GlossesEverywhere()).Should().AllBeEquivalentTo(new SyncSimulation.Glosses(SyncSimulation.InitialGloss, SyncSimulation.InitialGloss));
    }

    /// <inheritdoc cref="AFileThatIsUncommittedAfterAClone_IsNotMistakenForTheMerge"/>
    [Fact]
    public async Task AFileThatIsUncommittedAfterAStopRightAfterAClone_IsNotMistakenForTheMerge()
    {
        await using var simulation = await template.StartSimulation();
        await FailASyncAndEditAgain(simulation, SendReceiveFault.PullFails);
        simulation.DeleteRepo();
        simulation.Hub.KillAfterNextClone = true;
        (await simulation.SyncUnlessKilled()).Should().BeNull();
        // A killed process doesn't clean up after the clone
        simulation.Hub.CheckOut(simulation.FwDataProject);
        simulation.Hub.HasOtherUncommittedFile = true;

        await ShouldEndUpWithBothEdits(simulation);
    }

    /// <inheritdoc cref="AFileThatIsUncommittedAfterAClone_IsNotMistakenForTheMerge"/>
    [Fact]
    public async Task AFileThatIsUncommittedAfterChorusUndidTheMerge_IsNotMistakenForTheMerge()
    {
        await using var simulation = await template.StartSimulation();
        await FailASyncAndEditAgain(simulation, SendReceiveFault.ValidationFails);
        // Send/Receive rebuilds the file, and doesn't format it like liblcm
        await File.AppendAllTextAsync(simulation.FwDataProject.FilePath, "\n");
        simulation.Hub.HasOtherUncommittedFile = true;

        await ShouldEndUpWithBothEdits(simulation);
    }

    /// <summary>The recovery rebuilds the project file from the last commit, which doesn't have the merge</summary>
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("<languageproject")]
    public async Task AFileThatIsUncommittedAfterTheProjectFileWasLost_IsNotMistakenForTheMerge(string? leftOfTheFile)
    {
        await using var simulation = await template.StartSimulation();
        await FailASyncAndEditAgain(simulation, SendReceiveFault.PullFails);
        if (leftOfTheFile is null) File.Delete(simulation.FwDataProject.FilePath);
        else await File.WriteAllTextAsync(simulation.FwDataProject.FilePath, leftOfTheFile);
        simulation.Hub.HasOtherUncommittedFile = true;

        await ShouldEndUpWithBothEdits(simulation);
    }

    /// <summary>A Send/Receive of the merge was killed while it wrote the project file</summary>
    [Fact]
    public async Task HarmonySync_RepairsTheProjectFile_AndKeepsThePendingMerge()
    {
        await using var simulation = await template.StartSimulation();
        await FailASyncAndEditAgain(simulation, SendReceiveFault.PushFails);
        await File.WriteAllTextAsync(simulation.FwDataProject.FilePath, "<languageproject");

        (await simulation.Sync(onlyHarmony: true)).Status.Should().Be(SyncJobStatusEnum.SuccessHarmonyOnly);

        PendingMergeService.Exists(simulation.FwDataProject).Should().BeTrue();
        await ShouldEndUpWithBothEdits(simulation);
    }

    /// <summary>
    /// hg has the merge, but in another head, because it was sent back to the server's newest commit. If that one changed no words, for example only pictures,
    /// the project file is the same as before the merge, although the next Send/Receive brings the merge back.
    /// </summary>
    [Fact]
    public async Task AMergeInAnotherHead_IsFinishedAlthoughTheProjectFileIsAsBefore()
    {
        await using var simulation = await template.StartSimulation();
        var beforeMerge = await File.ReadAllTextAsync(simulation.FwDataProject.FilePath);
        await simulation.EditInLite("one");
        simulation.Hub.NextFault = SendReceiveFault.PushFails;
        (await simulation.Sync()).Status.Should().Be(SyncJobStatusEnum.SendReceiveFailed);
        simulation.Hub.EditInFieldWorks(fwdata => fwdata);
        simulation.Hub.SwitchToServerHead(simulation.FwDataProject, beforeMerge);
        await simulation.EditInLite("two");
        simulation.EditInFieldWorks("fieldworks");

        await ShouldEndUpWithBothEdits(simulation);
    }

    [Fact]
    public async Task RegeneratingTheSnapshot_IsRefusedWhileASyncIsQueued()
    {
        await using var simulation = await template.StartSimulation();

        var result = await simulation.RegenerateSnapshot(whileSyncing: true);

        result.Result.Should().BeOfType<ProblemHttpResult>().Which.StatusCode.Should().Be(StatusCodes.Status409Conflict);
    }

    /// <summary>Before pending merges, each retry wrote FieldWorks' changes into the CRDT once more, and over what FW Lite had changed since</summary>
    [Theory]
    [MemberData(nameof(CrashPoints))]
    public async Task ManyRetries_StoreAChangeOnce_AndKeepWhatLiteMadeOfItMeanwhile(CrashPoint crash, bool deleteRepo)
    {
        await using var simulation = await template.StartSimulation();
        var before = (await simulation.CommitsInLexbox()).Length;
        await simulation.EditInLite("one");
        simulation.EditInFieldWorks("fieldworks");
        for (var i = 0; i < 3; i++)
        {
            simulation.NextCrash = crash;
            await simulation.SyncUnlessKilled();
            if (i == 0) simulation.NextCrash.Should().BeNull("the crash should have happened");
            if (deleteRepo && Directory.Exists(simulation.FwDataProject.ProjectFolder)) simulation.DeleteRepo();
        }
        simulation.NextCrash = null;
        var hasFieldWorksEdit = (await simulation.GlossesInLite()).FieldWorksWord == "fieldworks";
        await simulation.EditInLite("two");
        if (hasFieldWorksEdit) await simulation.EditInLite(simulation.FieldWorksWord, "corrected in lite");

        await simulation.Sync();
        (await simulation.Sync()).Status.Should().Be(SyncJobStatusEnum.Success);

        (await simulation.GlossesEverywhere()).Should().AllBeEquivalentTo(new SyncSimulation.Glosses("two", hasFieldWorksEdit ? "corrected in lite" : "fieldworks"));
        var commits = await simulation.CommitsInLexbox();
        commits.Count(c => c.Metadata.AuthorName == LcmCrdt.Utils.CommitHelpers.FieldWorksAuthorName && c.ClientId == LcmCrdt.Utils.CommitHelpers.FieldWorksClientId)
            .Should().Be(SyncSimulation.CommitsPerEdit);
        commits.Should().HaveCount(before + SyncSimulation.CommitsPerEdit * (hasFieldWorksEdit ? 4 : 3));
        (await simulation.CommitsOnServer()).Select(c => c.Id).Should().BeEquivalentTo(commits.Select(c => c.Id));
    }

    /// <summary>The first sync has no fork</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ManyRetriesOfTheFirstSync_StoreEverythingOnce(bool fieldWorksEditsMeanwhile)
    {
        await using var undisturbed = await template.StartBeforeTheFirstSync();
        (await undisturbed.Sync()).Status.Should().Be(SyncJobStatusEnum.Success);
        await using var simulation = await template.StartBeforeTheFirstSync();
        for (var i = 0; i < 3; i++)
        {
            simulation.KillAfterImport = true;
            (await simulation.SyncUnlessKilled()).Should().BeNull();
            (await simulation.CommitsInLexbox()).Should().BeEmpty();
        }
        if (fieldWorksEditsMeanwhile) simulation.EditInFieldWorks("fieldworks");

        (await simulation.Sync()).Status.Should().Be(SyncJobStatusEnum.Success);

        (await simulation.CommitsInLexbox()).Should().HaveCount((await undisturbed.CommitsInLexbox()).Length);
        await simulation.EditInLite("two");
        (await simulation.Sync()).Status.Should().Be(SyncJobStatusEnum.Success);
        (await simulation.GlossesEverywhere()).Should().AllBeEquivalentTo(
            new SyncSimulation.Glosses("two", fieldWorksEditsMeanwhile ? "fieldworks" : SyncSimulation.InitialGloss));
    }

    /// <summary>
    /// An admin's Harmony sync gives everyone what a stopped first sync has. A known limit: a second one gets what they make of it,
    /// and then the first snapshot has that, although FieldWorks doesn't. Nothing else syncs Harmony before there is a snapshot.
    /// </summary>
    [Theory]
    [InlineData(1, "one")]
    [InlineData(2, SyncSimulation.InitialGloss)]
    public async Task AnEditBetweenAStoppedFirstSyncAndTheNext(int harmonySyncs, string expected)
    {
        await using var simulation = await template.StartBeforeTheFirstSync();
        simulation.KillAfterImport = true;
        (await simulation.SyncUnlessKilled()).Should().BeNull();
        (await simulation.Sync(onlyHarmony: true)).Status.Should().Be(SyncJobStatusEnum.SuccessHarmonyOnly);
        await simulation.EditInLite("one");
        if (harmonySyncs > 1) await simulation.Sync(onlyHarmony: true);

        (await simulation.Sync()).Status.Should().Be(SyncJobStatusEnum.Success);
        (await simulation.Sync()).Status.Should().Be(SyncJobStatusEnum.Success);

        (await simulation.GlossesEverywhere()).Should().AllBeEquivalentTo(new SyncSimulation.Glosses(expected, SyncSimulation.InitialGloss));
    }
}
