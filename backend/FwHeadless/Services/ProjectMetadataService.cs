using System.Text.Json;
using Microsoft.Extensions.Options;

namespace FwHeadless.Services;

public class ProjectMetadataService(IOptions<FwHeadlessConfig> config, ILogger<ProjectMetadataService> logger) : IProjectMetadataService
{
    private readonly MetadataStore _store = new(config.Value, logger);

    public async Task BlockFromSyncAsync(Guid projectId, string? reason = null)
    {
        var resolvedReason = reason ?? "Manual block";
        await _store.UpdateAsync(projectId, metadata =>
        {
            metadata.SyncBlocked = new SyncBlockedInfo
            {
                IsBlocked = true,
                Reason = resolvedReason,
                BlockedAt = DateTime.UtcNow
            };
        });
        logger.LogWarning("Project {projectId} blocked from sync. Reason: {reason}", projectId, resolvedReason);
    }

    public async Task UnblockFromSyncAsync(Guid projectId)
    {
        await _store.UpdateAsync(projectId, metadata =>
        {
            metadata.SyncBlocked = new SyncBlockedInfo
            {
                IsBlocked = false,
                BlockedAt = null,
                Reason = null
            };
        });
        logger.LogInformation("Project {projectId} unblocked from sync", projectId);
    }

    public Task<SyncBlockedInfo?> GetSyncBlockedInfoAsync(Guid projectId)
    {
        return _store.ReadAsync(projectId, metadata => metadata?.SyncBlocked);
    }

    public async Task RecordRepoResetAsync(Guid projectId, string[] lastCommits)
    {
        await _store.UpdateAsync(projectId, metadata => metadata.RepoReset ??= new RepoReset(lastCommits, DateTime.UtcNow));
    }

    public Task<RepoReset?> GetRepoResetAsync(Guid projectId)
    {
        return _store.ReadAsync(projectId, metadata => metadata?.RepoReset);
    }

    public async Task ClearRepoResetAsync(Guid projectId)
    {
        await _store.UpdateAsync(projectId, metadata => metadata.RepoReset = null);
    }

    /// <summary>
    /// Internal metadata store that handles file I/O with locking.
    /// </summary>
    private sealed class MetadataStore(FwHeadlessConfig config, ILogger<ProjectMetadataService> logger)
    {
        private readonly Lock _fileLock = new();

        public Task<T> ReadAsync<T>(Guid projectId, Func<ProjectMetadata?, T> action)
        {
            return Task.Run(() =>
            {
                try
                {
                    lock (_fileLock)
                    {
                        var metadata = LoadMetadata(projectId);
                        return action(metadata);
                    }
                }
                catch (Exception ex)
                {
                    logger.LogError(ex, "Error reading metadata for project {projectId}", projectId);
                    throw;
                }
            });
        }

        public Task UpdateAsync(Guid projectId, Action<ProjectMetadata> action)
        {
            return Task.Run(() =>
            {
                try
                {
                    lock (_fileLock)
                    {
                        var metadata = LoadMetadata(projectId) ?? new ProjectMetadata();
                        action(metadata);
                        SaveMetadata(projectId, metadata);
                    }
                }
                catch (Exception ex)
                {
                    logger.LogError(ex, "Error updating metadata for project {projectId}", projectId);
                    throw;
                }
            });
        }

        private ProjectMetadata? LoadMetadata(Guid projectId)
        {
            var metadataPath = GetMetadataPath(projectId);
            if (metadataPath is not null && File.Exists(metadataPath))
            {
                try
                {
                    var json = File.ReadAllText(metadataPath);
                    return JsonSerializer.Deserialize<ProjectMetadata>(json);
                }
                catch (Exception ex)
                {
                    logger.LogError(ex, "Error parsing metadata file for project {projectId}", projectId);
                }
            }
            return null;
        }

        private void SaveMetadata(Guid projectId, ProjectMetadata metadata)
        {
            var metadataPath = GetMetadataPath(projectId)
                ?? throw new ArgumentException("Unable to find project folder for project id " + projectId);
            var dirPath = Path.GetDirectoryName(metadataPath);
            if (dirPath != null && !Directory.Exists(dirPath))
            {
                Directory.CreateDirectory(dirPath);
            }
            var options = new JsonSerializerOptions { WriteIndented = true };
            var json = JsonSerializer.Serialize(metadata, options);
            // Write to a temp file and move it into place, so readers never see a truncated or partial file
            var tempPath = $"{metadataPath}.{Guid.NewGuid():N}.tmp";
            try
            {
                File.WriteAllText(tempPath, json);
                File.Move(tempPath, metadataPath, overwrite: true);
            }
            finally
            {
                if (File.Exists(tempPath)) File.Delete(tempPath);
            }
        }

        private string? GetMetadataPath(Guid projectId)
        {
            if (config.TryGetProjectFolder(projectId, out var projectFolder))
                return Path.Combine(projectFolder, "metadata.json");
            return null;
        }
    }
}

public class ProjectMetadata
{
    public SyncBlockedInfo? SyncBlocked { get; set; }
    public RepoReset? RepoReset { get; set; }
}

/// <summary>
/// The FieldWorks project was deleted here, but not the snapshot of the last merge with it.
/// </summary>
/// <param name="LastCommits">The hg commits (normally one) that whatever replaces the project must build on. Empty if we couldn't find out.</param>
public record RepoReset(string[] LastCommits, DateTime ResetAt);

public class SyncBlockedInfo
{
    public bool IsBlocked { get; set; }
    public string? Reason { get; set; }
    public DateTime? BlockedAt { get; set; }
}
