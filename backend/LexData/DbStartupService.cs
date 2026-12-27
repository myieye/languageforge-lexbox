using System.Data;
using System.Diagnostics;
using System.Net.Sockets;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace LexData;

public class DbStartupService : IHostedService
{
    //any number will do, as long as nothing else in this database takes an advisory lock with it
    private const long MigrationLockId = 7239051846;
    private readonly IServiceProvider _serviceProvider;
    private readonly ILogger<DbStartupService> _logger;
    public static bool MigrateExecuted { get; private set; } = false;

    public DbStartupService(IServiceProvider serviceProvider, ILogger<DbStartupService> logger)
    {
        _serviceProvider = serviceProvider;
        _logger = logger;
    }

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        // prevents code from running when using the ef tools migrations.
        if (EF.IsDesignTime) return;
        var startTime = Stopwatch.GetTimestamp();
        await using var serviceScope = _serviceProvider.CreateAsyncScope();
        var dbContext = serviceScope.ServiceProvider.GetRequiredService<LexBoxDbContext>();
        var timeoutToken = CancellationTokenSource
            .CreateLinkedTokenSource(cancellationToken, new CancellationTokenSource(TimeSpan.FromSeconds(30)).Token)
            .Token;
        int counter = 1;
        //only finding the database is limited to 30 seconds: a large index can take longer, and cancelling it would start it over
        while (!await TryMigrateAndSeed(serviceScope.ServiceProvider, dbContext, cancellationToken))
        {
            timeoutToken.ThrowIfCancellationRequested();
            _logger.LogInformation("Waiting for database connection... {Counter}", counter);
            counter++;
            await Task.Delay(TimeSpan.FromSeconds(counter), cancellationToken);
        }

        MigrateExecuted = true;
        var elapsedTime = Stopwatch.GetElapsedTime(startTime);
        _logger.LogInformation($"Migrations applied successfully ({elapsedTime.TotalSeconds:F3} sec)");
    }

    private async Task<bool> TryMigrateAndSeed(IServiceProvider services, DbContext dbContext, CancellationToken cancellationToken)
    {
        try
        {

            // there's a method to check if we can connect, but that won't work when the database is not created yet.
            await MigrateAndSeedOneAtATime(services, dbContext.Database, cancellationToken);
            return true;
        }
        //copied from NpgsqlDatabaseCreator.Exists
        catch (PostgresException e) when (e is { SqlState: "3D000" })
        {
            return false;
        }
        catch (NpgsqlException e) when (e.InnerException is IOException
        {
            InnerException: SocketException
            {
                SocketErrorCode: SocketError.ConnectionReset
            }
        })
        {
            return false;
        }
        catch (SocketException ex) when (ex.SocketErrorCode == SocketError.TryAgain)
        {
            return false;
        }
    }

    /// <summary>
    /// EF's own migration lock ends with its transaction, so it doesn't cover migrations that can't run in one, like
    /// CREATE INDEX CONCURRENTLY. Several pods can start together, so they take turns with a lock that lasts as long as the connection.
    /// </summary>
    private async Task MigrateAndSeedOneAtATime(IServiceProvider services, DatabaseFacade database, CancellationToken cancellationToken)
    {
        try
        {
            await database.OpenConnectionAsync(cancellationToken);
        }
        catch (PostgresException e) when (e.SqlState == PostgresErrorCodes.InvalidCatalogName)
        {
            //creates the database, so there's nothing to lock yet
            await database.MigrateAsync(cancellationToken);
            await Seed(services, cancellationToken);
            return;
        }

        var commandTimeout = database.GetCommandTimeout();
        try
        {
            //asks again and again, because an index build would wait for a pod that waits inside a query: a deadlock
            if (!await TryLock())
            {
                _logger.LogInformation("Waiting for another instance to finish migrating...");
                do await Task.Delay(TimeSpan.FromSeconds(1), cancellationToken);
                while (!await TryLock());
            }
            database.SetCommandTimeout(0);
            await database.MigrateAsync(cancellationToken);
            await Seed(services, cancellationToken);
        }
        finally
        {
            database.SetCommandTimeout(commandTimeout);
            //a pooled connection would keep the lock. If the connection is broken, the lock is already gone
            if (database.GetDbConnection().State == ConnectionState.Open)
                await database.ExecuteSqlAsync($"SELECT pg_advisory_unlock_all()", CancellationToken.None);
            await database.CloseConnectionAsync();
        }

        async Task<bool> TryLock() =>
            await database.SqlQuery<bool>($"""SELECT pg_try_advisory_lock({MigrationLockId}) AS "Value" """).SingleAsync(cancellationToken);
    }

    private static async Task Seed(IServiceProvider services, CancellationToken cancellationToken)
    {
        var environment = services.GetRequiredService<IHostEnvironment>();
        var seedingData = services.GetRequiredService<SeedingData>();
        if (environment.IsDevelopment() || environment.IsStaging())
        {
            await seedingData.SeedIfNoUsers(cancellationToken);
        }
        else
        {
            await seedingData.SeedOAuth(cancellationToken);
        }
    }

    //this is mostly just for debugging diffs
    private void DetermineModelDiffs(DbContext dbContext)
    {
        var migrationsAssembly = dbContext.Database.GetService<IMigrationsAssembly>();
        var designTimeModel = dbContext.Database.GetService<IDesignTimeModel>();
        var modelRuntimeInitializer = dbContext.Database.GetService<IModelRuntimeInitializer>();
        var migrationsModelDiffer = dbContext.Database.GetService<IMigrationsModelDiffer>();
        var diffs = migrationsModelDiffer.GetDifferences(
            modelRuntimeInitializer.Initialize(migrationsAssembly.ModelSnapshot!.Model).GetRelationalModel(),
            designTimeModel.Model.GetRelationalModel());
        if (diffs.Count > 0)
        {
            foreach (var migrationOperation in diffs)
            {
                _logger.LogInformation("Model Diffs:{Diff}", migrationOperation);
            }
        }
        else
        {
            _logger.LogInformation("No model diffs");
        }
    }
    public Task StopAsync(CancellationToken cancellationToken)
    {
        return Task.CompletedTask;
    }
}
