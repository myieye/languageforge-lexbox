using Chorus.VcsDrivers.Mercurial;
using FwDataMiniLcmBridge;
using FwDataMiniLcmBridge.LcmUtils;
using FwDataMiniLcmBridge.Tests.Fixtures;
using FwHeadless;
using FwHeadless.Services;
using Microsoft.Extensions.DependencyInjection;
using MiniLcm;
using MiniLcm.Models;
using SIL.Progress;

namespace Testing.FwHeadless.Services;

/// <summary>
/// Uses the real LfMergeBridge and hg, with a local folder as the hub. Merges can't be finished here, because FixFwData doesn't run in the folder of these tests.
/// </summary>
// Not in parallel with others that use FLEx Bridge in this process, because its metadata cache is static
[Collection(LiblcmCollection.Name)]
public sealed class InterruptedSendReceiveTests(InterruptedSendReceiveTests.Projects projects) : IClassFixture<InterruptedSendReceiveTests.Projects>
{
    [Theory]
    [InlineData(false)]
    // The version that was running before this one leaves no trace but the merge itself
    [InlineData(true)]
    public async Task WhatFieldWorksSentIsKept_WhenStoppedDuringAMerge(bool olderVersion)
    {
        using var project = projects.StoppedDuringAMerge.Copy();
        project.Hg("parents -T x").Should().Be("xx", "it should have stopped with an uncommitted merge");
        if (olderVersion) File.Delete(project.UnfinishedSendReceive);
        // Of a process on another machine: hg only removes a lock by itself if it can see that the process is gone
        else File.CreateSymbolicLink(Path.Combine(project.FwData.ProjectFolder, ".hg", "wlock"), "another-pod:1");

        (await project.Recover()).Should().BeTrue();

        project.ShouldHaveDroppedTheMerge();
    }

    [Fact]
    public async Task WhatFieldWorksSentIsKept_WhenAMergeFailsAndCannotBeUndone()
    {
        using var project = projects.BothSidesEdited.Copy();
        // FixFwData fails in this folder, and then so does the update that would drop the merge
        var hgrc = Path.Combine(project.FwData.ProjectFolder, ".hg", "hgrc");
        var settings = await File.ReadAllTextAsync(hgrc);
        await File.WriteAllTextAsync(hgrc, $"{settings}\n[hooks]\npreupdate.broken = test $HG_PARENT2\n");
        (await project.SendReceive()).Output.Should().NotContain("Sync success");
        await File.WriteAllTextAsync(hgrc, settings);
        project.Hg("parents -T x").Should().Be("xx", "the merge should still be there");

        (await project.Recover()).Should().BeTrue();

        project.ShouldHaveDroppedTheMerge();
    }

    /// <summary>Here hg drops the merge, and then the project file can't be rebuilt, for example because the disk is full</summary>
    [Fact]
    public async Task TheProjectFileIsRebuilt_WhenThatFailedAfterAFailedMerge()
    {
        using var project = projects.BothSidesEdited.Copy();
        var modelVersion = Path.Combine(project.FwData.ProjectFolder, "FLExProject.ModelVersion");
        var rebuilds = 0;
        (await project.SendReceive(new MessageProgress(message =>
        {
            if (message.StartsWith("Rebuild project file") && ++rebuilds == 2) File.Move(modelVersion, modelVersion + ".hidden");
        }))).Output.Should().NotContain("Sync success");
        rebuilds.Should().Be(2);
        File.Exists(project.UnfinishedSendReceive).Should().BeTrue();
        File.Move(modelVersion + ".hidden", modelVersion);
        await File.WriteAllTextAsync(project.FwData.FilePath, "<languageproject");

        (await project.Recover()).Should().BeTrue();

        project.ShouldHaveDroppedTheMerge();
    }

    /// <summary>By this id the next sync knows whether a merge that was stopped has reached the repository</summary>
    [Fact]
    public async Task TheCommitHasTheIdOfTheMerge()
    {
        const string message = "FieldWorks Lite sync 0a1b2c3d";
        using var project = projects.AfterSendReceive.Copy();
        await project.ChangeOurGloss("ours, new");

        (await project.SendReceiveAs(message)).Output.Should().Contain("Sync success");

        (await SendReceiveHelpers.ContainsCommit(project.FwData.ProjectFolder, message)).Should().BeTrue();
        (await SendReceiveHelpers.ContainsCommit(project.FwData.ProjectFolder, "FieldWorks Lite sync ffffffff")).Should().BeFalse();
        project.Hg("log -r . -T {user}").Should().Be("FieldWorks Lite", "HasMovedToNewerModel tells our commits by it");
    }

