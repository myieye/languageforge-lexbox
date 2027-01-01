using FwDataMiniLcmBridge;
using FwDataMiniLcmBridge.Api;
using FwHeadless.Services;
using FwLiteProjectSync;
using LexCore.Sync;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Moq;
using SIL.Lexicon;
using static Testing.FwHeadless.Services.SyncStep;

namespace Testing.FwHeadless.Services;

[Collection(LiblcmCollection.Name)]
public class SyncWorkerTests
{
    [Fact]
    public async Task ExecuteSync_ForgetsThePersonalSettingsOfThisServer()
    {
        using var h = new SyncWorkerTestHarness();
        // Another font in FieldWorks wouldn't reach FwLite otherwise
        var file = LexiconSettingsFileHelper.GetUserLexiconSettingsPath(h.FwDataProject.ProjectFolder);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        await File.WriteAllTextAsync(file, "<LexiconUserSettings />");

        await h.RunAsync(new SyncResult(CrdtChanges: 1, FwdataChanges: 1));

        File.Exists(file).Should().BeFalse();
    }

    [Fact]
    public async Task ExecuteSync_UnreadableFwData_TellsWhyAndMergesNothing()
    {
        using var h = new SyncWorkerTestHarness();
        h.LoadError = new Exception("""Project contains a corrupted record: <rt class="LexEntry" guid="b3c1"><Custom name="Deleted" /></rt>""", new Exception("Fieldname 'Deleted' does not exist"));

        var result = await h.RunAsync(new SyncResult(CrdtChanges: 1, FwdataChanges: 1));

        result.Status.Should().Be(SyncJobStatusEnum.ProjectIncompatible);
        result.Error.Should().Contain("LexEntry b3c1").And.Contain("'Deleted' does not exist").And.Contain("sync again");
        h.Steps.Should().NotContain([Sync, Import, PostSendReceive, RegenerateSnapshot]);
    }

    [Fact]
    public async Task SyncHarmonyRoute_SucceedsWhenRequestScopeAlreadyHasProjectContext()
    {
        using var h = new SyncWorkerTestHarness();

        // Regression: the route used to run the worker in the request scope that the
        // ProjectContextFromIdService middleware had already set the project on, so the worker's
        // second SetupProjectContext threw "Can't setup project context for crdt ...".
        var result = await h.RunHarmonyRouteWithPrePopulatedContextAsync();

        result.Result.Should().BeOfType<Ok>();
        h.Steps.Should().Contain(HarmonySync);
    }

    [Fact]
    public async Task SyncHarmonyRoute_ProjectBlocked_Returns423()
    {
        using var h = new SyncWorkerTestHarness();
        h.SetSyncBlockedInfo(new SyncBlockedInfo { IsBlocked = true, Reason = "maintenance" });

        var result = await h.RunHarmonyRouteWithPrePopulatedContextAsync();

        var problem = result.Result.Should().BeOfType<ProblemHttpResult>().Subject;
        problem.StatusCode.Should().Be(StatusCodes.Status423Locked);
        problem.ProblemDetails.Detail.Should().Contain("maintenance");
        h.Steps.Should().NotContain(HarmonySync);
    }

    [Fact]
    public async Task SyncHarmonyRoute_MergeQueued_Returns409()
    {
        using var h = new SyncWorkerTestHarness();
        h.SyncHostedService.QueueJob(h.ProjectId).Should().Be(QueueJobResult.Queued);

        var result = await h.RunHarmonyRouteWithPrePopulatedContextAsync();

        result.Result.Should().BeOfType<ProblemHttpResult>().Which.StatusCode.Should().Be(StatusCodes.Status409Conflict);
        h.Steps.Should().BeEmpty();
    }

    [Fact]
    public async Task SyncHarmonyRoute_KeepsSyncsOutUntilItIsDone()
    {
        using var h = new SyncWorkerTestHarness();
        QueueJobResult? whileSyncing = null;
        h.SyncJobStatusMock.Setup(s => s.StartSyncing(h.ProjectId))
            .Callback(() => whileSyncing = h.SyncHostedService.QueueJob(h.ProjectId));

        await h.RunHarmonyRouteWithPrePopulatedContextAsync();

        whileSyncing.Should().Be(QueueJobResult.SyncAlreadyRunning);
        h.SyncHostedService.QueueJob(h.ProjectId).Should().Be(QueueJobResult.Queued);
    }

