using Chorus.VcsDrivers.Mercurial;
using FwHeadless.Services;
using SIL.Progress;

namespace Testing.FwHeadless.Services;

/// <summary>Uses the real hg in local repositories</summary>
public class SharedHeadsTests : IAsyncLifetime
{
    private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("shared-heads-test-");
    private string Lexbox => Path.Combine(_root.FullName, "lexbox");
    private string Local => Path.Combine(_root.FullName, "local");
    private string Backup => Path.Combine(_root.FullName, "backup");

    public async Task InitializeAsync()
    {
        await SendReceiveHelpers.InitRepo(Lexbox);
        Commit(Lexbox, "start");
        Hg(_root.FullName, "clone lexbox backup");
        Commit(Lexbox, "newer");
        Hg(_root.FullName, "clone lexbox local");
    }

    public Task DisposeAsync()
    {
        _root.Delete(recursive: true);
        return Task.CompletedTask;
    }

    private static string Hg(string folder, string arguments)
    {
        var result = HgRunner.Run($"hg {arguments}", folder, 60, new NullProgress());
        result.ExitCode.Should().Be(0, result.StandardError + result.StandardOutput);
        return result.StandardOutput;
    }

    private static void Commit(string folder, string file)
    {
        File.WriteAllText(Path.Combine(folder, file), file);
        Hg(folder, $"add {file}");
        Hg(folder, $"commit -u test -m {file}");
    }

    [Fact]
    public async Task ABackup_BuildsOnTheLastCommit_OnlyIfItHasIt()
    {
        var heads = await SendReceiveHelpers.GetSharedHeads(Local);

        heads.Should().ContainSingle().Which.Should().HaveLength(40);
        (await SendReceiveHelpers.BuildsOn(Lexbox, heads)).Should().BeTrue();
        (await SendReceiveHelpers.BuildsOn(Backup, heads)).Should().BeFalse("it doesn't know that commit");
        Commit(Backup, "more");
        (await SendReceiveHelpers.BuildsOn(Backup, heads)).Should().BeFalse();

        Hg(Backup, "pull ../lexbox");
        (await SendReceiveHelpers.BuildsOn(Backup, heads)).Should().BeFalse("it isn't in what is checked out");
        Hg(Backup, "merge");
        Hg(Backup, "commit -u test -m merge");
        (await SendReceiveHelpers.BuildsOn(Backup, heads)).Should().BeTrue();
    }

    [Fact]
    public async Task ACommitThatWasNeverPushed_IsNotExpectedInABackup()
    {
        var heads = await SendReceiveHelpers.GetSharedHeads(Local);
        Commit(Local, "ours");
        (await SendReceiveHelpers.GetSharedHeads(Local)).Should().Equal(heads);

        Hg(Local, "push ../lexbox");
        (await SendReceiveHelpers.GetSharedHeads(Local)).Should().NotEqual(heads);
    }

    [Fact]
    public async Task AllHeads_AreNeeded()
    {
        Commit(Backup, "other");
        Hg(Backup, "push ../lexbox --force");
        Hg(Local, "pull ../lexbox");
        Hg(Local, "merge");
        Hg(Local, "commit -u test -m merge");

        var heads = await SendReceiveHelpers.GetSharedHeads(Local);
        heads.Should().HaveCount(2);
        (await SendReceiveHelpers.BuildsOn(Local, heads)).Should().BeTrue();
        (await SendReceiveHelpers.BuildsOn(Backup, heads)).Should().BeFalse();
    }

    [Fact]
    public async Task UnknownCommits_AreNeverThere()
    {
        (await SendReceiveHelpers.BuildsOn(Local, [])).Should().BeFalse();
        await FluentActions.Awaiting(() => SendReceiveHelpers.GetSharedHeads(_root.FullName)).Should().ThrowAsync<InvalidOperationException>();
    }
}