    /// <summary>
    /// Whether an error on the way counts is decided by what Chorus and LfMergeBridge write, so this asks them.
    /// The sync must not go on as if FieldWorks had the merge when the hub refused it.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ALoggedErrorIsOnlyIgnored_WhenTheHubTookWhatWasSent(bool hubAcceptsPushes)
    {
        using var project = projects.AfterSendReceive.Copy();
        await project.ChangeOurGloss("ours, new");

        var (result, progress) = await project.SendReceiveWithServedHub(hubAcceptsPushes);

        result.Success.Should().Be(hubAcceptsPushes, progress);
        progress.Should().Contain("Sending changes to ");
        project.HubHasOurCommit().Should().Be(hubAcceptsPushes);
        var withError = new SIL.Progress.StringBuilderProgress();
        withError.WriteException(new Exception("Name or service not known"));
        withError.WriteMessage(progress);
        new SendReceiveHelpers.LfMergeBridgeResult(result.Output, withError).Success.Should().Be(hubAcceptsPushes, result.Output);
    }

    [Fact]
    public async Task WhatFieldWorksSentIsKept_WhenStoppedDuringAnUpdate()
    {
        using var project = projects.StoppedDuringAnUpdate.Copy();
        project.FwDataShouldHave("ours, old", "theirs, old");

        await project.Recover();
        (await project.SendReceive()).Output.Should().Contain("Sync success");

        project.FwDataShouldHave("ours, old", "theirs, new");
        project.Hg("log -r . -T {desc}").Should().Be("theirs", "there was nothing to commit");
    }

    /// <summary>The rollout page tells to create an empty file by hand when the version before this one was stopped, because that leaves no trace</summary>
    [Fact]
    public async Task WhatFieldWorksSentIsKept_WhenAnEmptyFileWasPutThereByHand()
    {
        using var project = projects.StoppedDuringAnUpdate.Copy();
        File.Delete(project.UnfinishedSendReceive);
        (await project.Recover()).Should().BeFalse("nothing shows that it was stopped");
        project.FwDataShouldHave("ours, old", "theirs, old");

        await File.WriteAllTextAsync(project.UnfinishedSendReceive, "");
        (await project.Recover()).Should().BeTrue();
        (await project.SendReceive()).Output.Should().Contain("Sync success");

        project.FwDataShouldHave("ours, old", "theirs, new");
        project.Hg("log -r . -T {desc}").Should().Be("theirs", "there was nothing to commit");
    }

    [Fact]
    public async Task WhatFieldWorksSentIsKept_WhenThePreviousRevisionIsUnreadable()
    {
        using var project = projects.StoppedDuringAnUpdate.Copy();
        await File.WriteAllTextAsync(project.UnfinishedSendReceive, "damaged");

        (await project.Recover()).Should().BeTrue();

        project.FwDataShouldHave("ours, old", "theirs, new");
    }

    /// <summary>Otherwise the next Send/Receive commits it as ours, and hg waits for somebody to resolve the conflict</summary>
    [Fact]
    public async Task HalfAPictureIsRemoved_WhenHgIsStoppedDuringAMerge()
    {
        using var project = projects.AfterSendReceive.Copy();
        project.SendTheirPicture();
        project.PullFromHub();
        await project.UploadPicture();
        var revisionBefore = project.Hg("log -r . -T {node}");
        await File.WriteAllTextAsync(Path.Combine(project.FwData.ProjectFolder, ".hg", "updatestate"), project.Hg("log -r \"desc(theirs)\" -T {node}"));
        var picture = Path.Combine(project.FwData.ProjectFolder, "LinkedFiles", "Pictures", "theirs.png");
        await File.WriteAllTextAsync(picture, "their pi");

        (await project.Recover()).Should().BeTrue();

        File.Exists(picture).Should().BeFalse("only the merge brings it in");
        project.Hg("log -r . -T {node}").Should().Be(revisionBefore);
    }

