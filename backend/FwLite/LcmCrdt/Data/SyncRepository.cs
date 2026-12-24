using System.Diagnostics;
using System.Text.Json;
using LcmCrdt.Utils;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using SIL.Harmony;
using SIL.Harmony.Core;

namespace LcmCrdt.Data;

public class SyncRepository(IDbContextFactory<LcmCrdtDbContext> dbContextFactory, ILogger<SyncRepository> logger)
{
    /// <summary>
    /// Syncs, and marks the commits the server now has as synced. The unsynced ones are read before syncing: a commit made
    /// while the sync runs may not have been sent, and one the server already had is missing from the sync results.
    /// </summary>
    public async Task<SyncResults> SyncWithServer(DataModel dataModel, ISyncable server, DateTimeOffset syncDate)
    {
        var unsyncedCommitIds = await GetUnsyncedCommitIds();
        var results = await dataModel.SyncWith(server);
        if (results.IsSynced)
        {
            await UpdateSyncDate(syncDate,
                [.. unsyncedCommitIds, .. results.MissingFromLocal.Concat(results.MissingFromRemote).Select(c => c.Id)]);
        }
        return results;
    }

    public async Task<Guid[]> GetUnsyncedCommitIds()
    {
        try
        {
            // Assert sync date prop for same reason as in UpdateSyncDate
            Debug.Assert(CommitHelpers.SyncDateProp == "SyncDate");
            await using var dbContext = await dbContextFactory.CreateDbContextAsync();
            return await dbContext.Database.SqlQuery<Guid>(
                $"""
                 SELECT Id AS Value FROM Commits
                 WHERE json_extract(Metadata, '$.ExtraMetadata.SyncDate') IS NULL
                 """).ToArrayAsync();
        }
        catch (Exception e)
        {
            logger.LogError(e, "Failed to get unsynced commits");
            return [];
        }
    }

    /// <summary>
    /// Marks the given commits as synced. Those that already have a sync date keep it.
    /// </summary>
    public async Task UpdateSyncDate(DateTimeOffset syncDate, IEnumerable<Guid> commitIds)
    {
        try
        {
            //the prop name is hardcoded into the sql so we just want to assert it's what we expect
            Debug.Assert(CommitHelpers.SyncDateProp == "SyncDate");
            await using var dbContext = await dbContextFactory.CreateDbContextAsync();
            // one json parameter, because a first download has more ids than SQLite allows parameters. Ids are stored in upper case
            var ids = JsonSerializer.Serialize(commitIds.Select(id => id.ToString().ToUpperInvariant()));
            await dbContext.Database.ExecuteSqlAsync(
                $"""
                 UPDATE Commits
                 SET metadata = json_set(metadata, '$.ExtraMetadata.SyncDate', {syncDate.ToString("u")})
                 WHERE Id IN (SELECT value FROM json_each({ids}))
                   AND json_extract(Metadata, '$.ExtraMetadata.SyncDate') IS NULL;
                 """);
        }
        catch (Exception e)
        {
            logger.LogError(e, "Failed to update sync date");
        }
    }

    public async Task<int?> CountPendingCommits()
    {
        try
        {
            // Assert sync date prop for same reason as in UpdateSyncDate
            Debug.Assert(CommitHelpers.SyncDateProp == "SyncDate");
            await using var dbContext = await dbContextFactory.CreateDbContextAsync();
            int count = await dbContext.Database.SqlQuery<int>(
                $"""
                 SELECT COUNT(*) AS Value FROM Commits
                 WHERE json_extract(Metadata, '$.ExtraMetadata.SyncDate') IS NULL
                 """).SingleAsync();
            return count;
        }
        catch (Exception e)
        {
            logger.LogError(e, "Failed to count pending commits");
            return null;
        }
    }

    public async Task<DateTimeOffset?> GetLatestSyncedCommitDate()
    {
        try
        {
            // Assert sync date prop for same reason as in UpdateSyncDate
            Debug.Assert(CommitHelpers.SyncDateProp == "SyncDate");
            await using var dbContext = await dbContextFactory.CreateDbContextAsync();
            var date = await dbContext.Database.SqlQuery<DateTimeOffset?>(
                $"""
                 SELECT MAX(json_extract(Metadata, '$.ExtraMetadata.SyncDate')) AS Value FROM Commits
                 """).SingleAsync();
            return date;
        }
        catch (Exception e)
        {
            logger.LogError(e, "Failed to find most recent commit date");
            return null;
        }
    }
}
