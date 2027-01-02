using LcmCrdt.MediaServer;
using Microsoft.Extensions.Logging;

namespace FwLiteShared.LocalSync;

/// <summary>
/// Somewhere a device's media files (pictures, audio) are copied to and from during local sync, keyed by resource
/// id: a sync folder, or a local sync host. Only the files move; the resources themselves travel as
/// commits, and their Lexbox upload state is never touched.
/// </summary>
public interface IMediaStore
{
    /// <summary>The resources this store has files for, and how long each file is, so that damaged ones can be replaced.</summary>
    Task<IReadOnlyDictionary<Guid, long>> FileLengths();

    Task<StoredMedia?> Get(Guid resourceId);

    /// <summary>Stores a file, in place of the one the store already has for this resource, if any.</summary>
    Task Put(Guid resourceId, Stream content, string fileName);
}

public sealed record StoredMedia(Stream Content, string FileName) : IAsyncDisposable
{
    public async ValueTask DisposeAsync() => await Content.DisposeAsync();
}

/// <param name="Failed">Files that couldn't be copied (e.g. unreadable or damaged); they are retried on the next sync.</param>
public record MediaCopyCounts(int Copied, int Failed);

/// <summary>Nothing more can be copied for now, e.g. because the other device is gone, so the other files aren't tried.</summary>
public class MediaCopyStoppedException(string message, Exception? inner = null) : IOException(message, inner);

/// <summary>
/// Media in a sync folder: <c>media/&lt;resource id&gt;/&lt;original file name&gt;</c>. Files are written under a
/// temporary name and then renamed, so a drive pulled out mid-copy never leaves a half-written file in place.
/// </summary>
public class FolderMediaStore(string syncFolderPath) : IMediaStore
{
    private readonly string _mediaPath = Path.Combine(syncFolderPath, "media");

    public Task<IReadOnlyDictionary<Guid, long>> FileLengths()
    {
        var lengths = new Dictionary<Guid, long>();
        if (Directory.Exists(_mediaPath) && !IsLink(_mediaPath))
        {
            foreach (var directory in Directory.EnumerateDirectories(_mediaPath))
            {
                if (Guid.TryParse(Path.GetFileName(directory), out var id) && FileIn(directory) is { } file)
                    lengths[id] = new FileInfo(file).Length;
            }
        }
        return Task.FromResult<IReadOnlyDictionary<Guid, long>>(lengths);
    }

    public Task<StoredMedia?> Get(Guid resourceId)
    {
        var file = FileIn(ResourceDirectory(resourceId));
        return Task.FromResult(file is null ? null : new StoredMedia(File.OpenRead(file), Path.GetFileName(file)));
    }

    public async Task Put(Guid resourceId, Stream content, string fileName)
    {
        var directory = ResourceDirectory(resourceId);
        if (IsLink(_mediaPath) || IsLink(directory)) throw new IOException($"'{directory}' is a link, so it's not written to");
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, MediaFileNames.MakeSafe(Path.GetFileName(fileName)));
        var tempPath = Path.Combine(directory, MediaFileNames.PartialPrefix + Guid.NewGuid().ToString("N"));
        try
        {
            await using (var file = File.Create(tempPath))
            {
                await content.CopyToAsync(file);
                // people are told that they can remove the drive now. Without this, a file with the right name and
                // length, but not all of its content, could be left on it
                file.Flush(flushToDisk: true);
            }
            // first, so that there are never two files, and nobody could tell which one counts
            foreach (var replaced in FilesIn(directory).ToArray()) File.Delete(replaced);
            File.Move(tempPath, path, overwrite: true);
        }
        finally
        {
            if (File.Exists(tempPath)) File.Delete(tempPath);
        }
    }

    private string ResourceDirectory(Guid resourceId) => Path.Combine(_mediaPath, resourceId.ToString("N"));

    private static string? FileIn(string directory) => FilesIn(directory).FirstOrDefault();

    /// <summary>
    /// The finished files for a resource, normally one. A leftover partial file from an interrupted copy doesn't count,
    /// nor does what an operating system puts beside the files people look at.
    /// </summary>
    private static IEnumerable<string> FilesIn(string directory) =>
        Directory.Exists(directory) && !IsLink(directory)
            ? Directory.EnumerateFiles(directory).Where(f => !IsPartialOrSystemFile(Path.GetFileName(f)) && !IsLink(f))
            : [];

    // "._name" is what macOS writes beside "name" on a FAT32 or exFAT drive
    private static bool IsPartialOrSystemFile(string name) =>
        name.StartsWith(MediaFileNames.PartialPrefix, StringComparison.Ordinal)
        || name.StartsWith("._", StringComparison.Ordinal)
        || name.ToLowerInvariant() is ".ds_store" or "thumbs.db" or "desktop.ini";

    /// <summary>The drive is untrusted, and a link (or junction) on it could point at any file on this machine.</summary>
    private static bool IsLink(string path) =>
        (File.Exists(path) || Directory.Exists(path)) && File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint);
}

