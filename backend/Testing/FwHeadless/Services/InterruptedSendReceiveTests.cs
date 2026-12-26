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
public sealed class InterruptedSendReceiveTests(InterruptedSendReceiveTests.ProjectAfterSendReceive original)
    : IClassFixture<InterruptedSendReceiveTests.ProjectAfterSendReceive>, IDisposable
{
    private readonly TestProject _project = new(original.Project);

    public void Dispose() => _project.Dispose();

    [Fact]
    public async Task WhatFieldWorksSentIsKept_WhenStoppedDuringAMerge()
    {
        await _project.ChangeOurGloss("ours, new");
        _project.ChangeTheirGloss();
        await _project.InterruptSendReceive("Rebuild project file");
        _project.Hg("parents -T x").Should().Be("xx", "it should have stopped with an uncommitted merge");

        await SendReceiveHelpers.RecoverInterruptedSendReceive(_project.FwData);

        // Neither has the other's change yet, and the next Send/Receive merges them
        _project.Hg("parents -T x").Should().Be("x");
        _project.Hg("status -mard").Should().BeEmpty();
        _project.Hg("heads -T \"{desc}\\n\"").Should().Contain("theirs").And.Contain("[LfMergeBridge");
        _project.FwDataShouldHave("ours, new", "theirs, old");
    }

    [Fact]
    public async Task WhatFieldWorksSentIsKept_WhenStoppedDuringAnUpdate()
    {
        _project.ChangeTheirGloss();
        await _project.InterruptSendReceive("Rebuild project file");
        _project.FwDataShouldHave("ours, old", "theirs, old");

        await SendReceiveHelpers.RecoverInterruptedSendReceive(_project.FwData);
        await _project.SendReceive();

        _project.FwDataShouldHave("ours, old", "theirs, new");
        _project.Hg("log -r . -T {desc}").Should().Be("theirs", "there was nothing to commit");
    }

    [Fact]
    public async Task TheProjectCanBeSyncedAgain_WhenHgIsStoppedDuringAnUpdate()
    {
        var before = _project.Hg("log -r . -T {node}");
        _project.ChangeTheirGloss();
        await _project.InterruptSendReceive("Rebuild project file");
        // hg writes down where it is only after it has updated the files
        await File.WriteAllTextAsync(Path.Combine(_project.FwData.ProjectFolder, ".hg", "updatestate"), _project.Hg("log -r . -T {node}"));
        _project.Hg($"debugsetparents {before}");

        await SendReceiveHelpers.RecoverInterruptedSendReceive(_project.FwData);
        await _project.ChangeOurGloss("ours, new");
        await _project.SendReceive();

        _project.FwDataShouldHave("ours, new", "theirs, new");
    }

    [Fact]
    public async Task OurChangesAreKept_WhenStoppedBeforeTheyAreCommitted()
    {
        await _project.ChangeOurGloss("ours, new");
        _project.ChangeTheirGloss();
        await _project.InterruptSendReceive("Storing changes in local repository");

        (await SendReceiveHelpers.RecoverInterruptedSendReceive(_project.FwData)).Should().BeFalse();

        _project.FwDataShouldHave("ours, new", "theirs, old");
    }

    [Fact]
    public async Task OurChangesAreKept_AfterASendReceiveThatWasNotStopped()
    {
        _project.ChangeTheirGloss();
        await _project.SendReceive();
        await _project.ChangeOurGloss("ours, new");

        (await SendReceiveHelpers.RecoverInterruptedSendReceive(_project.FwData)).Should().BeFalse();

        _project.FwDataShouldHave("ours, new", "theirs, new");
    }

    public sealed class ProjectAfterSendReceive : IAsyncLifetime
    {
        internal TestProject Project { get; } = new();
        public Task InitializeAsync() => Project.Create();

        public Task DisposeAsync()
        {
            Project.Dispose();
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

        public TestProject(TestProject original) : this()
        {
            Copy(original._folder.FullName, _folder.FullName);
            (_ourSense, _ourEntryId) = (original._ourSense, original._ourEntryId);
        }

        public void Dispose() => _folder.Delete(recursive: true);

        public async Task Create()
        {
            await SendReceiveHelpers.InitRepo(FwData.ProjectFolder);
            await WithFwData(async api =>
            {
                var entry = await api.CreateEntry(NewEntry("ours, old"));
                (_ourEntryId, _ourSense) = (entry.Id, entry.Senses.Single());
                await api.CreateEntry(NewEntry("theirs, old"));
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
            await SendReceive();
            Hg($"push --new-branch {HubFolder}");
        }

        private static Entry NewEntry(string gloss) => new() { LexemeForm = { { "en", gloss } }, Senses = [new Sense { Gloss = { { "en", gloss } } }] };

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

        // Success would be false: Chorus can pull from a folder like this hub, but not push to it, and reports that
        public async Task SendReceive() => (await SendReceive(new NullProgress())).Output.Should().Contain("Sync success");

        private Task<SendReceiveHelpers.LfMergeBridgeResult> SendReceive(IProgress progress) =>
            SendReceiveHelpers.SendReceive(FwData, HubName, $"{_folder.FullName}/", progress: progress);

        /// <summary>The project folder is then what a Send/Receive leaves behind that is killed right after this message</summary>
        public async Task InterruptSendReceive(string message)
        {
            var killed = Path.Combine(_folder.FullName, "killed");
            await SendReceive(new MessageProgress(reported =>
            {
                if (reported.StartsWith(message) && !Directory.Exists(killed)) Copy(FwData.ProjectFolder, killed);
            }));
            Directory.Exists(killed).Should().BeTrue("the Send/Receive should have got there");
            Directory.Delete(FwData.ProjectFolder, recursive: true);
            Directory.Move(killed, FwData.ProjectFolder);
        }

        public void FwDataShouldHave(params string[] glosses) => File.ReadAllText(FwData.FilePath).Should().ContainAll(glosses);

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
        void IProgress.WriteMessage(string message, params object[] args) => onMessage(message);
    }
}
