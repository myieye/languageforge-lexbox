using System.Diagnostics;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace LcmCrdt.Data;

/// <summary>
/// EF Core marks a running migration with a row in __EFMigrationsLock and waits for that row forever, so an app
/// killed while migrating would leave a project that never opens again.
/// </summary>
internal static class LeftoverMigrationLock
{
    // A running migration holds SQLite's write lock except for moments between its transactions, while EF prepares the next one.
    private static readonly TimeSpan IdleTime = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan PollInterval = TimeSpan.FromMilliseconds(200);

    /// <summary>
    /// Waits for a migration running in another process and removes the lock of one that is gone. The lock counts as
    /// left over when nobody commits to the db for <see cref="IdleTime"/> and nobody is writing to it after that.
    /// Its timestamp isn't used, because the clock may have been changed.
    /// </summary>
    public static async Task Remove(DbContext dbContext, ILogger logger)
    {
        var database = dbContext.Database;
        // opening a missing db would create it without the settings EF gives a new one
        if (!await database.CanConnectAsync()) return;
        await database.OpenConnectionAsync();
        try
        {
            if (await Query("SELECT count(*) AS Value FROM sqlite_master WHERE name = '__EFMigrationsLock'") == 0) return;

            var version = await DataVersion();
            var idle = Stopwatch.StartNew();
            while (await Query("""SELECT count(*) AS Value FROM "__EFMigrationsLock" """) > 0)
            {
                if (idle.Elapsed >= IdleTime)
                {
                    // takes SQLite's write lock, so this waits for a transaction that is still running
                    await using var transaction = await database.BeginTransactionAsync();
                    if (await DataVersion() == version)
                    {
                        await database.ExecuteSqlRawAsync("""DELETE FROM "__EFMigrationsLock" """);
                        await transaction.CommitAsync();
                        logger.LogWarning("Removed the lock of a migration that never finished");
                        return;
                    }
                }

                await Task.Delay(PollInterval);
                var newVersion = await DataVersion();
                if (newVersion == version) continue;
                version = newVersion;
                idle.Restart();
            }
        }
        finally
        {
            await database.CloseConnectionAsync();
        }

        // changes when another connection commits
        Task<long> DataVersion() => Query("SELECT data_version AS Value FROM pragma_data_version");
        Task<long> Query(string sql) => database.SqlQueryRaw<long>(sql).SingleAsync();
    }
}
