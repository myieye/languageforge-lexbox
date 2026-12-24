using MiniLcm.Models;

namespace FwLiteShared.Services;

/// <summary>
/// Runs the saves of a project in the order they were sent. A page sends a save without waiting for the one before,
/// because it can't send anything later when it closes. Shared by all openings of a project, because a reloaded page
/// opens it again while saves of the closed page are still running.
/// </summary>
public class ProjectSaveQueue
{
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
    /// Await this before disposing the services that saves are using, or before reading what they change.
    /// </summary>
    public async Task WaitForRunningSaves(IProjectIdentifier project)
    {
        Task lastSave;
        lock (_lock) lastSave = LastSave(project);
        await Task.WhenAny(lastSave, Task.Delay(TimeSpan.FromSeconds(30)));
    }

    private static async Task<T> RunAfter<T>(Task previous, Func<Task<T>> save)
    {
        await previous.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        return await save();
    }

    private Task LastSave(IProjectIdentifier project) => _lastSaves.GetValueOrDefault(Key(project), Task.CompletedTask);

    private static (ProjectDataFormat, string) Key(IProjectIdentifier project) => (project.DataFormat, project.Name);
}