    [Fact]
    public async Task ExecuteSync_BridgeStopsWithoutReportingAnError_IsAFailure()
    {
        const string output = "Sync failure: pulled a higher model '7500002.7000099' than LF asked for '7500002.7000072': Sync stopped before local commit.";
        using var h = new SyncWorkerTestHarness();
        h.SetSendReceiveResults(
            new SendReceiveHelpers.LfMergeBridgeResult("success"),
            new SendReceiveHelpers.LfMergeBridgeResult(output, new SIL.Progress.NullProgress()));

        var result = await h.RunAsync(new SyncResult(CrdtChanges: 0, FwdataChanges: 1));

        result.Status.Should().Be(SyncJobStatusEnum.SendReceiveFailed);
        h.Steps.Should().NotContain(FinishPendingMerge);
    }

    /// <summary>For example when Chorus can't reach proxycheck.palaso.org, which it asks before each Send/Receive</summary>
    [Theory]
    [InlineData("Sync success: No changes from others", true, true)]
    [InlineData("Sync success: No changes from others", false, false)]
    [InlineData("Sync failure: could not push", true, false)]
    public void SendReceiveWithALoggedError_OnlySucceedsIfEverythingWasSent(string output, bool sent, bool success)
    {
        var progress = new SIL.Progress.StringBuilderProgress();
        progress.WriteException(new Exception("Name or service not known"));
        if (sent) progress.WriteMessage("Sending changes to {0}", "LexBox");

        new SendReceiveHelpers.LfMergeBridgeResult(output, progress).Success.Should().Be(success);
    }

