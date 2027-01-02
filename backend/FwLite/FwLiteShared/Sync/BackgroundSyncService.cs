using System.Collections.Concurrent;
using System.Diagnostics;
using System.Threading.Channels;
using Humanizer;
using LcmCrdt;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using MiniLcm.Models;
using SIL.Harmony;

namespace FwLiteShared.Sync;

public class BackgroundSyncService(
    CrdtProjectsService crdtProjectsService,
    ILogger<BackgroundSyncService> logger,
    IServiceProvider serviceProvider,
    IHostApplicationLifetime? applicationLifetime = null) : BackgroundService, IBackgroundSyncService
{
    private readonly Channel<CrdtProject> _syncResultsChannel = Channel.CreateUnbounded<CrdtProject>();
    private readonly SemaphoreSlim _syncing = new(1, 1);
    // By file, because every caller has its own CrdtProject object
    private readonly ConcurrentDictionary<string, bool> _waiting = new();
    private bool _running;

    public void TriggerSync(Guid projectId, Guid? ignoredClientId = null)
    {
        var crdtProject = crdtProjectsService.GetProject(projectId);
        if (crdtProject is null)
        {
            logger.LogWarning("Received project update for unknown project {ProjectId}", projectId);
            return;
        }

        if (crdtProject.Data is null)
        {
            logger.LogWarning("Data missing for project {ProjectId}", projectId);
            return;
        }

        if (ignoredClientId == crdtProject.Data.ClientId)
        {
            logger.LogInformation("Received project update for {ProjectId} triggered by my own change, ignoring", projectId);
            return;
        }

        TriggerSync(crdtProject);
    }

    public void TriggerSync(IProjectIdentifier project)
    {
        if (project.DataFormat == ProjectDataFormat.FwData) throw new NotSupportedException("Background sync service does not support fwdata projects");
        TriggerSync((CrdtProject)project);
    }
    public void TriggerSync(CrdtProject crdtProject)
    {
        if (!_running) throw new InvalidOperationException("Background sync service is not running");
        // A sync that hasn't started yet will take this change along. Without this, adding 1000 entries through the web API queues 1000 syncs.
        if (_waiting.TryAdd(crdtProject.DbPath, true)) _syncResultsChannel.Writer.TryWrite(crdtProject);
    }

    /// <summary>
    /// For deleting a project: a sync that still opens it would bring back an empty database file.
    /// Waits 30 s at most for a running sync.
    /// </summary>
    public async Task RunBetweenSyncs(Func<Task> action)
    {
        var waited = await _syncing.WaitAsync(TimeSpan.FromSeconds(30));
        try
        {
            await action();
        }
        finally
        {
            if (waited) _syncing.Release();
        }
    }

    private Task StartedAsync()
    {
        if (applicationLifetime is null) return Task.CompletedTask;
        var tcs = new TaskCompletionSource();
        applicationLifetime.ApplicationStarted.Register(() => tcs.SetResult());
        return tcs.Task;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        //need to wait until application is started, otherwise Server urls will be unknown which prevents creating downstream services
        await StartedAsync();
        _running = true;

        try
        {
            await foreach (var project in _syncResultsChannel.Reader.ReadAllAsync(stoppingToken))
            {
                //todo, this might not be required, but I can't remember why I added it
                await Task.Delay(100, stoppingToken);
                await _syncing.WaitAsync(stoppingToken);
                try
                {
                    // Before the sync reads anything, so that a change made from here on starts another one
                    _waiting.TryRemove(project.DbPath, out _);
                    if (File.Exists(project.DbPath)) await SyncProject(project, stoppingToken);
                }
                finally
                {
                    _syncing.Release();
                }
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Expected during shutdown
        }
    }

    private async Task<SyncResults> SyncProject(CrdtProject crdtProject, CancellationToken cancellationToken = default)
    {
        try
        {
            await using var serviceScope = serviceProvider.CreateAsyncScope();
            var services = serviceScope.ServiceProvider;
            var currentProjectService = services.GetRequiredService<CurrentProjectService>();
            await currentProjectService.SetupProjectContext(crdtProject);
            var syncService = services.GetRequiredService<SyncService>();
            return await syncService.ExecuteSync();
        }
        catch (Exception e)
        {
            logger.LogError(e, "Error syncing project {ProjectId}", crdtProject.Name);
            return new SyncResults([], [], false);
        }
    }
}
