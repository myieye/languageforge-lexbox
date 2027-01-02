using System.Collections.Concurrent;

namespace FwLiteShared.Projects;

/// <summary>
/// The projects that are being downloaded. Their files are already on this device, but they aren't ready to be opened.
/// </summary>
public class ProjectDownloads
{
    private readonly ConcurrentDictionary<Guid, ProjectModel> _running = new();

    public ProjectModel? Find(Guid projectId) => _running.GetValueOrDefault(projectId);

    public async Task Run(ProjectModel project, Guid projectId, Func<Task> download)
    {
        if (!_running.TryAdd(projectId, project)) throw new InvalidOperationException($"Project '{project.Code}' is already being downloaded");
        try
        {
            await download();
        }
        finally
        {
            _running.TryRemove(projectId, out _);
        }
    }
}
