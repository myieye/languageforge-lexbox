using System.Text.Json;
using FwDataMiniLcmBridge;
using FwDataMiniLcmBridge.Api;
using FwLiteProjectSync;
using LcmCrdt;
using Microsoft.Data.Sqlite;
using SQLitePCL;

namespace FwHeadless.Services;

/// <summary>
/// A merge that hasn't reached both FieldWorks and Lexbox yet.
/// </summary>
/// <param name="Id">Marks the hg commit of this merge, so that a later sync can tell whether the merge got there</param>
/// <param name="FwDataWriteTimeBeforeSave">Until the fwdata file has another one, the merge isn't in it</param>
/// <param name="Sent">
/// FieldWorks has everything. From then on the merge must be finished: FW Lite users may already have it, and doing it again
/// would write FieldWorks' values over what they have changed since.
/// </param>
public record PendingMerge(string Id, DateTimeOffset StartedAt, DateTime FwDataWriteTimeBeforeSave, bool Sent = false)
{
    /// <summary>FieldWorks users see this in the project's history</summary>
    public string CommitMessage => $"FieldWorks Lite sync {Id}";

    /// <summary>Whether the fwdata file was written since the merge. Also true if there is no file any more: then only hg can tell.</summary>
    public bool MayBeSaved(FwDataProject project) => File.GetLastWriteTimeUtc(project.FilePath) != FwDataWriteTimeBeforeSave;
}

/// <summary>
/// Remembers a merge from just before it's saved to FwData until everyone can get it, together with the database it was made in and
/// the project snapshot that belongs to it. Without that, a sync that fails or stops in between leaves FwData with FW Lite's values and a snapshot without them.
/// The next sync takes those values for edits made in FieldWorks, and writes them over newer edits in FW Lite.
/// </summary>
public class PendingMergeService(ProjectSnapshotService projectSnapshotService)
{
    // The folder is outside of the hg repository, so deleting or cloning that keeps it
    private static string Folder(FwDataProject project) => Path.Join(project.ProjectsPath, "pending_merge");
    private static string StatePath(FwDataProject project) => Path.Join(Folder(project), "state.json");
    private static string SnapshotPath(FwDataProject project) => Path.Join(Folder(project), "snapshot.json");

    /// <summary>
    /// Where the next merge can have its database. Deletes what is left of a merge that stopped too early to be recorded: nobody has seen
    /// anything of it. Until then it's there for debugging.
    /// </summary>
    public virtual string NewForkPath(FwDataProject project)
    {
        if (Exists(project)) throw new InvalidOperationException("The last merge has to be finished or given up first");
        if (Directory.Exists(Folder(project))) Directory.Delete(Folder(project), recursive: true);
        Directory.CreateDirectory(Folder(project));
        // Always the same, see CreateFork
        return ForkPath(project);
    }

    public static string ForkPath(FwDataProject project) => Path.Join(Folder(project), "fork.sqlite");

    /// <summary>
    /// Whether the fork of a pending merge is missing or damaged. False if in doubt, because an admin is then told to delete it,
    /// and it may be the only place that has the merge.
    /// </summary>
    public static async Task<bool> IsForkLost(FwDataProject project)
    {
        if (!File.Exists(ForkPath(project))) return true;
        try
        {
            await using var connection = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = ForkPath(project), Pooling = false }.ConnectionString);
            await connection.OpenAsync();
            await using var command = connection.CreateCommand();
            command.CommandText = "PRAGMA quick_check(1)";
            if (await command.ExecuteScalarAsync() is not "ok") return true;
            // An empty file is a valid database
            command.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE name = 'ProjectData'";
            return await command.ExecuteScalarAsync() is 0L;
        }
        catch (SqliteException e)
        {
            return e.SqliteErrorCode is raw.SQLITE_CORRUPT or raw.SQLITE_NOTADB;
        }
    }

    /// <summary>
    /// Call this after merging and before saving FwData: if the process stops in between, the next sync can tell that nothing was saved.
    /// The other way round, it couldn't tell that something was.
    /// </summary>
    /// <param name="fork">The database with the merge. Must not have been synced with Lexbox since: the snapshot is taken from it, and may only have what was merged.</param>
    public virtual async Task<PendingMerge> Start(CrdtMiniLcmApi fork, FwDataMiniLcmApi fwdataApi)
    {
        var project = fwdataApi.Project;
        await projectSnapshotService.WriteProjectSnapshot(fork, SnapshotPath(project), fwdataApi);
        // Some file systems keep only whole seconds, so a save right after the last write would leave the file's time as it is.
        // The time can't be set here instead: liblcm refuses to save a file whose time has changed.
        if (DateTime.UtcNow - File.GetLastWriteTimeUtc(project.FilePath) < TimeSpan.FromSeconds(2)) await Task.Delay(TimeSpan.FromSeconds(2));
        var pendingMerge = new PendingMerge(Guid.NewGuid().ToString("N")[..8], DateTimeOffset.UtcNow, File.GetLastWriteTimeUtc(project.FilePath));
        // Written last, so when it exists, the snapshot is complete
        await WriteState(project, pendingMerge);
        return pendingMerge;
    }

    /// <summary>FieldWorks has the merge, or the merge has nothing for it</summary>
    public virtual async Task<PendingMerge> MarkSent(FwDataProject project, PendingMerge pendingMerge)
    {
        pendingMerge = pendingMerge with { Sent = true };
        await WriteState(project, pendingMerge);
        return pendingMerge;
    }

    private static Task WriteState(FwDataProject project, PendingMerge pendingMerge) =>
        AtomicFile.Write(StatePath(project), stream => JsonSerializer.SerializeAsync(stream, pendingMerge));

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

    /// <summary>
    /// The merge is in hg and in the project's own database: its snapshot becomes the project's.
    /// Without the merge in that database, the next merge would take FieldWorks' changes for something that FW Lite has undone.
    /// </summary>
    public virtual void Finish(FwDataProject project)
    {
        projectSnapshotService.ReplaceProjectSnapshot(project, SnapshotPath(project));
        Remove(project);
    }

    /// <summary>The merge isn't in FwData (any more): the project's snapshot still fits, and the next merge starts over from it</summary>
    public virtual void Abandon(FwDataProject project) => Remove(project);

    protected virtual void Remove(FwDataProject project)
    {
        // Already removed, for example by Get after a sync that stopped at its very end
        if (!Directory.Exists(Folder(project))) return;
        // The state goes first, because without it the rest means nothing
        File.Delete(StatePath(project));
        Directory.Delete(Folder(project), recursive: true);
    }
}
