using FwDataMiniLcmBridge;
using FwLiteProjectSync;
using LcmCrdt;
using LexCore.Exceptions;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Options;

namespace FwHeadless.Services;

public class ProjectDeletionService(
    IOptions<FwHeadlessConfig> config,
    IProjectLookupService projectLookupService,
    SyncHostedService syncHostedService,
    ISendReceiveService srService,
    IProjectMetadataService metadataService,
    ILogger<ProjectDeletionService> logger)
{
    private readonly FwHeadlessConfig _config = config.Value;

    /// <summary>
    /// Deletes only the FwData repo folder (Mercurial repository).
    /// Preserves the CRDT database and project snapshot, so the next merge is only safe with a repo that has everything from the last one.
    /// That's recorded here, and checked by the <see cref="SyncWorker"/>.
    /// </summary>
    public async Task<bool> DeleteRepo(Guid projectId)
    {
        AssertSyncNotInProgress(projectId);
        // A sync that starts before the repo is gone would find everything there, and remove the record
        using var reservation = syncHostedService.TryReserve(projectId) ?? throw new ProjectSyncInProgressException(projectId);
        var projectCode = await projectLookupService.GetProjectCode(projectId);
        if (projectCode is null)
        {
            logger.LogInformation("DELETE repo request for non-existent project {ProjectId}", projectId);
            return false;
        }

        var fwDataProject = _config.GetFwDataProject(projectCode, projectId);
        if (ProjectSnapshotService.HasSyncedSuccessfully(fwDataProject))
            await metadataService.RecordRepoResetAsync(projectId, await GetLastCommits(fwDataProject));

        var fwDataFolder = fwDataProject.ProjectFolder;
        if (Directory.Exists(fwDataFolder))
        {
            logger.LogInformation("Deleting repo for project {ProjectCode} ({ProjectId})", projectCode, projectId);
            try
            {
                await Task.Run(() => Directory.Delete(fwDataFolder, true));
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Failed to delete repo for project {ProjectCode} ({ProjectId})", projectCode, projectId);
                throw;
            }
        }
        else
        {
            logger.LogInformation("Repo for project {ProjectCode} ({ProjectId}) does not exist", projectCode, projectId);
        }
        return true;
    }

    private async Task<string[]> GetLastCommits(FwDataProject fwDataProject)
    {
        try
        {
            return await srService.GetSharedHeads(fwDataProject);
        }
        catch (Exception e)
        {
            // A broken repo is a reason for a reset, so it can't stop one
            logger.LogWarning(e, "Failed to find the last commits of {FwDataFolder}", fwDataProject.ProjectFolder);
            return [];
        }
    }

    /// <summary>
    /// Deletes the entire project folder including FwData repo, CRDT database, and snapshots.
    /// </summary>
    public async Task<bool> DeleteProject(Guid projectId)
    {
        AssertSyncNotInProgress(projectId);
        var projectCode = await projectLookupService.GetProjectCode(projectId);
        if (projectCode is null)
        {
            logger.LogInformation("DELETE project request for non-existent project {ProjectId}", projectId);
            return false;
        }

        var projectFolder = _config.GetProjectFolder(projectCode, projectId);
        if (Directory.Exists(projectFolder))
        {
            logger.LogInformation("Deleting entire project folder for project {ProjectCode} ({ProjectId})", projectCode, projectId);
            try
            {
                await Task.Run(() => Directory.Delete(projectFolder, true));
                // Otherwise the next sync gets a connection to the deleted database, and finds its tables in the new project
                using var connection = new SqliteConnection(LcmCrdtKernel.DbConnectionString(_config.GetCrdtFile(projectCode, projectId)));
                SqliteConnection.ClearPool(connection);
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Failed to delete project for project {ProjectCode} ({ProjectId})", projectCode, projectId);
                throw;
            }
        }
        else
        {
            logger.LogInformation("Project folder for project {ProjectCode} ({ProjectId}) does not exist", projectCode, projectId);
        }
        return true;
    }

    private void AssertSyncNotInProgress(Guid projectId)
    {
        if (syncHostedService.IsJobQueuedOrRunning(projectId))
        {
            throw new ProjectSyncInProgressException(projectId);
        }
    }
}
