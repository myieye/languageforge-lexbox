using System.Diagnostics;
using System.Text.Json;
using LcmCrdt.Utils;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using SIL.Harmony;
using SIL.Harmony.Core;
using SIL.Harmony.Db;

namespace LcmCrdt.Data;

/// <param name="ClientId">the copy of the project the commit was made on</param>
public record UnsyncedCommit(Guid Id, Guid ClientId);

public class SyncRepository(IDbContextFactory<LcmCrdtDbContext> dbContextFactory, ILogger<SyncRepository> logger)
{
    /// <summary>
    /// The commits that aren't known to be on the server. Read this before syncing: a commit made while the sync runs may not
    /// be sent, and one the server already had is missing from the sync results.
    /// </summary>
    public async Task<UnsyncedCommit[]> GetUnsyncedCommits()
    {
        try
        {
            // Assert sync date prop for same reason as in UpdateSyncDate
            Debug.Assert(CommitHelpers.SyncDateProp == "SyncDate");
            await using var dbContext = await dbContextFactory.CreateDbContextAsync();
            // not SqlQuery<UnsyncedCommit>, that would add the type to the db model
            return await dbContext.Set<Commit>().FromSql(
                $"""
                 SELECT * FROM Commits
                 WHERE json_extract(Metadata, '$.ExtraMetadata.SyncDate') IS NULL
                 """).Select(c => new UnsyncedCommit(c.Id, c.ClientId)).ToArrayAsync();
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

    /// <summary>
    /// The start of the project's history. Commits without changes don't count, because the server can add one
    /// dated before all others later on, to make every client rebuild its snapshots.
    /// </summary>
    public async Task<Guid?> GetFirstCommitWithChanges()
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync();
        return await ((ICrdtDbContext)dbContext).Commits
            .Where(c => c.ChangeEntities.Any())
            .DefaultOrder()
            .Select(c => (Guid?)c.Id)
            .FirstOrDefaultAsync();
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

    /// <summary>
    /// A peer may send commits we already have, e.g. when it retries, or resends all of a client's commits to recover missing ones.
    /// </summary>
    public async Task<Commit[]> WithoutKnownCommits(Commit[] commits)
    {
        if (commits.Length == 0) return [];
        var ids = commits.Select(c => c.Id).ToArray();
        await using var dbContext = await dbContextFactory.CreateDbContextAsync();
        // EF.Parameter sends the ids as one parameter, a first sync can hold more commits than SQLite allows parameters
        var known = await dbContext.Set<Commit>()
            .Where(c => EF.Parameter(ids).Contains(c.Id))
            .Select(c => c.Id)
            .ToHashSetAsync();
        return [.. commits.Where(c => !known.Contains(c.Id))];
    }
}