    [Fact]
    public async Task TheProjectCanBeSyncedAgain_WhenHgIsStoppedDuringAnUpdate()
    {
        using var project = projects.StoppedDuringAnUpdate.Copy();
        // hg writes down where it is only after it has updated the files
        await File.WriteAllTextAsync(Path.Combine(project.FwData.ProjectFolder, ".hg", "updatestate"), project.Hg("log -r . -T {node}"));
        project.Hg($"debugsetparents {await File.ReadAllTextAsync(project.UnfinishedSendReceive)}");

        await project.Recover();
        await project.ChangeOurGloss("ours, new");
        (await project.SendReceive()).Output.Should().Contain("Sync success");

        project.FwDataShouldHave("ours, new", "theirs, new");
    }

    [Fact]
    public async Task TheProjectWaitsForAnUpdate_WhenStoppedAndFieldWorksUsersHaveANewerModel()
    {
        using var project = projects.StoppedDuringAnUpdate.Copy();
        project.PullCommitOnBranch("7500002.7000073");

        await Assert.ThrowsAsync<SendReceiveException>(() => project.Recover());
        project.FwDataShouldHave("ours, old", "theirs, old");

        (await project.Recover("7000073")).Should().BeTrue();
        project.FwDataShouldHave("ours, old", "theirs, new");
    }

    [Fact]
    public async Task WhatFieldWorksSentIsKept_WhenStoppedAndTheNewestCommitHasAnOlderModel()
    {
        using var project = projects.StoppedDuringAnUpdate.Copy();
        project.PullCommitOnBranch("7500002.7000071");

        (await project.Recover()).Should().BeTrue();

        project.FwDataShouldHave("ours, old", "theirs, new");
    }

    [Fact]
    public async Task TheProjectFileIsRebuilt_WhenTheRecoveryIsStoppedToo()
    {
        using var project = projects.StoppedDuringAMerge.Copy();
        // As if our change had been committed before this Send/Receive. Then hg is where it was when that started, once the merge is dropped.
        await File.WriteAllTextAsync(project.UnfinishedSendReceive, project.Hg("log -r . -T {node}"));
        await File.WriteAllTextAsync(project.FwData.FilePath, "<languageproject");

        using var stoppedAgain = await project.StopAt("Processing data model version number", progress => project.Recover(progress: progress));
        stoppedAgain.Hg("parents -T x").Should().Be("x");
        (await stoppedAgain.Recover()).Should().BeTrue();

        stoppedAgain.ShouldHaveDroppedTheMerge();
    }

    /// <summary>Without that file the project would be cloned again, and this repository deleted</summary>
    [Fact]
    public async Task WhatIsNotSentIsKept_WhenTheProjectFileIsMissing()
    {
        using var project = projects.AfterSendReceive.Copy();
        await project.UploadPicture();
        File.Delete(project.FwData.FilePath);

        (await project.Recover()).Should().BeTrue();

        project.FwDataShouldHave("ours, old", "theirs, old");
        project.Hg("log -r . -T {desc}").Should().Be("Uploaded file picture.png");
    }

    [Fact]
    public async Task TheProjectCanBeSynced_WhenItsFirstCloneIsStopped()
    {
        using var project = projects.AfterSendReceive.Copy();
        // hg clones without files first
        project.Hg("update null");
        File.Delete(project.FwData.FilePath);

        (await project.Recover()).Should().BeTrue();

        project.FwDataShouldHave("ours, old", "theirs, old");
    }

    /// <summary>A clone would otherwise go to a folder with another name</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ThereIsRoomForAnotherClone_WhenTheFirstIsStoppedBeforeItHasAnything(bool duringATransaction)
    {
        using var project = new TestProject();
        Directory.CreateDirectory(project.FwData.ProjectFolder);
        project.Hg("init");
        if (duringATransaction) await File.WriteAllTextAsync(Path.Combine(project.FwData.ProjectFolder, ".hg", "store", "journal"), "");
        File.CreateSymbolicLink(Path.Combine(project.FwData.ProjectFolder, ".hg", "wlock"), "another-pod:1");

        await project.Recover();

        Directory.Exists(project.FwData.ProjectFolder).Should().BeFalse();
    }

