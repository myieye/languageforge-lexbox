using System.Text.Json;
using FwDataMiniLcmBridge;
using FwLiteProjectSync;
using MiniLcm;

namespace FwHeadless.Services;

/// <summary>
/// A merge that has changes for FieldWorks and whose Send/Receive hasn't succeeded yet.
/// </summary>
/// <param name="Id">Marks the hg commit of this merge, so that a later sync can tell whether the merge got there</param>
/// <param name="FwDataWriteTimeBeforeSave">Until the fwdata file has another one, the merge isn't in it</param>
public record PendingMerge(string Id, DateTimeOffset StartedAt, DateTime FwDataWriteTimeBeforeSave)
{
    /// <summary>FieldWorks users see this in the project's history</summary>
    public string CommitMessage => $"FieldWorks Lite sync {Id}";

    /// <summary>Whether the fwdata file was written since the merge. Also true if there is no file any more: then only hg can tell.</summary>
    public bool MayBeSaved(FwDataProject project) => File.GetLastWriteTimeUtc(project.FilePath) != FwDataWriteTimeBeforeSave;
}

/// <summary>
/// Remembers a merge from just before it's saved to FwData until its Send/Receive has succeeded, together with the project snapshot
/// that belongs to it. Without that, a sync that fails or stops in between leaves FwData with FW Lite's values and a snapshot without them.
/// The next sync takes those values for edits made in FieldWorks, and writes them over newer edits in FW Lite.
/// </summary>
public class PendingMergeService(ProjectSnapshotService projectSnapshotService)
{
    // The folder is outside of the hg repository, so deleting or cloning that keeps it
    private static string Folder(FwDataProject project) => Path.Join(project.ProjectsPath, "pending_merge");
    private static string StatePath(FwDataProject project) => Path.Join(Folder(project), "state.json");
    private static string SnapshotPath(FwDataProject project) => Path.Join(Folder(project), "snapshot.json");

    /// <summary>
    /// Call this after merging and before saving FwData: if the process stops in between, the next sync can tell that nothing was saved.
    /// The other way round, it couldn't tell that something was.
    /// </summary>
    public virtual async Task<PendingMerge> Start(IMiniLcmReadApi crdtApi, FwDataProject project)
    {
        Directory.CreateDirectory(Folder(project));
        await projectSnapshotService.WriteProjectSnapshot(crdtApi, SnapshotPath(project));
        var pendingMerge = new PendingMerge(Guid.NewGuid().ToString("N")[..8], DateTimeOffset.UtcNow, File.GetLastWriteTimeUtc(project.FilePath));
        // Written last, so when it exists, the snapshot is complete
        await AtomicFile.Write(StatePath(project), stream => JsonSerializer.SerializeAsync(stream, pendingMerge));
        return pendingMerge;
    }

    public virtual async Task<PendingMerge?> Get(FwDataProject project)
    {
        if (!File.Exists(StatePath(project))) return null;
        if (!File.Exists(SnapshotPath(project)))
        {
            // Finish was interrupted after its only important step
            Remove(project);
            return null;
        }
        await using var file = File.OpenRead(StatePath(project));
        return await JsonSerializer.DeserializeAsync<PendingMerge>(file);
    }

    public static bool Exists(FwDataProject project) => File.Exists(StatePath(project));

    /// <summary>The merge is in hg: its snapshot becomes the project's</summary>
    public virtual void Finish(FwDataProject project)
    {
        projectSnapshotService.ReplaceProjectSnapshot(project, SnapshotPath(project));
        Remove(project);
    }

    /// <summary>The merge isn't in FwData (any more): the project's snapshot still fits, and the next merge starts over from it</summary>
    public virtual void Abandon(FwDataProject project) => Remove(project);

    protected virtual void Remove(FwDataProject project)
    {
        // The state goes first, because without it the rest means nothing
        File.Delete(StatePath(project));
        Directory.Delete(Folder(project), recursive: true);
    }
}
