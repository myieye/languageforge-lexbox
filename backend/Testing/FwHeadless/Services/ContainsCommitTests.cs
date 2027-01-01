using System.Diagnostics;
using Chorus;
using Chorus.VcsDrivers.Mercurial;
using FwDataMiniLcmBridge;
using FwHeadless;
using FwHeadless.Services;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using SIL.Progress;

namespace Testing.FwHeadless.Services;

/// <summary>Uses the real hg in a local repository</summary>
// Send/Receive resets FLEx Bridge's static metadata cache, so not in parallel with the other tests that use it
[Collection(LiblcmCollection.Name)]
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
    public async Task RemembersACommitThatDidNotPassValidation()
    {
        (await SendReceiveHelpers.EverHadCommit(_folder.FullName, Message)).Should().BeFalse();
        CommitMerge();
        Hg("--config ui.username=test backout -r tip -m \"[Backout due to validation failure]\"");

        (await SendReceiveHelpers.EverHadCommit(_folder.FullName, Message)).Should().BeTrue();
        (await SendReceiveHelpers.EverHadCommit(_folder.FullName, "FieldWorks Lite sync ffffffff")).Should().BeFalse();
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
    public async Task SendReceive_IsRefusedOnABranchThatFieldWorksUsersLeft_UntilSomethingNewArrives()
    {
        Hg($"branch {OurBranch}");
        Commit("ours.txt", "same model");
        Hg("branch 7500002.7000073");
        Commit("theirs.txt", "upgraded");
        Hg("update 1");
        WriteFile($"{_folder.Name}.fwdata");
        var hub = Directory.CreateTempSubdirectory("contains-commit-hub-");
        var serverRepo = Path.Combine(hub.FullName, "test");
        Hg($"clone -U . \"{serverRepo}\"");
        using var server = ServeHg(hub.FullName, out var url);
        try
        {
            var config = Options.Create(new FwHeadlessConfig
            {
                LexboxUrl = url, LexboxUsername = "test", LexboxPassword = "test",
                ProjectStorageRoot = _folder.Parent!.FullName, MediaFileAuthority = "media.test"
            });
            var service = new SendReceiveService(config, new SafeLoggingProgress(NullLoggerFactory.Instance, new LogSanitizerService(config)));
            var project = new FwDataProject(_folder.Name, _folder.Parent.FullName);

            var refused = await service.SendReceive(project, "test", Message);

            refused.Success.Should().BeFalse();
            refused.Output.Should().Contain("newer data model");
            (await ContainsCommit()).Should().BeFalse();

            // someone who still has the old FieldWorks
            Hg($"-R \"{serverRepo}\" update {OurBranch}");
            await File.WriteAllTextAsync(Path.Combine(serverRepo, "old.txt"), "old");
            Hg($"-R \"{serverRepo}\" commit -A -u test -m \"not upgraded\"");

            // it can't finish without a real project, but it has to get as far as pulling
            var allowed = await service.SendReceive(project, "test", Message);

            allowed.Output.Should().NotContain("newer data model");
            (await HasMovedToNewerModel()).Should().BeFalse("the new commit was pulled");
        }
        finally
        {
            server.Kill(entireProcessTree: true);
            await server.WaitForExitAsync();
            hub.Delete(recursive: true);
        }
    }

    /// <summary>Otherwise, if Lexbox answers again a moment later and has nothing new, LfMergeBridge commits to the branch that they have left</summary>
    [Fact]
    public async Task SendReceive_IsRefusedOnABranchThatFieldWorksUsersLeft_WhenLexboxDoesNotAnswer()
    {
        Hg($"branch {OurBranch}");
        Commit("ours.txt", "same model");
        Hg("branch 7500002.7000073");
        Commit("theirs.txt", "upgraded");
        Hg("update 1");
        WriteFile($"{_folder.Name}.fwdata");
        var config = Options.Create(new FwHeadlessConfig
        {
            // Nothing listens on port 1
            LexboxUrl = "http://localhost:1/", LexboxUsername = "test", LexboxPassword = "test",
            ProjectStorageRoot = _folder.Parent!.FullName, MediaFileAuthority = "media.test"
        });
        var service = new SendReceiveService(config, new SafeLoggingProgress(NullLoggerFactory.Instance, new LogSanitizerService(config)));

        var refused = await service.SendReceive(new FwDataProject(_folder.Name, _folder.Parent.FullName), "test", Message);

        refused.Success.Should().BeFalse();
        refused.Output.Should().Contain("newer data model");
    }

    // Not just a folder, because Lexbox is asked over HTTP too
    internal static Process ServeHg(string folder, out string lexboxUrl, bool acceptsPushes = true)
    {
        var config = Path.Combine(folder, "hgweb.config");
        File.WriteAllText(config, $"[paths]\n/hg = {folder}/*\n[web]\npush_ssl = false\n{(acceptsPushes ? "allow_push = *\n" : "")}");
        var server = Process.Start(new ProcessStartInfo(MercurialLocation.PathToHgExecutable,
            ["serve", "--web-conf", config, "--address", "127.0.0.1", "--port", "0", "--print-url"]) { RedirectStandardOutput = true })!;
        var port = new Uri(server.StandardOutput.ReadLine() ?? throw new InvalidOperationException("hg serve didn't start")).Port;
        lexboxUrl = $"http://127.0.0.1:{port}/";
        return server;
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