    [Fact]
    public async Task OurChangesAreKept_WhenHgIsStoppedDuringATransaction()
    {
        using var project = projects.StoppedBeforeTheCommit.Copy();
        var journal = Path.Combine(project.FwData.ProjectFolder, ".hg", "store", "journal");
        await File.WriteAllTextAsync(journal, "");

        (await project.Recover()).Should().BeFalse();

        File.Exists(journal).Should().BeFalse();
        project.FwDataShouldHave("ours, new", "theirs, old");
    }

    [Fact]
    public async Task OurChangesAreKept_WhenTheyAreMadeAfterARecovery()
    {
        using var project = projects.StoppedDuringAnUpdate.Copy();
        (await project.Recover()).Should().BeTrue();
        await project.ChangeOurGloss("ours, new");

        (await project.Recover()).Should().BeFalse();

        project.FwDataShouldHave("ours, new", "theirs, new");
    }

    [Theory]
    [InlineData(false)]
    // Pictures are committed at once, so hg can move on although our changes still aren't committed
    [InlineData(true)]
    public async Task OurChangesAreKept_WhenStoppedBeforeTheyAreCommitted(bool pictureUploaded)
    {
        using var project = projects.StoppedBeforeTheCommit.Copy();
        if (pictureUploaded) await project.UploadPicture();

        (await project.Recover()).Should().BeFalse();

        project.FwDataShouldHave("ours, new", "theirs, old");
    }

    [Fact]
    public async Task OurChangesAreKept_WhenHgCannotSayWhatHasChanged()
    {
        using var project = projects.StoppedBeforeTheCommit.Copy();
        var hgrc = Path.Combine(project.FwData.ProjectFolder, ".hg", "hgrc");
        var settings = await File.ReadAllTextAsync(hgrc);
        await File.WriteAllTextAsync(hgrc, $"{settings}\n[hooks]\npre-status.broken = false\n");

        await Assert.ThrowsAsync<InvalidOperationException>(() => project.Recover());
        project.FwDataShouldHave("ours, new", "theirs, old");

        await File.WriteAllTextAsync(hgrc, settings);
        (await project.Recover()).Should().BeFalse();
        project.FwDataShouldHave("ours, new", "theirs, old");
    }

    [Fact]
    public async Task ASendReceiveThatIsNotStoppedIsLeftAlone()
    {
        using var project = projects.AfterSendReceive.Copy();
        project.ChangeTheirGloss();
        Exception? recoveryMeanwhile = null;

        (await project.SendReceive(new MessageProgress(message =>
        {
            if (message.StartsWith("Rebuild project file")) recoveryMeanwhile ??= Record.Exception(() => project.Recover().GetAwaiter().GetResult());
        }))).Output.Should().Contain("Sync success");
        recoveryMeanwhile.Should().BeOfType<IOException>();

        await project.ChangeOurGloss("ours, new");
        (await project.Recover()).Should().BeFalse();
        project.FwDataShouldHave("ours, new", "theirs, new");
    }

