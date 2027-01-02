using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using FwDataMiniLcmBridge;
using FwDataMiniLcmBridge.Api;
using FwLiteProjectSync;
using LcmCrdt;
using Microsoft.Data.Sqlite;
using MiniLcm;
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
/// <param name="BaseSnapshotHash">Of the project's snapshot that the merge started from. Null if an older version recorded the merge.</param>
/// <param name="BaseSnapshotWriteTime">Of the same file. Can be later than <paramref name="StartedAt"/>, if the clock was ahead when it was written.</param>
/// <param name="FwDataHashBeforeSave">For a copy of the project folder that lost the times</param>
/// <param name="FwDataWasReplaced">FwData was cloned again since. If the merge isn't in hg, it's gone, and nothing that is uncommitted belongs to it.</param>
public record PendingMerge(string Id, DateTimeOffset StartedAt, DateTime FwDataWriteTimeBeforeSave, bool Sent = false, string? BaseSnapshotHash = null,
    DateTime BaseSnapshotWriteTime = default, string? FwDataHashBeforeSave = null, bool FwDataWasReplaced = false)
{
    /// <summary>The project was synced without this merge since. See <see cref="PendingMergeService.SetAside"/>.</summary>
    [JsonIgnore]
    public bool IsOutdated { get; init; }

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
public class PendingMergeService(ProjectSnapshotService projectSnapshotService, ILogger<PendingMergeService> logger)
{
    // The folder is outside of the hg repository, so deleting or cloning that keeps it
    private static string Folder(FwDataProject project) => Path.Join(project.ProjectsPath, "pending_merge");
    private static string StatePath(FwDataProject project) => Path.Join(Folder(project), "state.json");
    private static string SnapshotPath(FwDataProject project) => Path.Join(Folder(project), "snapshot.json");
    private static string SentToFieldWorksPath(FwDataProject project) => Path.Join(Folder(project), "sent_to_fieldworks.json");

    /// <summary>What FieldWorks has once this merge is finished. Call this before <see cref="Start"/>.</summary>
    public static Task WriteSentToFieldWorks(FwDataProject project, SentToFieldWorks sentToFieldWorks) => sentToFieldWorks.Write(SentToFieldWorksPath(project));

    /// <summary>
    /// Where the next merge can have its database. Deletes what is left of a merge that stopped too early to be recorded.
    /// </summary>
    public virtual string NewForkPath(FwDataProject project)
    {
        if (Exists(project)) throw new InvalidOperationException("The last merge has to be finished or given up first");
        DeleteUnrecorded(project);
        Directory.CreateDirectory(Folder(project));
        // Always the same, see CreateFork
        return ForkPath(project);
    }

    /// <summary>
    /// Deletes a merge that stopped too early to be recorded: nobody has seen anything of it. It has a copy of the whole database,
    /// and all projects share the disk.
    /// </summary>
    public virtual void DeleteUnrecorded(FwDataProject project)
    {
        if (!Directory.Exists(Folder(project))) return;
        // Not Exists: that also returns false if the disk can't be read
        if (Directory.EnumerateFiles(Folder(project), Path.GetFileName(StatePath(project))).Any()) return;
        Directory.Delete(Folder(project), recursive: true);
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
            if (await command.ExecuteScalarAsync() is 0L) return true;
            // Opening an empty file creates the tables in it
            command.CommandText = "SELECT COUNT(*) FROM ProjectData";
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
    /// <param name="lexemeForms">For the snapshot, see <see cref="ProjectSnapshot.LexemeForms"/></param>
    public virtual async Task<PendingMerge> Start(CrdtMiniLcmApi fork, FwDataMiniLcmApi fwdataApi, LexemeFormRecord lexemeForms)
    {
        var project = fwdataApi.Project;
        await projectSnapshotService.WriteProjectSnapshot(fork, SnapshotPath(project), fwdataApi, lexemeForms);
        // Some file systems keep only whole seconds, so a save right after the last write would leave the file's time as it is.
        // The time can't be set here instead: liblcm refuses to save a file whose time has changed.
        if (DateTime.UtcNow - File.GetLastWriteTimeUtc(project.FilePath) < TimeSpan.FromSeconds(2)) await Task.Delay(TimeSpan.FromSeconds(2));
        var pendingMerge = new PendingMerge(Guid.NewGuid().ToString("N")[..8], DateTimeOffset.UtcNow, File.GetLastWriteTimeUtc(project.FilePath),
            BaseSnapshotHash: await HashOf(ProjectSnapshotService.SnapshotPath(project)),
            BaseSnapshotWriteTime: File.GetLastWriteTimeUtc(ProjectSnapshotService.SnapshotPath(project)),
            FwDataHashBeforeSave: await HashOf(project.FilePath));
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

    /// <summary>Call this before cloning: afterwards, nobody could tell the clone from the project that the merge was saved to</summary>
    public virtual async Task<PendingMerge> MarkFwDataReplaced(FwDataProject project, PendingMerge pendingMerge)
    {
        pendingMerge = pendingMerge with { FwDataWasReplaced = true };
        await WriteState(project, pendingMerge);
        return pendingMerge;
    }

    private static Task WriteState(FwDataProject project, PendingMerge pendingMerge) =>
        AtomicFile.Write(StatePath(project), stream => JsonSerializer.SerializeAsync(stream, pendingMerge));

    /// <exception cref="UnreadablePendingMergeException">There is one, but nobody can tell which. It stays.</exception>
    public virtual async Task<PendingMerge?> Get(FwDataProject project)
    {
        if (!Exists(project)) return null;
        if (!File.Exists(SnapshotPath(project)))
        {
            // Finish was interrupted after its only important step
            Remove(project);
            return null;
        }
        var pendingMerge = await ReadState(project);
        return pendingMerge with { IsOutdated = await IsOutdated(project, pendingMerge) };
    }

    private static async Task<PendingMerge> ReadState(FwDataProject project)
    {
        try
        {
            await using var file = File.OpenRead(StatePath(project));
            // Without the id, the commit of any other merge would be taken for the one of this
            if (await JsonSerializer.DeserializeAsync<PendingMerge>(file) is { Id.Length: > 0 } pendingMerge) return pendingMerge;
        }
        catch (JsonException e)
        {
            throw new UnreadablePendingMergeException(e);
        }
        throw new UnreadablePendingMergeException();
    }

    /// <summary>
    /// Nothing but <see cref="Finish"/> replaces the project's snapshot while a merge is pending. If something did, it was most likely an FwHeadless
    /// from before pending merges, after a rollback. It has merged the same edits again, and more since. The snapshot of this merge would
    /// make all of that look like edits in FieldWorks, and the next merge would write it over newer edits in FW Lite.
    /// </summary>
    private static async Task<bool> IsOutdated(FwDataProject project, PendingMerge pendingMerge)
    {
        var projectSnapshot = ProjectSnapshotService.SnapshotPath(project);
        // Then this merge has the only snapshot
        if (!File.Exists(projectSnapshot)) return false;
        if (pendingMerge.BaseSnapshotHash is not null && pendingMerge.BaseSnapshotHash != await HashOf(projectSnapshot)) return true;
        // The same content can also be a new snapshot, if everything was changed back. And an older version recorded no hash.
        // In a copy of the folder that lost the times, the merge's own snapshot is too new as well, and the times say nothing.
        var writeTime = File.GetLastWriteTimeUtc(projectSnapshot);
        return writeTime > pendingMerge.StartedAt.UtcDateTime
            // Still the file that the merge started from, written while the clock was ahead. tar keeps only whole seconds.
            && pendingMerge.BaseSnapshotWriteTime - writeTime is not { Ticks: >= 0 and < TimeSpan.TicksPerSecond }
            && File.GetLastWriteTimeUtc(SnapshotPath(project)) <= pendingMerge.StartedAt.UtcDateTime;
    }

    /// <summary>
    /// Whether FwData is still as it was before this merge. Every other uncommitted change would otherwise be committed as this merge,
    /// and then the merge would seem to have reached FieldWorks.
    /// </summary>
    public static async Task<bool> WasNeverSaved(FwDataProject project, PendingMerge pendingMerge) =>
        !pendingMerge.MayBeSaved(project)
        || (pendingMerge.FwDataHashBeforeSave is not null && pendingMerge.FwDataHashBeforeSave == await HashOf(project.FilePath));

    private static async Task<string?> HashOf(string path)
    {
        if (!File.Exists(path)) return null;
        await using var file = File.OpenRead(path);
        return Convert.ToHexString(await SHA256.HashDataAsync(file));
    }

    /// <summary>
    /// Ends a merge that is outdated. Call this after a Send/Receive: FwData can still have something of the merge that was never committed,
    /// and once the record is gone, nobody would know.
    /// Nothing is deleted, because we can't know for sure what has replaced the project's snapshot.
    /// </summary>
    public virtual void SetAside(FwDataProject project, PendingMerge pendingMerge)
    {
        var folder = Path.Join(project.ProjectsPath, $"pending_merge_outdated_{pendingMerge.Id}_{Guid.NewGuid().ToString("N")[..8]}");
        Directory.Move(Folder(project), folder);
        logger.LogWarning("The project was synced without the merge {MergeId} from {StartedAt}, or an admin discarded it, so it's not finished any more. It was moved to {Folder}, " +
            "which can be deleted when the project is fine", pendingMerge.Id, pendingMerge.StartedAt, folder);
    }

    public static bool Exists(FwDataProject project) => File.Exists(StatePath(project));

    /// <summary>
    /// The merge is in hg and in the project's own database: its snapshot becomes the project's.
    /// Without the merge in that database, the next merge would take FieldWorks' changes for something that FW Lite has undone.
    /// </summary>
    public virtual void Finish(FwDataProject project)
    {
        // First, because without a snapshot the merge counts as finished
        SentToFieldWorks.Replace(project, SentToFieldWorksPath(project));
        projectSnapshotService.ReplaceProjectSnapshot(project, SnapshotPath(project));
        Remove(project);
    }

    /// <summary>
    /// The merge isn't in FwData (any more), or it is there and in hg, and in the project's new snapshot. Not for one that may be uncommitted:
    /// once the record is gone, nobody would send that. If the project's snapshot was replaced, leave it to <see cref="SetAside"/> then.
    /// </summary>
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

public class UnreadablePendingMergeException(Exception? innerException = null) : Exception(
    "The last merge isn't finished, but its record pending_merge/state.json can't be read. FieldWorks may already have that merge, so nothing was deleted. " +
    "Look for the merge's id in the log and restore the file. Or replace its content with " + GiveUp + ": the next sync then sends what the project file has of that merge, " +
    "takes FieldWorks' values of it once more, and may write them over what FW Lite users have changed in the same fields since. " +
    "Don't just delete the folder: FieldWorks might never get what wasn't sent yet", innerException)
{
    /// <summary>
    /// The record of a merge that is outdated, because no snapshot has this hash. Without any record, nothing would send
    /// what the merge has left in FwData: uncommitted changes aren't counted.
    /// </summary>
    public const string GiveUp = """{"Id":"unreadable","BaseSnapshotHash":"unknown"}""";
}
