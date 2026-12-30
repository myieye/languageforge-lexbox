using System.Data;
using System.Diagnostics;
using System.Net.Sockets;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace LexData;

public class DbStartupService : IHostedService
{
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
        //the 30 seconds are for finding the database, a migration can take longer, e.g. to build an index
        dbContext.Database.SetCommandTimeout(0);
        var environment = serviceScope.ServiceProvider.GetRequiredService<IHostEnvironment>();
        var seedingData = serviceScope.ServiceProvider.GetRequiredService<SeedingData>();
        while (!await TryMigrateAndSeed(dbContext, Seed, cancellationToken))
        {
            timeoutToken.ThrowIfCancellationRequested();
            _logger.LogInformation("Waiting for database connection... {Counter}", counter);
            counter++;
            await Task.Delay(TimeSpan.FromSeconds(counter), cancellationToken);
        }

        MigrateExecuted = true;
        var elapsedTime = Stopwatch.GetElapsedTime(startTime);
        _logger.LogInformation($"Migrations applied successfully ({elapsedTime:s\\.fff} sec)");

        Task Seed() => environment.IsDevelopment() || environment.IsStaging()
            ? seedingData.SeedIfNoUsers(cancellationToken)
            : seedingData.SeedOAuth(cancellationToken);
    }

    private async Task<bool> TryMigrateAndSeed(DbContext dbContext, Func<Task> seed, CancellationToken cancellationToken)
    {
        try
        {

            // there's a method to check if we can connect, but that won't work when the database is not created yet.
            await OneAtATime(dbContext, async () =>
            {
                await dbContext.Database.MigrateAsync(cancellationToken);
                await seed();
            }, cancellationToken);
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
    /// EF only locks each migration. After every one, another pod can go on with the next, and the first pod would then run that again and fail.
    /// The same goes for the seeding: several pods would add the same rows.
    /// </summary>
    public static async Task OneAtATime(DbContext dbContext, Func<Task> action, CancellationToken cancellationToken = default)
    {
        //any number that nothing else in this database locks
        const long startupLock = 7201526118;
        try
        {
            //the lock belongs to the connection, so it ends with it, also when the pod is killed
            await dbContext.Database.OpenConnectionAsync(cancellationToken);
        }
        catch (PostgresException e) when (e is { SqlState: PostgresErrorCodes.InvalidCatalogName })
        {
            try
            {
                await dbContext.GetService<IRelationalDatabaseCreator>().CreateAsync(cancellationToken);
            }
            //Postgres reports the second one when both create it at the same moment
            catch (PostgresException created) when (created.SqlState is PostgresErrorCodes.DuplicateDatabase or PostgresErrorCodes.UniqueViolation)
            {
                //another pod was faster
            }
            await dbContext.Database.OpenConnectionAsync(cancellationToken);
        }

        try
        {
            //not pg_advisory_lock: CREATE INDEX CONCURRENTLY waits for every query that is running, also for one that waits for this lock
            while (!(await dbContext.Database.SqlQuery<bool>($"SELECT pg_try_advisory_lock({startupLock})").ToListAsync(cancellationToken)).Single())
                await Task.Delay(TimeSpan.FromMilliseconds(500), cancellationToken);

            await action();
        }
        finally
        {
            //pooled connections keep their locks otherwise
            if (dbContext.Database.GetDbConnection().State is ConnectionState.Open)
                await dbContext.Database.ExecuteSqlAsync($"SELECT pg_advisory_unlock_all()", CancellationToken.None);
            await dbContext.Database.CloseConnectionAsync();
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