    /// <summary>hg has moved on by itself then, but not to other files than before</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task TheProjectFileIsRebuilt_WhenStoppedWhileItIsWrittenAndOnlyAPictureCameIn(bool olderVersion)
    {
        using var project = projects.AfterSendReceive.Copy();
        project.SendTheirPicture();
        using var stopped = await project.StopAt("Copying temporary fwdata file to main file", project.SendReceive);
        // LfMergeBridge copies over the file that is there
        await using (var file = File.OpenWrite(stopped.FwData.FilePath)) file.SetLength(file.Length / 2);

        if (olderVersion) File.Delete(stopped.UnfinishedSendReceive);

        (await stopped.Recover()).Should().BeTrue();

        stopped.FwDataShouldHave("ours, old", "theirs, old", "</languageproject>");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task WhatFieldWorksSentArrives_WhenStoppedBetweenThePullAndTheUpdate(bool oursEdited)
    {
        using var project = projects.AfterSendReceive.Copy();
        project.ChangeTheirGloss();
        project.PullFromHub();
        if (oursEdited) await project.ChangeOurGloss("ours, new");
        await File.WriteAllTextAsync(project.UnfinishedSendReceive, project.Hg("log -r . -T {node}"));

        (await project.Recover()).Should().BeFalse("our changes may not be committed");
        project.FwDataShouldHave(oursEdited ? "ours, new" : "ours, old", "theirs, old");
        (await project.CountPending()).Should().Be(1, "otherwise the sync goes on without a Send/Receive");
        if (oursEdited) return; // the merge can't be finished here

        var mayStillBeStopped = false;
        (await project.SendReceive(new MessageProgress(message =>
        {
            if (message.StartsWith("Processing data model version number")) mayStillBeStopped = File.Exists(project.UnfinishedSendReceive);
        }))).Output.Should().Contain("Sync success");
        mayStillBeStopped.Should().BeTrue();
        project.FwDataShouldHave("ours, old", "theirs, new");
        (await project.CountPending()).Should().Be(0);
    }

    [Fact]
    public async Task ACommitForAnotherModelIsNotPending()
    {
        using var project = projects.AfterSendReceive.Copy();
        project.PullCommitOnBranch("7500002.7000073");

        (await project.CountPending()).Should().Be(0, "a Send/Receive wouldn't bring it in");
    }

    /// <summary>Otherwise the sync merges with an old FieldWorks project and reports success</summary>
    [Fact]
    public async Task AHubThatDoesNotAnswer_IsNotTakenForOneWithoutChanges()
    {
        using var project = projects.AfterSendReceive.Copy();

        (await project.CountPending()).Should().Be(0);
        // Nothing listens on port 1
        (await project.CountPending("http://localhost:1/")).Should().Be(-1);
    }

    /// <summary>A Send/Receive can't bring that in, and the rebuild after it would leave the project at a revision that can't be synced</summary>
    [Fact]
    public async Task ABranchThatSomebodyHasClosedIsNotPending()
    {
        using var project = projects.AfterSendReceive.Copy();
        project.PullClosedBranch();

        (await project.CountPending()).Should().Be(0);
    }

    public sealed class Projects : IAsyncLifetime
    {
        internal TestProject AfterSendReceive { get; } = new();
        internal TestProject BothSidesEdited { get; private set; } = null!;
        internal TestProject StoppedBeforeTheCommit { get; private set; } = null!;
        internal TestProject StoppedDuringAMerge { get; private set; } = null!;
        internal TestProject StoppedDuringAnUpdate { get; private set; } = null!;

        public async Task InitializeAsync()
        {
            await AfterSendReceive.Create();

            using var onlyTheirs = AfterSendReceive.Copy();
            onlyTheirs.ChangeTheirGloss();
            BothSidesEdited = onlyTheirs.Copy();
            await BothSidesEdited.ChangeOurGloss("ours, new");

            StoppedDuringAnUpdate = await onlyTheirs.StopAt("Rebuild project file", onlyTheirs.SendReceive);
            using var merging = BothSidesEdited.Copy();
            var output = "";
            StoppedBeforeTheCommit = await merging.StopAt("Storing changes in local repository", async progress =>
                StoppedDuringAMerge = await merging.StopAt("Rebuild project file", async p => output = (await merging.SendReceive(p)).Output, progress));
            // If the merge itself fails, Chorus undoes it and rebuilds the project file too
            StoppedDuringAMerge.Hg("parents -T x").Should().Be("xx", "hg should have merged both sides, but the Send/Receive said: {0}", output);
            StoppedDuringAMerge.Hg("log -r \"parents()\" -T \"{files}\\n\"").Split('\n').Distinct().Should().ContainSingle("both sides should have changed the same file");
        }

        public Task DisposeAsync()
        {
            foreach (var project in new[] { AfterSendReceive, BothSidesEdited, StoppedBeforeTheCommit, StoppedDuringAMerge, StoppedDuringAnUpdate }) project?.Dispose();
            return Task.CompletedTask;
        }
    }

    internal sealed class TestProject : IDisposable
    {
        private const string HubName = "hub";
        private readonly DirectoryInfo _folder = Directory.CreateTempSubdirectory("interrupted-send-receive-test-");
        private Sense _ourSense = null!;
        private Guid _ourEntryId;

        public FwDataProject FwData { get; }
        private string HubFolder => Path.Combine(_folder.FullName, HubName);

        public TestProject()
        {
            FwData = new FwDataProject("fw", Path.Combine(_folder.FullName, "headless"));
        }

        public TestProject Copy()
        {
            var copy = new TestProject { _ourSense = _ourSense, _ourEntryId = _ourEntryId };
            Copy(_folder.FullName, copy._folder.FullName);
            return copy;
        }

        public void Dispose() => _folder.Delete(recursive: true);

        public async Task Create()
        {
            await SendReceiveHelpers.InitRepo(FwData.ProjectFolder);
            await WithFwData(async api =>
            {
                var entry = await api.CreateEntry(NewEntry("11111111-1111-4111-8111-111111111111", "ours, old"));
                (_ourEntryId, _ourSense) = (entry.Id, entry.Senses.Single());
                await api.CreateEntry(NewEntry("11111111-1111-4111-8111-111111111121", "theirs, old"));
            }, create: true);

            // As in ProjectCreationService
            var customProperties = Path.Combine(FwData.ProjectFolder, "FLExProject.CustomProperties");
            await File.WriteAllTextAsync(customProperties, "<AdditionalFields />");
            await SendReceiveHelpers.CommitFile(customProperties, "start");
            await SendReceiveHelpers.SwitchBranch(FwData.ProjectFolder, new FwHeadlessConfig
            {
                LexboxUrl = "", LexboxUsername = "", LexboxPassword = "", ProjectStorageRoot = "", MediaFileAuthority = ""
            }.SendReceiveBranchName);
            Hg($"init {HubFolder}");
            (await SendReceive()).Output.Should().Contain("Sync success");
            Hg($"push --new-branch {HubFolder}");
        }

        // FLEx Bridge splits entries over ten files by their id. These two are in the same file, so hg needs chorusmerge to merge them.
        private static Entry NewEntry(string id, string gloss) => new() { Id = Guid.Parse(id), LexemeForm = { { "en", gloss } }, Senses = [new Sense { Gloss = { { "en", gloss } } }] };

        private async Task WithFwData(Func<IMiniLcmApi, Task> edit, bool create = false)
        {
            await using var services = new ServiceCollection().AddTestFwDataBridge(mockProjectLoader: false).BuildServiceProvider();
            if (create) services.GetRequiredService<IProjectLoader>().NewProject(FwData, "en", "en").Dispose();
            var factory = services.GetRequiredService<FwDataFactory>();
            var api = factory.GetFwDataMiniLcmApi(FwData, false);
            await edit(api);
            api.Save();
            await factory.CloseProjectAsync(FwData);
        }

        public Task ChangeOurGloss(string gloss) => WithFwData(api =>
            api.UpdateSense(_ourEntryId, _ourSense.Id, new UpdateObjectInput<Sense>().Set(s => s.Gloss["en"], gloss)));

        public void ChangeTheirGloss()
        {
            Hg("update --clean tip", HubFolder);
            var file = Directory.EnumerateFiles(HubFolder, "*.lexdb", SearchOption.AllDirectories).Single(f => File.ReadAllText(f).Contains("theirs, old"));
            File.WriteAllText(file, File.ReadAllText(file).Replace("theirs, old", "theirs, new"));
            Hg("commit -u fieldworks -m theirs", HubFolder);
        }

        public void SendTheirPicture()
        {
            Hg("update --clean tip", HubFolder);
            var pictures = Directory.CreateDirectory(Path.Combine(HubFolder, "LinkedFiles", "Pictures")).FullName;
            File.WriteAllText(Path.Combine(pictures, "theirs.png"), "their picture");
            Hg("commit --addremove -u fieldworks -m theirs", HubFolder);
        }

        public void PullFromHub() => Hg($"pull {HubFolder}");

        public Task<int> CountPending(string? hubAddress = null) =>
            SendReceiveHelpers.PendingMercurialCommitsBothWays(FwData, HubName, hubAddress ?? $"{_folder.FullName}/", auth: null, new NullProgress());

        // Success would be false: Chorus can pull from a folder like this hub, but not push to it, and reports that
        public Task<SendReceiveHelpers.LfMergeBridgeResult> SendReceive(IProgress? progress = null) =>
            SendReceiveHelpers.SendReceive(FwData, HubName, $"{_folder.FullName}/", progress: progress ?? new NullProgress());

        public Task<SendReceiveHelpers.LfMergeBridgeResult> SendReceiveAs(string commitMessage) =>
            SendReceiveHelpers.SendReceive(FwData, HubName, $"{_folder.FullName}/", commitMessage: commitMessage);

        /// <summary>Chorus takes a folder for a USB drive. A hub with an address works as Lexbox does.</summary>
        public async Task<(SendReceiveHelpers.LfMergeBridgeResult Result, string Progress)> SendReceiveWithServedHub(bool acceptsPushes)
        {
            using var hub = ContainsCommitTests.ServeHg(_folder.FullName, out var url, acceptsPushes);
            try
            {
                var progress = new StringBuilderProgress();
                var result = await SendReceiveHelpers.SendReceive(FwData, HubName, $"{url}hg/", progress: progress);
                return (result, progress.Text);
            }
            finally
            {
                hub.Kill(entireProcessTree: true);
                await hub.WaitForExitAsync();
            }
        }

        public bool HubHasOurCommit() => Hg("log -r tip -T {node}", HubFolder) == Hg("log -r . -T {node}");

        public Task<bool> Recover(string modelVersion = "7000072", IProgress? progress = null) =>
            SendReceiveHelpers.RecoverInterruptedSendReceive(FwData, modelVersion, progress);

        /// <summary>What would be left if we were killed right after this message</summary>
        public async Task<TestProject> StopAt(string message, Func<IProgress, Task> action, IProgress? alsoReportTo = null)
        {
            TestProject? stopped = null;
            await action(new MessageProgress(reported =>
            {
                alsoReportTo?.WriteMessage("{0}", reported);
                if (reported.StartsWith(message)) stopped ??= Copy();
            }));
            stopped.Should().NotBeNull("it should have got there");
            return stopped!;
        }

        public async Task UploadPicture()
        {
            var picture = Path.Combine(FwData.ProjectFolder, "LinkedFiles", "Pictures", "picture.png");
            Directory.CreateDirectory(Path.GetDirectoryName(picture)!);
            await File.WriteAllTextAsync(picture, "picture");
            await SendReceiveHelpers.CommitFile(picture, "Uploaded file picture.png");
        }

        public void PullCommitOnBranch(string branch)
        {
            Hg("update --clean tip", HubFolder);
            Hg($"branch {branch}", HubFolder);
            Hg("commit -u fieldworks -m other-model", HubFolder);
            PullFromHub();
        }

        public void PullClosedBranch()
        {
            Hg("update --clean tip", HubFolder);
            Hg("commit --close-branch -u fieldworks -m closed", HubFolder);
            PullFromHub();
        }

        public string UnfinishedSendReceive => Path.Combine(FwData.ProjectFolder, ".hg", "unfinished-send-receive");

        public void FwDataShouldHave(params string[] glosses) => File.ReadAllText(FwData.FilePath).Should().ContainAll(glosses);

        /// <summary>Neither side has the other's change yet, and the next Send/Receive merges them</summary>
        public void ShouldHaveDroppedTheMerge()
        {
            Hg("parents -T x").Should().Be("x");
            Hg("status -mard").Should().BeEmpty();
            Hg("heads -T \"{desc}\\n\"").Should().Contain("theirs").And.Contain("[LfMergeBridge");
            FwDataShouldHave("ours, new", "theirs, old");
        }

        public string Hg(string arguments, string? folder = null)
        {
            var result = HgRunner.Run($"hg {arguments}", folder ?? FwData.ProjectFolder, 60, new NullProgress());
            result.ExitCode.Should().Be(0, result.StandardError + result.StandardOutput);
            return result.StandardOutput.Trim();
        }

        private static void Copy(string from, string to)
        {
            Directory.CreateDirectory(to);
            foreach (var directory in Directory.EnumerateDirectories(from, "*", SearchOption.AllDirectories))
                Directory.CreateDirectory(Path.Combine(to, Path.GetRelativePath(from, directory)));
            foreach (var file in Directory.EnumerateFiles(from, "*", SearchOption.AllDirectories))
                File.Copy(file, Path.Combine(to, Path.GetRelativePath(from, file)));
        }
    }

    private sealed class MessageProgress(Action<string> onMessage) : NullProgress, IProgress
    {
        void IProgress.WriteMessage(string message, params object[] args) => onMessage(args.Length == 0 ? message : string.Format(message, args));
        void IProgress.WriteVerbose(string message, params object[] args) => onMessage(message);
    }
}
