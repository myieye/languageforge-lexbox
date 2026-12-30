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
        while (!await TryMigrate(dbContext, cancellationToken))
        {
            timeoutToken.ThrowIfCancellationRequested();
            _logger.LogInformation("Waiting for database connection... {Counter}", counter);
            counter++;
            await Task.Delay(TimeSpan.FromSeconds(counter), cancellationToken);
        }

        var environment = serviceScope.ServiceProvider.GetRequiredService<IHostEnvironment>();
        var seedingData = serviceScope.ServiceProvider.GetRequiredService<SeedingData>();
        if (environment.IsDevelopment() || environment.IsStaging())
        {
            await seedingData.SeedIfNoUsers(cancellationToken);
        }
        else
        {
            await seedingData.SeedOAuth(cancellationToken);
        }

        MigrateExecuted = true;
        var elapsedTime = Stopwatch.GetElapsedTime(startTime);
        _logger.LogInformation($"Migrations applied successfully ({elapsedTime:s\\.fff} sec)");
    }

    private async Task<bool> TryMigrate(DbContext dbContext, CancellationToken cancellationToken)
    {
        try
        {

            // there's a method to check if we can connect, but that won't work when the database is not created yet.
            await Migrate(dbContext, cancellationToken);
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
    /// EF only holds its own lock for one migration at a time, but lists the pending ones once. So with several of them,
    /// pods that start together would apply the later ones twice. This lock is held for all of them.
    /// </summary>
    public static async Task Migrate(DbContext dbContext, CancellationToken cancellationToken = default)
    {
        const long migrationLock = 7_276_041_532;
        var databaseCreator = dbContext.Database.GetService<IRelationalDatabaseCreator>();
        try
        {
            if (!await databaseCreator.ExistsAsync(cancellationToken)) await databaseCreator.CreateAsync(cancellationToken);
        }
        catch (PostgresException e) when (e is { SqlState: PostgresErrorCodes.DuplicateDatabase })
        {
            //another pod was faster
        }
        await dbContext.Database.OpenConnectionAsync(cancellationToken);
        try
        {
            await dbContext.Database.ExecuteSqlAsync($"SELECT pg_advisory_lock({migrationLock})", cancellationToken);
            await dbContext.Database.MigrateAsync(cancellationToken);
        }
        finally
        {
            //a lost connection has no lock any more
            if (dbContext.Database.GetDbConnection().State == ConnectionState.Open)
                await dbContext.Database.ExecuteSqlAsync($"SELECT pg_advisory_unlock({migrationLock})", CancellationToken.None);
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
