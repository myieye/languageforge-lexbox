namespace FwHeadless.Services;

public interface IProjectMetadataService
{
    Task BlockFromSyncAsync(Guid projectId, string? reason = null);
    Task UnblockFromSyncAsync(Guid projectId);
    Task<SyncBlockedInfo?> GetSyncBlockedInfoAsync(Guid projectId);

    /// <summary>
    /// The repo is about to be deleted. Does nothing if that was recorded before and no merge has followed yet:
    /// then the older record belongs to the project's snapshot.
    /// </summary>
    Task RecordRepoResetAsync(Guid projectId, string[] lastCommits);
    Task<RepoReset?> GetRepoResetAsync(Guid projectId);
    Task ClearRepoResetAsync(Guid projectId);
}
