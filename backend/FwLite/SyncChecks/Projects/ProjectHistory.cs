using FwDataMiniLcmBridge;
using FwHeadless.Services;
using FwLiteProjectSync.Tests.Fixtures;
using SIL.Progress;

namespace SyncChecks.Projects;

/// <summary>Builds the .fwdata file of any commit in a FLEx project's Mercurial repository.</summary>
public class ProjectHistory(string repository)
{
    // FLEx Bridge keeps the model version and custom fields of the project it is building in static state
    private static readonly Lock ReassembleLock = new();

    /// <summary>Writes the project as it was at <paramref name="revision"/>, without media files.</summary>
    public void CheckOut(string revision, FwDataProject project)
    {
        MercurialTestHelper.HgArchive(repository, revision, project.ProjectFolder, exclude: "LinkedFiles");
        lock (ReassembleLock)
        {
            FlexBridgeMetadataCache.Reset();
            LfMergeBridge.LfMergeBridge.ReassembleFwdataFile(new NullProgress(), false, project.FilePath);
        }
    }

    /// <summary>Every commit that has project data and its first parent, oldest first.</summary>
    public IEnumerable<(string Parent, string Commit)> Commits() =>
        MercurialTestHelper.HgLog(repository, "1:tip", "{p1node|short} {node|short}\\n")
            .Split('\n', StringSplitOptions.RemoveEmptyEntries)
            .Select(line => line.Split(' '))
            .Select(ids => (ids[0], ids[1]))
            // The first commit after the empty one brings in the whole project
            .Skip(1);
}
