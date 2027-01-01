using MiniLcm.Models;

namespace MiniLcm.Project;

/// <summary>Hears of changes to a project that were answered as done, and then couldn't be written to its file</summary>
public interface ISaveFailureListener
{
    /// <summary>Called on the thread that saves, so it must return at once</summary>
    void SaveFailed(IProjectIdentifier project);
}
