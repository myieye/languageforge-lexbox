using FwDataMiniLcmBridge;
using SyncChecks.Projects;
using SyncChecks.RawFwData;
using Xunit.Abstractions;

namespace SyncChecks.Replay;

/// <summary>Writes the list of commits that <see cref="RevisionPairs"/> chooses from. Run it again after changing <see cref="ChangeKinds"/>, or when FwLite starts to support something.</summary>
public class HistorySurvey(ITestOutputHelper output)
{
    /// <summary>Set it to the file to write. Takes up to 45 minutes.</summary>
    public const string OutputVariable = "SYNC_CHECKS_SURVEY";

    [Fact]
    public async Task WriteCommitList()
    {
        if (Environment.GetEnvironmentVariable(OutputVariable) is not { Length: > 0 } outputPath)
        {
            output.WriteLine($"Skipped: {OutputVariable} isn't set");
            return;
        }
        var history = new ProjectHistory(await SeedProject.Elawa.GetRepository());
        var commits = history.Commits().ToArray();
        var lines = new string?[commits.Length];
        // Neighbours stay together, so that most files are built and read only once
        var chunks = Enumerable.Range(0, commits.Length).Chunk(50);
        await Parallel.ForEachAsync(chunks, new ParallelOptions { MaxDegreeOfParallelism = 3 }, (chunk, _) =>
        {
            var last = (Revision: "", Project: (RawProject?)null);
            foreach (var i in chunk)
            {
                var (parent, commit) = commits[i];
                var before = last.Revision == parent ? last.Project! : Read(history, parent);
                var after = Read(history, commit);
                last = (commit, after);
                var kinds = ChangeKinds.Between(before, after).Where(IsNotBacklog).ToArray();
                if (kinds.Length > 0) lines[i] = $"{parent}\t{commit}\t{string.Join(", ", kinds)}";
            }
            return ValueTask.CompletedTask;
        });
        await File.WriteAllLinesAsync(outputPath, lines.OfType<string>());
    }

    // Leaves out most of the list, and nothing that a commit is chosen for
    private static bool IsNotBacklog(string kind) => FwLiteSupport.Of(ChangeKinds.Subject(kind)) != Support.Backlog;

    private static RawProject Read(ProjectHistory history, string revision)
    {
        var folder = Path.Combine(TestData.WorkspacesFolder, Guid.NewGuid().ToString("N"));
        var project = new FwDataProject("survey", folder);
        history.CheckOut(revision, project);
        try
        {
            return RawProject.Load(project);
        }
        finally
        {
            Directory.Delete(folder, true);
        }
    }
}