/// <summary>
/// Copies media files between this device and a store.
/// </summary>
public class MediaCopier(LcmMediaService mediaService, ILogger<MediaCopier> logger)
{
    /// <summary>
    /// Sends the store every file it lacks or has a damaged copy of. A file that fails is skipped, so it can't block
    /// the rest.
    /// </summary>
    /// <param name="onProgress">Called before each file with how many are done, and how many there are.</param>
    public async Task<MediaCopyCounts> Push(IMediaStore store, Action<int, int>? onProgress = null)
    {
        var held = await store.FileLengths();
        var copied = 0;
        var failed = 0;
        var toSend = (await mediaService.MediaForLocalSync()).Cached
            .Where(r => !held.TryGetValue(r.Id, out var length) || !LcmMediaService.CanHaveLength(r, length)).ToArray();
        foreach (var resource in toSend)
        {
            onProgress?.Invoke(copied + failed, toSend.Length);
            try
            {
                await using var content = File.OpenRead(resource.LocalPath!);
                LcmMediaService.EnsureCanHaveLength(resource, content.Length);
                await store.Put(resource.Id, content, resource.Metadata?.Filename ?? Path.GetFileName(resource.LocalPath!));
                copied++;
            }
            catch (Exception e) when (e is not (MediaCopyStoppedException or OperationCanceledException))
            {
                failed++;
                logger.LogWarning(e, "Failed to copy media file {ResourceId} for local sync", resource.Id);
            }
        }
        return new MediaCopyCounts(copied, failed);
    }

    /// <summary>
    /// Takes every file this device lacks, or has a damaged copy of, for resources the project uses. A file that fails
    /// is skipped, so it can't block the rest.
    /// </summary>
    /// <param name="onProgress">Called before each file with how many are done, and how many there are.</param>
    public async Task<MediaCopyCounts> PullAll(IMediaStore store, Action<int, int>? onProgress = null)
    {
        var available = await store.FileLengths();
        var copied = 0;
        var failed = 0;
        var toTake = (await mediaService.MediaForLocalSync()).Wanted.Where(r => available.ContainsKey(r.Id)).ToArray();
        for (var i = 0; i < toTake.Length; i++)
        {
            var resource = toTake[i];
            onProgress?.Invoke(i, toTake.Length);
            try
            {
                // before the file is fetched, because that can take long
                LcmMediaService.EnsureCanHaveLength(resource, available[resource.Id]);
                await using var media = await store.Get(resource.Id);
                if (media is not null && await mediaService.AddLocalCopy(resource.Id, media.Content, media.FileName)) copied++;
            }
            catch (Exception e) when (e is not (MediaCopyStoppedException or OperationCanceledException))
            {
                failed++;
                logger.LogWarning(e, "Failed to copy media file {ResourceId} from local sync", resource.Id);
            }
        }
        return new MediaCopyCounts(copied, failed);
    }
}
