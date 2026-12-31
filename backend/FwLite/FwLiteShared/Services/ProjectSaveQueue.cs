using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using MiniLcm.Models;

namespace FwLiteShared.Services;

/// <summary>
/// Runs the saves of a project in the order they were sent. A page sends a save without waiting for the one before,
/// because it can't send anything later when it closes. Shared by all openings of a project, because a reloaded page
/// opens it again while saves of the closed page are still running.
/// Hosted, so that quitting the app lets the sent saves finish.
/// </summary>
public class ProjectSaveQueue(ILogger<ProjectSaveQueue> logger, TimeProvider? timeProvider = null) : IHostedService
{
    /// <summary>A save that hangs can't keep the app running longer than this after quitting.</summary>
    public const int QuitTimeoutMinutes = 5;

    private readonly TimeProvider _time = timeProvider ?? TimeProvider.System;
    private readonly Lock _lock = new();
    private readonly Dictionary<(ProjectDataFormat, string), Task> _lastSaves = [];

    public Task<T> Run<T>(IProjectIdentifier project, Func<Task<T>> save)
    {
        lock (_lock)
        {
            var thisSave = RunAfter(LastSave(project), save);
            _lastSaves[Key(project)] = thisSave;
            return thisSave;
        }
    }

    /// <summary>
    /// Await this before disposing the services that saves are using. It has no time limit, because disposing them
    /// loses what was typed, and a sync can hold the database for minutes.
    /// </summary>
    public async Task WaitForSentSaves(IProjectIdentifier project)
    {
        Task lastSave;
        lock (_lock) lastSave = LastSave(project);
        await lastSave.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
    }

    /// <summary>
    /// For someone who is waiting to see the project. Saves that take longer still run, and then show up in it.
    /// </summary>
    public Task WaitBrieflyForSentSaves(IProjectIdentifier project)
    {
        return Task.WhenAny(WaitForSentSaves(project), Task.Delay(TimeSpan.FromSeconds(30), _time));
    }

    public Task StartAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    /// <summary>
    /// Ignores the token, because the web host cancels that after 30 seconds and the MAUI apps never do.
    /// </summary>
    public async Task StopAsync(CancellationToken cancellationToken)
    {
        Task[] lastSaves;
        lock (_lock) lastSaves = [.. _lastSaves.Values];
        var unfinished = lastSaves.Count(save => !save.IsCompleted);
        if (unfinished == 0) return;
        logger.LogInformation("Waiting for the saves of {Projects} project(s) before quitting", unfinished);
        await Task.WhenAny(Task.WhenAll(lastSaves), Task.Delay(TimeSpan.FromMinutes(QuitTimeoutMinutes), _time)).ConfigureAwait(false);
        unfinished = lastSaves.Count(save => !save.IsCompleted);
        if (unfinished > 0) logger.LogError("Quitting although saves of {Projects} project(s) are unfinished; their changes are lost", unfinished);
    }

    // Never back on the caller's thread: after the window closes nothing runs there, and the next saves would never start
    private async Task<T> RunAfter<T>(Task previous, Func<Task<T>> save)
    {
        await previous.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        try
        {
            return await save().ConfigureAwait(false);
        }
        catch (Exception e)
        {
            // The page says so too, but it may be closed already
            logger.LogWarning(e, "A change was not saved");
            throw;
        }
    }

    private Task LastSave(IProjectIdentifier project) => _lastSaves.GetValueOrDefault(Key(project), Task.CompletedTask);

    private static (ProjectDataFormat, string) Key(IProjectIdentifier project) => (project.DataFormat, project.Name);
}
