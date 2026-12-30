using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Options;
using SIL.Harmony.Config;

namespace LcmCrdt.Data;

/// <summary>
/// Each context has a connection of its own, except inside <see cref="InTransaction"/>: there all of them share one
/// connection and transaction, so they see what was written before, and nobody else does until it is committed.
/// </summary>
public class LcmCrdtDbContextFactory(DbContextOptions<LcmCrdtDbContext> options, IOptions<HarmonyConfig> harmonyConfig)
    : IDbContextFactory<LcmCrdtDbContext>
{
    // follows the calls that InTransaction makes, so whatever else runs in this scope meanwhile isn't part of the transaction
    private readonly AsyncLocal<SharedTransaction?> _shared = new();

    public bool IsInTransaction => _shared.Value is { Ended: false };

    public LcmCrdtDbContext CreateDbContext()
    {
        var dbContext = new LcmCrdtDbContext(options, harmonyConfig);
        if (_shared.Value is { Ended: false } shared)
        {
            dbContext.Database.SetDbConnection(shared.Connection);
            dbContext.Database.UseTransaction(shared.Transaction);
        }
        return dbContext;
    }

    /// <summary>Rolls everything back when <paramref name="action"/> throws. Not for calls in parallel: they would share a connection.</summary>
    public async Task<T> InTransaction<T>(Func<Task<T>> action)
    {
        if (IsInTransaction) throw new InvalidOperationException("SQLite can't nest transactions");
        await using var dbContext = CreateDbContext();
        await using var transaction = await dbContext.Database.BeginTransactionAsync();
        var shared = new SharedTransaction(dbContext.Database.GetDbConnection(), transaction.GetDbTransaction());
        _shared.Value = shared;
        T result;
        try
        {
            result = await action();
        }
        finally
        {
            // also for what was started inside and still runs
            shared.Ended = true;
        }
        await transaction.CommitAsync();
        return result;
    }

    private class SharedTransaction(DbConnection connection, DbTransaction transaction)
    {
        public DbConnection Connection => connection;
        public DbTransaction Transaction => transaction;
        public volatile bool Ended;
    }
}
