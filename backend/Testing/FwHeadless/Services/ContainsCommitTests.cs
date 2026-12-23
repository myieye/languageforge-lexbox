using Chorus.VcsDrivers.Mercurial;
using FwHeadless.Services;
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

    [Fact]
    public async Task ThrowsWhenItCantTell()
    {
        var act = () => SendReceiveHelpers.ContainsCommit(Path.GetTempPath(), Message);

        await act.Should().ThrowAsync<InvalidOperationException>();
    }
}
