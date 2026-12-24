using Chorus.VcsDrivers.Mercurial;
using FwDataMiniLcmBridge;
using FwHeadless;
using FwHeadless.Services;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using SIL.Progress;

namespace Testing.FwHeadless.Services;

/// <summary>Uses the real hg in a local repository</summary>
public class ContainsCommitTests : IAsyncLifetime
{
    private const string Message = "FieldWorks Lite sync 0a1b2c3d";
    private readonly DirectoryInfo _folder = Directory.CreateTempSubdirectory("contains-commit-test-");

    public async Task InitializeAsync()
    {
        await SendReceiveHelpers.InitRepo(_folder.FullName);
        Commit("start.txt", "start");
    }

    public Task DisposeAsync()
    {
        _folder.Delete(recursive: true);
        return Task.CompletedTask;
    }

    private Task<bool> ContainsCommit(string message = Message) => SendReceiveHelpers.ContainsCommit(_folder.FullName, message);

    private void Hg(string arguments)
    {
        var result = HgRunner.Run($"hg {arguments}", _folder.FullName, 60, new NullProgress());
        result.ExitCode.Should().Be(0, result.StandardError + result.StandardOutput);
    }

    private void Commit(string file, string message)
    {
        File.WriteAllText(Path.Combine(_folder.FullName, file), message);
        Hg($"add {file}");
        Hg($"commit -u test -m \"{message}\"");
    }

    // LfMergeBridge puts its own name before our message
    private void CommitMerge() => Commit("ours.txt", $"[LfMergeBridge: 4.4.0.0] {Message}");

    [Fact]
    public async Task FindsTheCommit_AlsoBelowLaterOnes()
    {
        (await ContainsCommit()).Should().BeFalse();
        CommitMerge();
        (await ContainsCommit()).Should().BeTrue();
        Commit("later.txt", "later");
        (await ContainsCommit()).Should().BeTrue();
        (await ContainsCommit("FieldWorks Lite sync ffffffff")).Should().BeFalse();
    }

    [Fact]
    public async Task FindsTheCommit_BehindAMergeWithAnotherHead()
    {
        CommitMerge();
        Hg("update 0");
        Commit("theirs.txt", "theirs");
        (await ContainsCommit()).Should().BeFalse("it isn't in what is checked out");
        Hg("merge");
        Hg("commit -u test -m \"Merged with FieldWorks\"");
        (await ContainsCommit()).Should().BeTrue();
    }

    [Fact]
    public async Task IgnoresACommitThatDidNotPassValidation()
    {
        CommitMerge();
        // as Chorus' HgRepository.BackoutHead does it
        Hg("--config ui.username=test backout -r tip -m \"[Backout due to validation failure]\"");
        Commit("later.txt", "later");

        (await ContainsCommit()).Should().BeFalse();
    }

    [Fact]
    public async Task FindsTheCommit_WhenALaterOneDidNotPassValidation()
    {
        CommitMerge();
        Commit("later.txt", "later");
        Hg("--config ui.username=test backout -r tip -m \"[Backout due to validation failure]\"");

        (await ContainsCommit()).Should().BeTrue();
    }

    private const string OurBranch = "7500002.7000072";

    private Task<bool> HasMovedToNewerModel() => SendReceiveHelpers.HasMovedToNewerModel(_folder.FullName, OurBranch);

    [Fact]
    public async Task NoticesThatFieldWorksUsersMovedToANewerModel()
    {
        (await HasMovedToNewerModel()).Should().BeFalse("the default branch isn't a model");
        Hg($"branch {OurBranch}");
        Commit("ours.txt", "same model");
        (await HasMovedToNewerModel()).Should().BeFalse();

        Hg("branch 7500002.7000073");
        Commit("theirs.txt", "upgraded");
        Hg("update 1");
        (await HasMovedToNewerModel()).Should().BeTrue("it matters where they are, not what is checked out");

        // e.g. an uploaded file
        await SendReceiveHelpers.CommitFile(WriteFile("media.txt"), "Uploaded file media.txt");
        (await HasMovedToNewerModel()).Should().BeTrue("our own commits don't bring them back");

        Commit("old.txt", "someone who hasn't upgraded");
        (await HasMovedToNewerModel()).Should().BeFalse("LfMergeBridge also goes on then");
    }

    [Fact]
    public async Task SendReceive_IsRefusedOnABranchThatFieldWorksUsersLeft()
    {
        Hg($"branch {OurBranch}");
        Commit("ours.txt", "same model");
        Hg("branch 7500002.7000073");
        Commit("theirs.txt", "upgraded");
        Hg("update 1");
        WriteFile("unsent.txt");
        var config = new FwHeadlessConfig
        {
            LexboxUrl = "http://localhost:1/", LexboxUsername = "test", LexboxPassword = "test",
            ProjectStorageRoot = _folder.Parent!.FullName, MediaFileAuthority = "media.test"
        };
        var service = new SendReceiveService(Options.Create(config),
            new SafeLoggingProgress(NullLoggerFactory.Instance, new LogSanitizerService(Options.Create(config))));

        var result = await service.SendReceive(new FwDataProject(_folder.Name, _folder.Parent.FullName), "test", Message);

        result.Success.Should().BeFalse();
        result.Output.Should().Contain("newer data model");
        (await ContainsCommit()).Should().BeFalse();
    }

    private string WriteFile(string name)
    {
        var path = Path.Combine(_folder.FullName, name);
        File.WriteAllText(path, name);
        return path;
    }

    [Fact]
    public async Task ThrowsWhenItCantTell()
    {
        var act = () => SendReceiveHelpers.ContainsCommit(Path.GetTempPath(), Message);

        await act.Should().ThrowAsync<InvalidOperationException>();
    }
}
