using Chorus.VcsDrivers.Mercurial;
using SIL.Progress;

namespace SyncChecks.Simulator;

/// <summary>What a reviewer tried to make the server delete a setting that somebody still wants, or keep one that it shouldn't.</summary>
public class StrayReviewTests : IAsyncLifetime
{
    private const string Folder = "ConfigurationSettings/ReversalIndex";
    private Simulation _simulation = null!;
    private FwLiteUser _fwLite = null!;
    private FlexUser _flex = null!;
    private int _sense;

    public async Task InitializeAsync()
    {
        _simulation = await Simulation.Start();
        _fwLite = await _simulation.AddFwLiteUser("fwlite");
        _flex = await _simulation.AddFlexUser("flex");
    }

    public async Task DisposeAsync() => await _simulation.DisposeAsync();

    [Theory]
    [InlineData("Nandu ete (copie 2).fwdictconfig")]
    [InlineData("Ñandú – été.fwdictconfig")]
    [InlineData("Ne\u0301e.fwdictconfig")]
    [InlineData("a 'b' [c] {d} %e.fwdictconfig")]
    [InlineData("དབུས་ 語.fwdictconfig")]
    public async Task DeletedAndCreatedAgain(string name)
    {
        var file = $"{Folder}/{name}";
        await Send(_flex, file, "first");
        await ServerSync();
        Hub(file).Should().Be("first");

        await Delete(_flex, file);
        await ServerSync();
        await ServerSync();
        Hub(file).Should().BeNull();
        OnServer(file).Should().BeNull();

        await Send(_flex, file, "second");
        await ServerSync();
        await ServerSync();
        Hub(file).Should().Be("second");
        OnServer(file).Should().Be("second");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task DeletedAndCreatedAgain_WhileTheServerHasTheOldOne(bool duringTheMerge)
    {
        var file = $"{Folder}/again.fwdictconfig";
        await Send(_flex, file, "first");
        await ServerSync();
        await Delete(_flex, file);
        await ServerSync(); // leaves the old copy, or has just removed it
        if (duringTheMerge) _simulation.Server.SendReceives.BeforeNextSendReceive(() => Send(_flex, file, "second"));
        else await Send(_flex, file, "second");
        await ServerSync();
        await ServerSync();
        Hub(file).Should().Be("second");
        OnServer(file).Should().Be("second");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task OneDeletesAndOneEdits(bool serverInBetween)
    {
        var file = $"{Folder}/both.fwdictconfig";
        await Send(_flex, file, "first");
        await ServerSync();
        var other = await _simulation.AddFlexUser("other");
        Write(other.Folder, file, "edited");
        await other.CommitBeforePulling();
        await Delete(_flex, file);
        if (serverInBetween)
        {
            await ServerSync();
            await ServerSync();
            Hub(file).Should().BeNull();
        }
        await other.SendReceive();
        _simulation.HgHub.Merges(SimulatedProject.Code).Should().NotBeEmpty();
        Hub(file).Should().Be("edited");
        await ServerSync();
        await ServerSync();
        Hub(file).Should().Be("edited");
        OnServer(file).Should().Be("edited");
    }

    [Theory]
    [InlineData(CrashPoint.Pulled)]
    [InlineData(CrashPoint.Synced)]
    [InlineData(CrashPoint.Sent)]
    public async Task TheServerIsKilled(CrashPoint point)
    {
        var deleted = $"{Folder}/deleted.fwdictconfig";
        var added = $"{Folder}/added.fwdictconfig";
        await Send(_flex, deleted, "first");
        await ServerSync();
        Write(_flex.Folder, added, "new");
        await Delete(_flex, deleted);
        await _fwLite.SetGloss(0, _sense++ % 3, $"from FwLite {_sense}");
        await _fwLite.Sync();
        await _simulation.CrashDuringMerge(point);
        await ServerSync();
        await ServerSync();
        Hub(deleted).Should().BeNull();
        Hub(added).Should().Be("new");
        OnServer(added).Should().Be("new");
    }

    /// <summary>Two names that differ only in case can't be checked out on Windows, so nobody there could use the project</summary>
    [Fact]
    public async Task DeletedAndCreatedAgainWithOtherCase()
    {
        var file = $"{Folder}/Mine.fwdictconfig";
        var renamed = $"{Folder}/mine.fwdictconfig";
        await Send(_flex, file, "first");
        await ServerSync();
        await Delete(_flex, file);
        await Send(_flex, renamed, "second");
        await ServerSync();
        await ServerSync();
        Hub(renamed).Should().Be("second");
        Hub(file).Should().BeNull();
    }

    private async Task Send(FlexUser user, string file, string text)
    {
        Write(user.Folder, file, text);
        await user.SendReceive();
        Hub(file).Should().Be(text);
    }

    private async Task Delete(FlexUser user, string file)
    {
        File.Delete(Path.Combine(user.Folder, file));
        await user.SendReceive();
        Hub(file).Should().BeNull();
    }

    private async Task ServerSync()
    {
        await _fwLite.SetGloss(0, _sense++ % 3, $"from FwLite {_sense}");
        await _fwLite.Sync();
        var commits = _simulation.HgHub.CountCommits(SimulatedProject.Code);
        (await _simulation.Server.Merge()).Error.Should().BeNull();
        _simulation.HgHub.CountCommits(SimulatedProject.Code).Should().BeGreaterThan(commits);
    }

    private string? OnServer(string file)
    {
        var path = Path.Combine(_simulation.Server.FlexFolder, file);
        return File.Exists(path) ? File.ReadAllText(path).Trim() : null;
    }

    private string? Hub(string file)
    {
        var head = _simulation.HgHub.Heads(SimulatedProject.Code).Should().ContainSingle().Subject;
        var result = HgRunner.Run($"hg cat -r {head} \"path:CachedSettings/{file}\"", _simulation.HgHub.RepositoryFolder(SimulatedProject.Code), 60, new NullProgress());
        return result.ExitCode == 0 ? result.StandardOutput.Trim() : null;
    }

    private static void Write(string folder, string file, string text)
    {
        var path = Path.Combine(folder, file);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text + "\n");
    }
}