    [Fact]
    public async Task ExecuteSync_SuccessWithCrdtAndFwChanges_FinishesPendingMergeAfterSendReceive()
    {
        using var h = new SyncWorkerTestHarness();
        var syncResult = new SyncResult(CrdtChanges: 5, FwdataChanges: 3);

        var result = await h.RunAsync(syncResult);

        result.Status.Should().Be(SyncJobStatusEnum.Success);
        h.Steps.Should().Equal(
            TestAuth,
            CheckBlocked,
            PreSendReceive,
            MediaSyncFwData,
            MediaSyncCrdt,
            GetSnapshot,
            Sync,
            StartPendingMerge,
            PostSendReceive,
            MarkSent,
            HarmonySync,
            HarmonySync,
            FinishPendingMerge);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ExecuteSync_RecoversAnInterruptedSendReceive_BeforeItLooksForChanges(bool onlyHarmony)
    {
        using var h = new SyncWorkerTestHarness();
        List<string> calls = [];
        h.SendReceiveMock.Setup(s => s.RecoverInterruptedSendReceive(It.IsAny<FwDataProject>())).Callback(() => calls.Add("recover")).Returns(Task.CompletedTask);
        h.SendReceiveMock.Setup(s => s.PendingCommitCountBothWays(It.IsAny<FwDataProject>(), h.ProjectCode)).Callback(() => calls.Add("count")).ReturnsAsync(0);

        await h.RunAsync(new SyncResult(CrdtChanges: 0, FwdataChanges: 0), onlyHarmony: onlyHarmony);

        calls.Should().Equal("recover", "count");
    }

    [Fact]
    public async Task ExecuteSync_DifferentWritingSystemCodes_TellsWhyAndSendsNothing()
    {
        using var h = new SyncWorkerTestHarness();
        h.SyncException = new WritingSystemCodeException("pt-br", "pt-BR");

        var result = await h.RunAsync(new SyncResult(CrdtChanges: 1, FwdataChanges: 1));

        result.Status.Should().Be(SyncJobStatusEnum.ProjectIncompatible);
        result.Error.Should().Contain("'pt-br'").And.Contain("'pt-BR'");
        h.Steps.Should().NotContain([StartPendingMerge, PostSendReceive, RegenerateSnapshot, MarkSent]);
    }

    [Fact]
    public async Task ExecuteSync_MissingWritingSystem_TellsWhichAndSendsNothing()
    {
        using var h = new SyncWorkerTestHarness();
        h.SyncException = new MissingWritingSystemException("es-x-new");

        var result = await h.RunAsync(new SyncResult(CrdtChanges: 1, FwdataChanges: 1));

        result.Status.Should().Be(SyncJobStatusEnum.ProjectIncompatible);
        result.Error.Should().Contain("'es-x-new'");
        h.Steps.Should().NotContain([StartPendingMerge, PostSendReceive, RegenerateSnapshot, MarkSent]);
    }

    [Fact]
    public async Task ExecuteSync_CrdtChangesNoFwChanges_FinishesMergeWithoutPostSendReceive()
    {
        using var h = new SyncWorkerTestHarness();
        var syncResult = new SyncResult(CrdtChanges: 5, FwdataChanges: 0);

        var result = await h.RunAsync(syncResult);

        result.Status.Should().Be(SyncJobStatusEnum.Success);
        h.Steps.Should().Equal(
            TestAuth,
            CheckBlocked,
            PreSendReceive,
            MediaSyncFwData,
            MediaSyncCrdt,
            GetSnapshot,
            Sync,
            StartPendingMerge,
            MarkSent,
            HarmonySync,
            HarmonySync,
            FinishPendingMerge);
    }

    [Fact]
    public async Task ExecuteSync_NoChanges_TakesNewSnapshotAnyway()
    {
        using var h = new SyncWorkerTestHarness();
        var syncResult = new SyncResult(CrdtChanges: 0, FwdataChanges: 0);

        var result = await h.RunAsync(syncResult);

        result.Status.Should().Be(SyncJobStatusEnum.Success);
        h.Steps.Should().Equal(
            TestAuth,
            CheckBlocked,
            PreSendReceive,
            MediaSyncFwData,
            MediaSyncCrdt,
            GetSnapshot,
            Sync,
            StartPendingMerge,
            MarkSent,
            HarmonySync,
            HarmonySync,
            FinishPendingMerge);
    }

    [Fact]
    public async Task ExecuteSync_FwChanges_ClosesTheProjectBeforeTheSecondSendReceive()
    {
        using var h = new SyncWorkerTestHarness();

        var result = await h.RunAsync(new SyncResult(CrdtChanges: 0, FwdataChanges: 3));

        result.Status.Should().Be(SyncJobStatusEnum.Success);
        // Only closing waits until liblcm has written the file that Send/Receive reads
        h.ClosedAtPostSendReceive.Should().Equal(true);
    }

    [Theory]
    [InlineData(3, true, Sync)]
    // the changes the merge counts aren't all it writes
    [InlineData(0, true, Sync)]
    [InlineData(0, false, Import)]
    public async Task ExecuteSync_SavingFwDataFails_StopsAndKeepsTheOldSnapshot(int fwdataChanges, bool snapshotExists, object mergeStep)
    {
        using var h = new SyncWorkerTestHarness { SaveError = "disk full" };

        var act = () => h.RunAsync(new SyncResult(CrdtChanges: 5, FwdataChanges: fwdataChanges), snapshotExists: snapshotExists);

        (await act.Should().ThrowAsync<FwDataSaveException>()).WithMessage("*disk full*");
        // a started merge is only recognised as never saved by the next sync
        SyncStep[] pendingSteps = snapshotExists ? [StartPendingMerge] : [];
        h.Steps.Should().Equal([
            TestAuth,
            CheckBlocked,
            PreSendReceive,
            MediaSyncFwData,
            MediaSyncCrdt,
            GetSnapshot,
            (SyncStep)mergeStep,
            .. pendingSteps]);
    }

    [Theory]
    [InlineData("Some error occurred", false, SyncJobStatusEnum.SendReceiveFailed)]
    [InlineData("Rolling back... validation failed", true, SyncJobStatusEnum.SyncBlocked)]
    public async Task ExecuteSync_PostSendReceiveFailure_ReturnsExpectedStatus(string output, bool rollback, SyncJobStatusEnum expectedStatus)
    {
        using var h = new SyncWorkerTestHarness();
        h.SetSendReceiveResults(
            new SendReceiveHelpers.LfMergeBridgeResult("success"),
            new SendReceiveHelpers.LfMergeBridgeResult(output, ProgressHelper.CreateErrorProgress()));

        var syncResult = new SyncResult(CrdtChanges: 5, FwdataChanges: 3);
        var result = await h.RunAsync(syncResult);

        result.Status.Should().Be(expectedStatus);
        if (rollback)
        {
            result.Error.Should().Contain("rollback");
            h.MetadataServiceMock.Verify(
                s => s.BlockFromSyncAsync(h.ProjectId, It.Is<string>(msg => msg.Contains("Rollback"))),
                Times.Once);
        }
        else
        {
            h.MetadataServiceMock.Verify(
                s => s.BlockFromSyncAsync(It.IsAny<Guid>(), It.IsAny<string>()),
                Times.Never);
        }
        h.Steps.Should().Equal(
            TestAuth,
            CheckBlocked,
            PreSendReceive,
            MediaSyncFwData,
            MediaSyncCrdt,
            GetSnapshot,
            Sync,
            StartPendingMerge,
            PostSendReceive);
    }

    [Theory]
    [InlineData(false, SyncJobStatusEnum.SendReceiveFailed)]
    [InlineData(true, SyncJobStatusEnum.Success)]
    public async Task ExecuteSync_PostSendReceiveHttp500_RetriesOneTime(bool retrySucceeds, SyncJobStatusEnum expectedStatus)
    {
        using var h = new SyncWorkerTestHarness();
        const string error500 = SendReceiveHelpers.LfMergeBridgeResult.Http500Indicator;
        h.SetSendReceiveResults(
            // First S/R succeeds
            new SendReceiveHelpers.LfMergeBridgeResult("success"),
            // Second S/R gets HTTP 500
            new SendReceiveHelpers.LfMergeBridgeResult(error500, ProgressHelper.CreateErrorProgress()),
            // "Third" S/R (first and only retry of second S/R) succeeds in one test, gets HTTP 500 in the other test
            retrySucceeds
                ? new SendReceiveHelpers.LfMergeBridgeResult("success")
                : new SendReceiveHelpers.LfMergeBridgeResult(error500, ProgressHelper.CreateErrorProgress()));

        var syncResult = new SyncResult(CrdtChanges: 5, FwdataChanges: 3);
        var result = await h.RunAsync(syncResult);

        result.Status.Should().Be(expectedStatus);
        var messages = h.SendReceiveMock.Invocations.Where(i => i.Method.Name == nameof(ISendReceiveService.SendReceive)).Select(i => i.Arguments[2]).ToArray();
        messages.Should().HaveCount(3);
        messages[1].Should().BeOfType<string>().Which.Should().StartWith("FieldWorks Lite sync ");
        messages[2].Should().Be(messages[1], "the first try may not have committed anything");
        var expectedSteps = new List<SyncStep>([
            TestAuth,
            CheckBlocked,
            PreSendReceive,
            MediaSyncFwData,
            MediaSyncCrdt,
            GetSnapshot,
            Sync,
            StartPendingMerge,
            PostSendReceive,
            PostSendReceive
        ]);
        if (retrySucceeds)
        {
            expectedSteps.AddRange([MarkSent, HarmonySync, HarmonySync, FinishPendingMerge]);
        }
        h.Steps.Should().Equal(expectedSteps);
    }

    [Theory]
    [InlineData("Rolling back... validation error", true, SyncJobStatusEnum.SyncBlocked)]
    [InlineData("network error", false, SyncJobStatusEnum.SendReceiveFailed)]
    public async Task ExecuteSync_PreSendReceiveFailure_ReturnsExpectedStatus(string output, bool rollback, SyncJobStatusEnum expectedStatus)
    {
        using var h = new SyncWorkerTestHarness();
        h.SetPendingCommitCount(1);
        h.SetSendReceiveResults(new SendReceiveHelpers.LfMergeBridgeResult(output, ProgressHelper.CreateErrorProgress()));

        var syncResult = new SyncResult(CrdtChanges: 0, FwdataChanges: 0);
        var result = await h.RunAsync(syncResult);

        result.Status.Should().Be(expectedStatus);
        if (rollback)
        {
            result.Error.Should().Contain("rollback");
            h.MetadataServiceMock.Verify(
                s => s.BlockFromSyncAsync(h.ProjectId, It.Is<string>(msg => msg.Contains("Rollback"))),
                Times.Once);
        }
        else
        {
            h.MetadataServiceMock.Verify(
                s => s.BlockFromSyncAsync(It.IsAny<Guid>(), It.IsAny<string>()),
                Times.Never);
        }
        h.Steps.Should().Equal(
            TestAuth,
            CheckBlocked,
            PreSendReceive);
    }

    [Fact]
    public async Task ExecuteSync_CloneFailure_DeletesProjectFolder()
    {
        using var h = new SyncWorkerTestHarness();
        h.SetCloneResult(new SendReceiveHelpers.LfMergeBridgeResult("clone error", ProgressHelper.CreateErrorProgress()));

        // Create a sibling project folder to verify it's not affected
        var siblingProject = h.Config.GetFwDataProject("other-project", Guid.NewGuid());
        Directory.CreateDirectory(siblingProject.ProjectsPath);
        h.EnsureFwDataFileExists(siblingProject);

        var result = await h.RunAsync(
            new SyncResult(CrdtChanges: 0, FwdataChanges: 0),
            createFwDataFileBeforeSync: false);

        result.Status.Should().Be(SyncJobStatusEnum.SendReceiveFailed);
        Directory.Exists(h.ProjectFolder).Should().BeFalse("project folder should be cleaned up after failed clone");
        File.Exists(siblingProject.FilePath).Should().BeTrue("other projects should not be affected");
        h.Steps.Should().Equal(
            TestAuth,
            CheckBlocked,
            Clone);
    }

    [Fact]
    public async Task ExecuteSync_ProjectBlocked_AfterAuth_DoesNoWrites()
    {
        using var h = new SyncWorkerTestHarness();
        h.SetSyncBlockedInfo(new SyncBlockedInfo { IsBlocked = true, Reason = "maintenance" });
        Directory.Exists(h.ProjectFolder).Should().BeFalse();

        var result = await h.RunAsync(new SyncResult(CrdtChanges: 0, FwdataChanges: 0), setupFwDataProject: false);

        result.Status.Should().Be(SyncJobStatusEnum.SyncBlocked);
        result.Error.Should().Contain("blocked");
        h.Steps.Should().Equal(
            TestAuth,
            CheckBlocked);
        Directory.Exists(h.ProjectFolder).Should().BeFalse();
    }

    [Fact]
    public async Task ExecuteSync_ProjectNotFound_ReturnsProjectNotFound()
    {
        using var h = new SyncWorkerTestHarness();
        h.SetProjectCode(null);

        var syncResult = new SyncResult(CrdtChanges: 0, FwdataChanges: 0);
        var result = await h.RunAsync(syncResult, setupFwDataProject: false);

        result.Status.Should().Be(SyncJobStatusEnum.ProjectNotFound);
        h.Steps.Should().BeEmpty();
    }

    [Fact]
    public async Task ExecuteSync_AuthFails_ReturnsUnableToAuthenticate()
    {
        using var h = new SyncWorkerTestHarness();
        var syncResult = new SyncResult(CrdtChanges: 0, FwdataChanges: 0);

        var result = await h.RunAsync(syncResult, authSuccess: false, setupFwDataProject: false);

        result.Status.Should().Be(SyncJobStatusEnum.UnableToAuthenticate);
        h.Steps.Should().Equal(TestAuth);
    }

    [Fact]
    public async Task ExecuteSync_OnlyHarmony_SkipsCrdtSyncAndSnapshot()
    {
        using var h = new SyncWorkerTestHarness();
        h.SetPendingCommitCount(0);

        var syncResult = new SyncResult(CrdtChanges: 5, FwdataChanges: 5);
        var result = await h.RunAsync(syncResult, onlyHarmony: true);

        result.Status.Should().Be(SyncJobStatusEnum.SuccessHarmonyOnly);
        h.Steps.Should().Equal(
            TestAuth,
            CheckBlocked,
            MediaSyncFwData,
            HarmonySync,
            MediaSyncCrdt);
    }

    [Fact]
    public async Task ExecuteSync_NoSnapshot_ImportsProject()
    {
        using var h = new SyncWorkerTestHarness();
        var importResult = new SyncResult(CrdtChanges: 10, FwdataChanges: 0);

        var result = await h.RunAsync(importResult, snapshotExists: false);

        result.Status.Should().Be(SyncJobStatusEnum.Success);
        h.Steps.Should().Equal(
            TestAuth,
            CheckBlocked,
            PreSendReceive,
            MediaSyncFwData,
            MediaSyncCrdt,
            GetSnapshot,
            Import,
            RegenerateSnapshot,
            HarmonySync);
    }

    [Fact]
    public async Task ExecuteSync_FwDataFileMissing_ClonesProject()
    {
        using var h = new SyncWorkerTestHarness();
        var syncResult = new SyncResult(CrdtChanges: 0, FwdataChanges: 0);

        var result = await h.RunAsync(syncResult, createFwDataFileBeforeSync: false);

        result.Status.Should().Be(SyncJobStatusEnum.Success);
        Directory.Exists(h.ProjectFolder).Should().BeTrue("project folder should not be deleted on successful clone");
        h.Steps.Should().Equal(
            TestAuth,
            CheckBlocked,
            Clone,
            MediaSyncFwData,
            MediaSyncCrdt,
            GetSnapshot,
            Sync,
            StartPendingMerge,
            MarkSent,
            HarmonySync,
            HarmonySync,
            FinishPendingMerge);
    }

    [Fact]
    public async Task ExecuteSync_FwDataFileStillMissingAfterPreSetup_ReturnsUnableToSync()
    {
        using var h = new SyncWorkerTestHarness();

        var result = await h.RunAsync(
            new SyncResult(CrdtChanges: 0, FwdataChanges: 0),
            createFwDataFileBeforeSync: false,
            createFwDataFileAfterClone: false);

        result.Status.Should().Be(SyncJobStatusEnum.ProjectIncompatible);
        result.Error.Should().Contain("does not contain a FieldWorks project");
        Directory.Exists(h.ProjectFolder).Should().BeFalse("project folder should be cleaned up for incompatible projects");
        h.Steps.Should().Equal(
            TestAuth,
            CheckBlocked,
            Clone);
    }

    [Fact]
    public async Task ExecuteSync_CloneFailure_PreservesCrdtData()
    {
        using var h = new SyncWorkerTestHarness();
        h.SetCloneResult(new SendReceiveHelpers.LfMergeBridgeResult("clone error", ProgressHelper.CreateErrorProgress()));

        // Simulate a previous successful sync that left behind CRDT data
        Directory.CreateDirectory(h.ProjectFolder);
        File.WriteAllText(Path.Combine(h.ProjectFolder, "crdt.sqlite"), "existing crdt data");

        var result = await h.RunAsync(
            new SyncResult(CrdtChanges: 0, FwdataChanges: 0),
            createFwDataFileBeforeSync: false);

        result.Status.Should().Be(SyncJobStatusEnum.SendReceiveFailed);
        Directory.Exists(h.FwDataProject.ProjectFolder).Should().BeFalse("fw subfolder should be cleaned up");
        Directory.Exists(h.ProjectFolder).Should().BeTrue("project folder should be preserved when it contains CRDT data");
        File.Exists(Path.Combine(h.ProjectFolder, "crdt.sqlite")).Should().BeTrue("CRDT data should not be deleted");
        h.Steps.Should().Equal(
            TestAuth,
            CheckBlocked,
            Clone);
    }

    [Fact]
    public async Task ExecuteSync_CrdtProjectMissingFile_Throws()
    {
        using var h = new SyncWorkerTestHarness();
        h.SetIsCrdtProject(true);

        Func<Task> act = () => h.RunAsync(new SyncResult(CrdtChanges: 0, FwdataChanges: 0));

        await act.Should().ThrowAsync<InvalidOperationException>();
        h.Steps.Should().Equal(
            TestAuth,
            CheckBlocked,
            PreSendReceive,
            MediaSyncFwData);
    }
}

/// <summary>
/// Helper to create an IProgress that reports ErrorEncountered = true.
/// </summary>
internal static class ProgressHelper
{
    public static SIL.Progress.IProgress CreateErrorProgress()
    {
        var mock = new Mock<SIL.Progress.IProgress>();
        mock.Setup(p => p.ErrorEncountered).Returns(true);
        return mock.Object;
    }
}
