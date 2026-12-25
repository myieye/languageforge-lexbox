using System.Collections.Concurrent;
using FwDataMiniLcmBridge.Media;
using MiniLcm.Media;
using SIL.LCModel;
using UUIDNext;

namespace SyncChecks.Projects;

/// <summary>
/// Gives every referenced media file an id, whether the file is there or not, and the same one in each copy of a project.
/// FwHeadless does that with the Files table. LocalMediaAdapter would need the files, which are left out of the test projects.
/// </summary>
public class ReferencedMediaAdapter : IMediaAdapter
{
    private static readonly Guid Namespace = new("0b2b6d7e-6c0f-4a35-9d0c-5b2f3d1a7c11");
    private readonly ConcurrentDictionary<Guid, string> _paths = [];

    /// <param name="relativePath">The path in the project's folder for linked files</param>
    public static MediaUri UriOf(string relativePath) => new(Uuid.NewNameBased(Namespace, relativePath), "sync-checks");

    public MediaUri MediaUriFromPath(string path, LcmCache cache)
    {
        var relativePath = Path.GetRelativePath(cache.LangProject.LinkedFilesRootDir, path);
        var uri = UriOf(relativePath);
        _paths.TryAdd(uri.FileId, relativePath);
        return uri;
    }

    public string? PathFromMediaUri(MediaUri mediaUri, LcmCache cache) =>
        _paths.TryGetValue(mediaUri.FileId, out var relativePath) ? Path.Join(cache.LangProject.LinkedFilesRootDir, relativePath) : null;
}
