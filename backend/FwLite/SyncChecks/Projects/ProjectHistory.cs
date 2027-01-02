using FwDataMiniLcmBridge;
using FwHeadless.Services;
using FwLiteProjectSync.Tests.Fixtures;
using SIL.Progress;

namespace SyncChecks.Projects;

/// <summary>Builds the .fwdata file of any commit in a FLEx project's Mercurial repository.</summary>
public class ProjectHistory(string repository)
{
    // FLEx Bridge keeps the model version and custom fields of the project it is building in static state
    public static readonly Lock FlexBridgeLock = new();

    /// <summary>Writes the project as it was at <paramref name="revision"/>, without media files.</summary>
    public void CheckOut(string revision, FwDataProject project)
    {
        MercurialTestHelper.HgArchive(repository, revision, project.ProjectFolder, exclude: "LinkedFiles");
        lock (FlexBridgeLock)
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

    /// <summary>
    /// The longest line of commits up to the newest one, oldest first, in which each commit has the one before it as a parent.
    /// Somebody who sends and receives now and then sees a project change like this.
    /// </summary>
    public IReadOnlyList<string> LongestLine()
    {
        var best = new Dictionary<string, (int Length, string? Parent)>();
        var last = "";
        // Without the empty commit that every project starts with
        foreach (var line in MercurialTestHelper.HgLog(repository, "1:tip", "{node|short} {p1node|short} {p2node|short}\\n").Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            var ids = line.Split(' ');
            last = ids[0];
            var parent = ids[1..].Where(best.ContainsKey).MaxBy(p => best[p].Length);
            best[last] = (parent is null ? 1 : best[parent].Length + 1, parent);
        }
        var commits = new List<string>();
        for (var commit = last; commit is not null; commit = best[commit].Parent) commits.Add(commit);
        commits.Reverse();
        return commits;
    }

    /// <summary>The merges that Chorus made when two users had worked at once, oldest first, each with its nearest common ancestor.</summary>
    public IReadOnlyList<RealMerge> Merges()
    {
        var ancestors = new Dictionary<string, HashSet<string>>();
        var order = new Dictionary<string, int>();
        var merges = new List<RealMerge>();
        foreach (var line in MercurialTestHelper.HgLog(repository, "1:tip", "{node|short} {p1node|short} {p2node|short}\\n").Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            var ids = line.Split(' ');
            order.Add(ids[0], order.Count);
            var parents = ids[1..].Where(ancestors.ContainsKey).ToArray();
            ancestors.Add(ids[0], [ids[0], .. parents.SelectMany(p => ancestors[p])]);
            if (parents is not [var first, var second]) continue;
            merges.Add(new(ids[0], ancestors[first].Intersect(ancestors[second]).MaxBy(id => order[id])!, first, second));
        }
        return merges;
    }
}

/// <param name="Ancestor">What both sides started from</param>
/// <param name="First">The commit of whoever merged</param>
/// <param name="Second">The commit that was there already</param>
public record RealMerge(string Merge, string Ancestor, string First, string Second);
