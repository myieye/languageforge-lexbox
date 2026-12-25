using Chorus.VcsDrivers.Mercurial;
using FwHeadless.Services;
using SIL.Progress;

namespace Testing.FwHeadless.Services;

/// <summary>Uses the real hg in a local repository, with the folders the way a Send/Receive leaves them</summary>
public class RemoveDeletedSettingsTests : IAsyncLifetime
{
    private const string Kept = "Dictionary/Root.fwdictconfig";
    private const string Deleted = "ReversalIndex/Wörter {0}.fwdictconfig";
    private readonly DirectoryInfo _folder = Directory.CreateTempSubdirectory("deleted-settings-test-");

    public async Task InitializeAsync()
    {
        await SendReceiveHelpers.InitRepo(_folder.FullName);
        await AddTracked(Kept);
        await AddTracked(Deleted);
        Commit("settings");
    }

    public Task DisposeAsync()
    {
        _folder.Delete(recursive: true);
        return Task.CompletedTask;
    }

    [Fact]
    public async Task RemovesWhatACommitDeleted_AndNothingElse()
    {
        DeleteTracked(Deleted);
        string[] others = ["WritingSystemStore/xyz.ldml", "SharedSettings/project.plsx", "test.fwdata", "fw.bak"];
        foreach (var other in others) await Write(other);
        // e.g. a kind of file that is never sent
        await Write("ConfigurationSettings/neverTracked.fwdictconfig");
        var progress = new StringBuilderProgress();

        await SendReceiveHelpers.RemoveDeletedSettings(_folder.FullName, progress);

        Settings().Should().BeEquivalentTo(Kept, "neverTracked.fwdictconfig");
        others.Should().OnlyContain(other => File.Exists(PathOf(other)));
        progress.Text.Should().Contain($"Removed ConfigurationSettings/{Deleted}");
        progress.Text.Should().NotContain("Couldn't");
    }

    [Fact]
    public async Task RemovesTheLastOne()
    {
        DeleteTracked(Deleted);
        DeleteTracked(Kept);

        await Remove();

        Settings().Should().BeEmpty();
    }

    [Fact]
    public async Task KeepsWhatWasDeletedInOtherFolders()
    {
        const string ws = "WritingSystemStore/xyz.ldml";
        await Write(ws);
        await Write($"CachedSettings/{ws}");
        Commit("writing system");
        File.Delete(PathOf($"CachedSettings/{ws}"));
        Commit("deleted a writing system");
        DeleteTracked(Deleted);

        await Remove();

        File.Exists(PathOf(ws)).Should().BeTrue();
        Settings().Should().Equal(Kept);
    }

    [Fact]
    public async Task KeepsWhatWasAddedAgain()
    {
        DeleteTracked(Deleted);
        await AddTracked(Deleted);
        Commit("added again");

        await Remove();

        Settings().Should().BeEquivalentTo(Kept, Deleted);
    }

    [Fact]
    public async Task LooksAtTheCommit_NotAtTheCopiesOfAnInterruptedSendReceive()
    {
        // It deletes CachedSettings and copies everything back before it commits
        File.Delete(PathOf(Tracked(Kept)));
        await Remove();
        Settings().Should().BeEquivalentTo(Kept, Deleted);

        await Write(Tracked(Kept));
        DeleteTracked(Deleted);
        await Write(Tracked(Deleted));
        Hg("add CachedSettings");
        await Remove();
        Settings().Should().Equal(Kept);
    }

    [Fact]
    public async Task IgnoresADeletionThatIsntPartOfTheCurrentCommit()
    {
        const string later = "Dictionary/Later.fwdictconfig";
        await AddTracked(later);
        Commit("added later");
        DeleteTracked(later);
        // e.g. rolled back
        Hg("update 0");

        await Remove();
        Settings().Should().BeEquivalentTo(Kept, Deleted, later);

        Hg("update tip");
        await Remove();
        Settings().Should().BeEquivalentTo(Kept, Deleted);
    }

    [Fact]
    public async Task WaitsForAnInterruptedMerge()
    {
        DeleteTracked(Deleted);
        Hg("update 0");
        await Write("theirs.txt");
        Commit("theirs");
        Hg("update 1");
        Hg("merge");

        await Remove();
        Settings().Should().BeEquivalentTo(Kept, Deleted);

        Hg("commit -u test -m merged");
        await Remove();
        Settings().Should().Equal(Kept);
    }

    [Fact]
    public async Task KeepsANameThatDiffersOnlyInCase()
    {
        DeleteTracked(Kept);
        await Write(Tracked(Kept.ToLowerInvariant()));
        Commit("renamed");

        await Remove();

        Settings().Should().BeEquivalentTo(Kept, Deleted);
    }

    /// <summary>Windows can't check out two names that differ only in case, so nobody there could Send/Receive any more</summary>
    [Fact]
    public async Task RemovesANameThatDiffersOnlyInCase_WhenTheOtherOneIsThereToo()
    {
        var renamed = Kept.Replace("Root", "root");
        DeleteTracked(Kept);
        await AddTracked(renamed);
        Commit("added with other case");

        await Remove();

        var left = Settings().Should().ContainSingle(file => file.Equals(Kept, StringComparison.OrdinalIgnoreCase)).Subject;
        (await File.ReadAllTextAsync(PathOf($"ConfigurationSettings/{left}"))).Should().Contain(renamed);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task KeepsEverythingWithoutAWorkingRepository(bool broken)
    {
        DeleteTracked(Deleted);
        if (broken) await File.WriteAllTextAsync(PathOf(".hg/requires"), "nonsense");
        else Directory.Move(PathOf(".hg"), PathOf("hg-gone"));

        await Remove();

        Settings().Should().BeEquivalentTo(Kept, Deleted);
    }

    private Task Remove() => SendReceiveHelpers.RemoveDeletedSettings(_folder.FullName);

    private string PathOf(string file) => Path.Combine(_folder.FullName, file);

    private static string Tracked(string file) => $"CachedSettings/ConfigurationSettings/{file}";

    private async Task Write(string file)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(PathOf(file))!);
        await File.WriteAllTextAsync(PathOf(file), file);
    }

    private async Task AddTracked(string file)
    {
        await Write(Tracked(file));
        await Write($"ConfigurationSettings/{file}");
    }

    /// <summary>A FieldWorks user deleted it, and a Send/Receive brought the deletion</summary>
    private void DeleteTracked(string file)
    {
        File.Delete(PathOf(Tracked(file)));
        Commit($"deleted {file}");
    }

    private string[] Settings()
    {
        var folder = PathOf("ConfigurationSettings");
        return [.. Directory.GetFiles(folder, "*", SearchOption.AllDirectories).Select(file => Path.GetRelativePath(folder, file).Replace('\\', '/'))];
    }

    private void Commit(string message) => Hg($"commit -A -u test -m \"{message}\" -X ConfigurationSettings -X WritingSystemStore");

    private void Hg(string arguments)
    {
        var result = HgRunner.Run($"hg {arguments}", _folder.FullName, 60, new NullProgress());
        result.ExitCode.Should().Be(0, result.StandardError + result.StandardOutput);
    }
}
