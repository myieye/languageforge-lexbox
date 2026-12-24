using LcmCrdt;
using LcmCrdt.RemoteSync;
using Microsoft.EntityFrameworkCore;
using SIL.Harmony;

namespace FwHeadless.Services;

public class CrdtSyncService(
    CrdtHttpSyncService httpSyncService,
    IHttpClientFactory httpClientFactory,
    CurrentProjectService currentProjectService,
    DataModel dataModel,
    IDbContextFactory<LcmCrdtDbContext> dbContextFactory,
    ILogger<CrdtSyncService> logger)
{
    public virtual async Task SyncHarmonyProject()
    {
        using var activity = FwHeadlessActivitySource.Value.StartActivity();
        activity?.SetTag("app.project_id", currentProjectService.ProjectData.Id);
        var lexboxRemoteServer = await httpSyncService.CreateProjectSyncable(
            currentProjectService.ProjectData,
            httpClientFactory.CreateClient(FwHeadlessKernel.LexboxSyncHttpClientName)
        );
        var syncResults = await dataModel.SyncWith(lexboxRemoteServer);
        if (!syncResults.IsSynced) throw new InvalidOperationException("Sync failed");
        logger.LogInformation(
            "Synced with Lexbox, Downloaded changes: {MissingFromLocal}, Uploaded changes: {MissingFromRemote}",
            syncResults.MissingFromLocal.Length,
            syncResults.MissingFromRemote.Length);
    }

    /// <summary>
    /// Gets the commits of a merge from its fork. That is the only way a merge leaves the fork: Lexbox gets it from this project's own database.
    /// </summary>
    public virtual async Task TakeMerge(IServiceProvider forkServices)
    {
        await SyncWithFork(forkServices.GetRequiredService<DataModel>());

        // Harmony decides by time and client which commits to send, so it could leave some out without saying so
        var missing = (await GetMergeCommits(forkServices.GetRequiredService<IDbContextFactory<LcmCrdtDbContext>>()))
            .Except(await GetMergeCommits(dbContextFactory)).Count();
        if (missing > 0) throw new InvalidOperationException($"{missing} commits of the merge didn't arrive");
    }

    protected virtual async Task SyncWithFork(DataModel fork)
    {
        var syncResults = await dataModel.SyncWith(fork);
        if (!syncResults.IsSynced) throw new InvalidOperationException("Sync with the fork failed");
    }

    private static async Task<HashSet<Guid>> GetMergeCommits(IDbContextFactory<LcmCrdtDbContext> dbContextFactory)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync();
        return await dbContext.Set<Commit>().Where(c => c.ClientId == SyncWorker.FieldWorksClientId).Select(c => c.Id).ToHashSetAsync();
    }
}
