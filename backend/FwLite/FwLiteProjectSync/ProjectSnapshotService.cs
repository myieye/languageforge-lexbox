using SIL.Harmony.Config;
using System.Text.Json;
using FwDataMiniLcmBridge;
using FwDataMiniLcmBridge.Api;
using LcmCrdt;
using Microsoft.Extensions.Options;
using MiniLcm;
using SIL.Harmony;

namespace FwLiteProjectSync;

public class ProjectSnapshotService(IOptions<HarmonyConfig> harmonyConfig)
{
    public virtual async Task<ProjectSnapshot?> GetProjectSnapshot(FwDataProject project)
    {
        var snapshotPath = SnapshotPath(project);
        if (!File.Exists(snapshotPath)) return null;
        await using var file = File.OpenRead(snapshotPath);
        // harmonyConfig's options are fine for reading even though they "exclude" [MiniLcmInternal] members:
        // the modifier only nulls the getter (the write side), so deserialization still populates those
        // members (Order, entity Ids) via their setters. See SaveProjectSnapshot for why they're written.
        return await JsonSerializer.DeserializeAsync<ProjectSnapshot>(file, harmonyConfig.Value.JsonSerializerOptions);
    }

    public virtual async Task RegenerateProjectSnapshot(IMiniLcmReadApi crdtApi, FwDataProject project, bool keepBackup, LexemeFormRecord? lexemeForms = null)
    {
        await SaveProjectSnapshot(project, await TakeProjectSnapshot(crdtApi, lexemeForms), keepBackup);
    }

    /// <summary>
    /// Writes a snapshot that isn't the project's yet, see <see cref="ReplaceProjectSnapshot"/>
    /// </summary>
    /// <param name="fwDataApi">Has just been synced with <paramref name="crdtApi"/></param>
    public async Task WriteProjectSnapshot(IMiniLcmReadApi crdtApi, string path, FwDataMiniLcmApi fwDataApi, LexemeFormRecord lexemeForms)
    {
        var snapshot = await TakeProjectSnapshot(crdtApi, lexemeForms);
        await UnresolvedMedia.UseFwDataValues(snapshot.Entries, fwDataApi);
        await WriteProjectSnapshot(path, snapshot);
    }

    /// <summary>
    /// Moves a snapshot written by <see cref="WriteProjectSnapshot(IMiniLcmReadApi, string, FwDataMiniLcmApi, LexemeFormRecord)"/> into place
    /// </summary>
    public void ReplaceProjectSnapshot(FwDataProject project, string newSnapshotPath)
    {
        File.Move(newSnapshotPath, SnapshotPath(project), overwrite: true);
    }

    private static async Task<ProjectSnapshot> TakeProjectSnapshot(IMiniLcmReadApi crdtApi, LexemeFormRecord? lexemeForms)
    {
        if (crdtApi is not CrdtMiniLcmApi)
            throw new InvalidOperationException("CrdtApi must be of type CrdtMiniLcmApi to regenerate project snapshot.");
        return await crdtApi.TakeProjectSnapshot() with { LexemeForms = lexemeForms };
    }

    public async Task<bool> RegenerateProjectSnapshotAtCommit(SnapshotAtCommitService snapshotService, FwDataProject project, Guid commitId,
        bool preserveAllFieldWorksCommits = false)
    {
        var snapshot = await snapshotService.GetProjectSnapshotAtCommit(commitId, preserveAllFieldWorksCommits);
        if (snapshot is null) return false;
        await SaveProjectSnapshot(project, snapshot, keepBackup: true);
        return true;
    }

    internal static async Task SaveProjectSnapshot(FwDataProject project, ProjectSnapshot projectSnapshot, bool keepBackup = false)
    {
        var snapshotPath = SnapshotPath(project);

        // Snapshot backups are only for explicit/manual recovery (e.g., an admin regenerating a snapshot to repair a project),
        // not for routine sync operations.
        if (keepBackup && File.Exists(snapshotPath))
        {
            var timestamp = DateTime.Now.ToString("yyyyMMdd_HHmmss");
            var backupPath = Path.Combine(
                Path.GetDirectoryName(snapshotPath)!,
                $"{Path.GetFileNameWithoutExtension(snapshotPath)}_backup_{timestamp}.json");
            File.Copy(snapshotPath, backupPath);
        }

        await WriteProjectSnapshot(snapshotPath, projectSnapshot);
    }

    // Atomic, because without a readable snapshot no later sync works
    private static Task WriteProjectSnapshot(string path, ProjectSnapshot projectSnapshot) => AtomicFile.Write(path, async file =>
    {
        // Serialize with default options, not harmonyConfig's: the CRDT options hide [MiniLcmInternal] members
        // (the internal Order values and entity Ids) — that's the API's presentation view, which omits
        // bookkeeping callers don't need. The snapshot is a stored record, so we keep the full object graph.
        // The sync diff itself keys off business fields and list order, not these, so this is about a
        // lossless, stable on-disk record (pinned by ProjectSnapshotSerializationTests), not diff correctness.
        await JsonSerializer.SerializeAsync(file, projectSnapshot);
    });

    public static string SnapshotPath(FwDataProject project)
    {
        var projectPath = project.ProjectsPath;
        var snapshotPath = Path.Combine(projectPath, $"{project.Name}_snapshot.json");
        return snapshotPath;
    }

    public static bool HasSyncedSuccessfully(FwDataProject project) => LastSuccessfulSync(project) is not null;

    /// <summary>When the project's snapshot was written</summary>
    public static DateTimeOffset? LastSuccessfulSync(FwDataProject project)
    {
        var snapshot = new FileInfo(SnapshotPath(project));
        return snapshot is { Exists: true, Length: > 0 } ? snapshot.LastWriteTimeUtc : null;
    }
}
