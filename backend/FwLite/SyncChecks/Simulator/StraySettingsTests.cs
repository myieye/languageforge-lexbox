using Chorus.VcsDrivers.Mercurial;
using SIL.Progress;

namespace SyncChecks.Simulator;

/// <summary>Settings that a FLEx user deletes have to stay deleted, whatever FwHeadless still has of them (#2506).</summary>
public class StraySettingsTests : IAsyncLifetime
{
    private const string Deleted = "ConfigurationSettings/ReversalIndex/deletedOverrides.css";
    private const string Kept = "ConfigurationSettings/Dictionary/keptOverrides.css";
    private const string Added = "ConfigurationSettings/Dictionary/addedOverrides.css";
    private Simulation _simulation = null!;
    private FwLiteUser _fwLite = null!;
    private FlexUser _flex = null!;

    public async Task InitializeAsync()
    {
        _simulation = await Simulation.Start();
        _fwLite = await _simulation.AddFwLiteUser("fwlite");
        _flex = await _simulation.AddFlexUser("flex");
        Write(_flex.Folder, Deleted);
        Write(_flex.Folder, Kept);
        await _flex.SendReceive();
        (await _simulation.Server.Merge()).Error.Should().BeNull();
        File.Exists(Path.Combine(_simulation.Server.FlexFolder, Deleted)).Should().BeTrue("the server needs a copy");
        InHub(Deleted).Should().BeTrue();
    }

    public async Task DisposeAsync() => await _simulation.DisposeAsync();

    [Fact]
    public async Task DeletedInFlex_StaysDeleted()
    {
        File.Delete(Path.Combine(_flex.Folder, Deleted));
        Write(_flex.Folder, Added);
        await _flex.SendReceive();
        InHub(Deleted).Should().BeFalse("FLEx has to have sent the deletion");
        var stray = "WritingSystemStore/xyz.ldml.stray";
        Write(_simulation.Server.FlexFolder, stray);

        for (var sense = 0; sense < 2; sense++)
        {
            // Gives the server something to send
            await _fwLite.SetGloss(0, sense, "from FwLite");
            await _fwLite.Sync();
            var commits = _simulation.HgHub.CountCommits(SimulatedProject.Code);
            (await _simulation.Server.Merge()).Error.Should().BeNull();
            _simulation.HgHub.CountCommits(SimulatedProject.Code).Should().BeGreaterThan(commits);

            InHub(Deleted).Should().BeFalse($"it was deleted, sync {sense}");
            InHub(Kept).Should().BeTrue();
            InHub(Added).Should().BeTrue();
        }
        File.Exists(Path.Combine(_simulation.Server.FlexFolder, stray)).Should().BeTrue();
        File.Exists(Path.Combine(_simulation.Server.FlexFolder, Kept)).Should().BeTrue();
        await _flex.SendReceive();
        File.Exists(Path.Combine(_flex.Folder, Deleted)).Should().BeFalse();

        // Whoever adds it again keeps it
        Write(_flex.Folder, Deleted);
        await _flex.SendReceive();
        await _fwLite.SetGloss(0, 2, "from FwLite");
        await _fwLite.Sync();
        (await _simulation.Server.Merge()).Error.Should().BeNull();
        InHub(Deleted).Should().BeTrue();
    }

    [Fact]
    public async Task DeletedInFlexDuringAMerge_StaysDeleted()
    {
        _simulation.Server.SendReceives.BeforeNextSendReceive(async () =>
        {
            File.Delete(Path.Combine(_flex.Folder, Deleted));
            _flex.Edit(cache => cache.SetGloss(1, 1, "from FLEx"));
            await _flex.SendReceive();
        });
        for (var sense = 0; sense < 2; sense++)
        {
            await _fwLite.SetGloss(0, sense, "from FwLite");
            await _fwLite.Sync();
            (await _simulation.Server.Merge()).Error.Should().BeNull();
            InHub(Deleted).Should().BeFalse($"it was deleted, sync {sense}");
        }
        _simulation.HgHub.Merges(SimulatedProject.Code).Should().NotBeEmpty("the scenario needs a merge");
        InHub(Kept).Should().BeTrue();
    }

    private bool InHub(string file)
    {
        var head = _simulation.HgHub.Heads(SimulatedProject.Code).Should().ContainSingle().Subject;
        return HgRunner.Run($"hg files -r {head} -T \"{{path}}\\n\"", _simulation.HgHub.RepositoryFolder(SimulatedProject.Code), 60, new NullProgress())
            .StandardOutput.Split('\n').Contains("CachedSettings/" + file);
    }

    private static void Write(string folder, string file)
    {
        var path = Path.Combine(folder, file);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, $".entry {{ color: red; }} /* {file} */\n");
    }
}
