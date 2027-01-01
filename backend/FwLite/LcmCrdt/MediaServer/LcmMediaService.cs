using System.Runtime.ExceptionServices;
using SIL.Harmony.Config;
using System.Collections.Concurrent;
using System.Net;
using System.Net.Mime;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using MiniLcm.Project;
using Refit;
using SIL.Harmony;
using SIL.Harmony.Core;
using SIL.Harmony.Db;
using SIL.Harmony.Resource;
using LcmCrdt.Harmony;
using LcmCrdt.RemoteSync;
using Microsoft.Extensions.Logging;
using MiniLcm.Media;

namespace LcmCrdt.MediaServer;

public partial class LcmMediaService(
    ResourceService<LcmFileMetadata> resourceService,
    CurrentProjectService currentProjectService,
    DataModel dataModel,
    HarmonyChangeWriter changeWriter,
    IOptions<LcmCrdtConfig> config,
    IRefitHttpServiceFactory refitFactory,
    IServerHttpClientProvider httpClientProvider,
    IDbContextFactory<LcmCrdtDbContext> dbContextFactory,
    ILogger<LcmMediaService> logger
) : IRemoteResourceService<LcmFileMetadata>
{
    public async Task<HarmonyResource<LcmFileMetadata>[]> AllResources()
    {
        var resources = await resourceService.AllResources();
        return [.. resources
            .OrderBy(r => r.Metadata?.Filename is null)
            .ThenBy(r => r.Metadata?.Filename)
            .ThenBy(r => r.Id)
        ];
    }

    /// <summary>
    /// <see cref="AllResources"/> without the copies this device still has of files deleted on another device.
    /// </summary>
    public async Task<HarmonyResource<LcmFileMetadata>[]> ResourcesInProject()
    {
        var pendingUpload = (await resourceService.ListResourcesPendingUpload()).Select(r => r.Id).ToHashSet();
        return [.. (await AllResources()).Where(r => !r.Local || r.Remote || pendingUpload.Contains(r.Id))];
    }

    /// <summary>
    /// should only be used in fw-headless for files which already exist in the lexbox db
    /// </summary>
    public async Task AddExistingRemoteResource(Guid fileId, string localPath, LcmFileMetadata metadata)
    {
        await resourceService.AddExistingRemoteResource(localPath,
            currentProjectService.ProjectData.ClientId,
            fileId,
            fileId.ToString("N"),
            metadata,
            changeWriter.NewMetadata());
    }

    public async ValueTask AddMissingMetadata(HarmonyResource<LcmFileMetadata> resource, LcmFileMetadata metadata)
    {
        if (resource.Metadata is not null) return;
        await resourceService.SetResourceMetadata(resource.Id, currentProjectService.ProjectData.ClientId, metadata, changeWriter.NewMetadata());
    }

    /// <summary>The ids of all resources that were deleted and not added again</summary>
    public async Task<Guid[]> DeletedResources()
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync();
        var resources = dbContext.Set<RemoteResource<LcmFileMetadata>>().Where(r => r.DeletedAt == null).Select(r => r.Id);
        return await dbContext.Set<ObjectSnapshot>()
            .Where(s => s.EntityIsDeleted && s.TypeName == RemoteResource<LcmFileMetadata>.TypeName && !resources.Contains(s.EntityId))
            .Select(s => s.EntityId).Distinct().ToArrayAsync();
    }

    /// <summary>
    /// The ids of all files that anything in the project refers to now, perhaps with a few others.
    /// Finds them in the stored JSON, which is a lot faster than loading all words.
    /// </summary>
    public async Task<HashSet<Guid>> FilesInUse()
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync();
        // the row of each object that isn't deleted has the id of its newest snapshot
        var newestSnapshots = dbContext.Model.GetEntityTypes()
            .Where(type => type.FindProperty(ObjectSnapshot.ShadowRefName) is not null)
            .Select(type => $"SELECT \"{ObjectSnapshot.ShadowRefName}\" FROM \"{type.GetTableName()}\"");
        var objects = dbContext.Database.SqlQueryRaw<string>(
            $"""
             SELECT "Entity" AS "Value" FROM "Snapshots"
             WHERE instr("Entity", '{MediaUri.Scheme}://') > 0 AND "Id" IN ({string.Join(" UNION ALL ", newestSnapshots)})
             """);
        var files = new HashSet<Guid>();
        await foreach (var json in objects.AsAsyncEnumerable())
        {
            foreach (var uri in MediaUriInJson.EnumerateMatches(json))
            foreach (var id in GuidInUri.EnumerateMatches(json.AsSpan(uri.Index, uri.Length)))
                files.Add(Guid.Parse(json.AsSpan(uri.Index + id.Index, id.Length)));
        }
        return files;
    }

    [GeneratedRegex(MediaUri.Scheme + "://[^\"]*")]
    private static partial Regex MediaUriInJson { get; }

    [GeneratedRegex("[0-9a-f]{8}-?(?:[0-9a-f]{4}-?){3}[0-9a-f]{12}", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex GuidInUri { get; }

    /// <summary>
    /// For a file that the server no longer has, although the project uses it. Its resource waits for an upload again,
    /// also if it was deleted, so the next device that syncs and still has the file uploads it. Its id stays, so whatever uses it stays as it is.
    /// </summary>
    /// <param name="fallback">used if the resource has no metadata</param>
    /// <param name="maxSize">a larger file isn't asked for. The server would refuse it, and older clients then don't upload anything else</param>
    public async Task AskForUploadAgain(Guid fileId, LcmFileMetadata? fallback, long maxSize)
    {
        var resource = await dataModel.GetLatest<RemoteResource<LcmFileMetadata>>(fileId);
        // without a name it could neither be uploaded nor get a path in FieldWorks
        if (resource is null || (resource.Metadata ?? fallback) is not { } metadata) return;
        // the server records its own files with their path, but only accepts uploads with a plain name
        var filename = metadata.Filename.Split('/', '\\')[^1];
        if (!MediaFilename.IsValid(filename) || (fallback?.SizeInBytes ?? metadata.SizeInBytes) > maxSize) return;
        if (resource.DeletedAt is null) await DeleteResource(fileId);
        await changeWriter.AddChange(new CreateRemoteResourcePendingUploadChange<LcmFileMetadata>(fileId, metadata with
        {
            Filename = filename,
            // it may have been replaced in FieldWorks since this was recorded
            SizeInBytes = null
        }));
    }

    /// <summary>For a file that reached the server in another way than by an upload</summary>
    public async Task MarkAsUploaded(Guid fileId)
    {
        await changeWriter.AddChange(new RemoteResourceUploadedChange<LcmFileMetadata>(fileId, fileId.ToString("N")));
    }

    public async Task DeleteResource(Guid fileId)
    {
        await resourceService.DeleteResource(currentProjectService.ProjectData.ClientId, fileId, changeWriter.NewMetadata());
    }

    /// <summary>
    /// Return a stream for the file. When <paramref name="downloadIfMissing"/> is true (the default),
    /// a file that is not cached locally will be downloaded first.
    /// </summary>
    /// <param name="fileId">media file Id</param>
    /// <param name="downloadIfMissing">When false, returns <see cref="ReadFileResult.NotFound"/> if the file is not already cached locally.</param>
    /// <exception cref="FileNotFoundException"></exception>
    // Coalesces concurrent downloads of the same file into one shared task. Without this, two
    // requests for a not-yet-cached file (e.g. the UI loading a picture more than once at first
    // render) both see no local resource and both call DownloadResource, whose AddLocalResource
    // inserts a LocalResource keyed by the file id — the second insert then fails with
    // "UNIQUE constraint failed: LocalResource.Id". The first caller starts the task; others
    // await the same one. Keyed by file id (a unique Guid), so different files still download in
    // parallel.
    private static readonly ConcurrentDictionary<Guid, Task<LocalResource>> DownloadTasks = new();

    public async Task<ReadFileResponse> GetFileStream(Guid fileId, bool downloadIfMissing = true)
    {
        var localResource = await resourceService.GetLocalResource(fileId);
        if (localResource is null || await IsLostButRemote(localResource))
        {
            if (!downloadIfMissing) return new ReadFileResponse(ReadFileResult.NotFound);
            switch (await resourceService.GetResource(fileId))
            {
                case null: // deleted or unknown
                    return new ReadFileResponse(ReadFileResult.NotFound);
                case { Remote: false }:
                    return new ReadFileResponse(ReadFileResult.NotUploaded);
            }
            try
            {
                localResource = await GetOrStartDownload(fileId);
            }
            catch
            {
                // Did the download fail because we're offline or logged out? Return an explicit result
                // so that the frontend can display some appropriate UI. If we're online and yet the download
                // failed, then that's a real error that should be rethrown.
                switch (await httpClientProvider.ConnectionStatus())
                {
                    case ConnectionStatus.Offline:
                        return new ReadFileResponse(ReadFileResult.Offline);
                    case ConnectionStatus.NotLoggedIn:
                        return new ReadFileResponse(ReadFileResult.NotLoggedIn);
                    default:
                        throw;
                }
            }
        }
        if (!File.Exists(localResource.LocalPath))
            throw new FileNotFoundException($"Unable to find the file with Id {fileId}", localResource.LocalPath);
        return new(File.OpenRead(localResource.LocalPath), Path.GetFileName(localResource.LocalPath));
    }

    // Single-flight download starter. Uses the *value* overload of GetOrAdd, not the factory
    // overload: ConcurrentDictionary may invoke a factory more than once under contention, and an
    // async factory with side effects would start a separate DownloadResource on each invocation —
    // the losing tasks still run and race to AddLocalResource, reintroducing the duplicate-key
    // insert. Handing GetOrAdd a not-yet-started TaskCompletionSource.Task means only the caller
    // whose task actually got stored kicks off the download; everyone else awaits that same task.
    private async Task<LocalResource> GetOrStartDownload(Guid fileId)
    {
        var tcs = new TaskCompletionSource<LocalResource>(TaskCreationOptions.RunContinuationsAsynchronously);
        var task = DownloadTasks.GetOrAdd(fileId, tcs.Task);
        if (task != tcs.Task) return await task;
        try
        {
            // Check again if we have it locally in case another thread committed it before we started.
            var resource = await resourceService.GetLocalResource(fileId);
            if (resource is not null && await IsLostButRemote(resource))
            {
                await ForgetLocalFile(fileId);
                resource = null;
            }
            resource ??= await DownloadUnlessItArrives(fileId);
            tcs.SetResult(resource);
            return resource;
        }
        catch (Exception e)
        {
            tcs.SetException(e);
            throw;
        }
        finally
        {
            // Once the download completes, we need to remove the task from the ConcurrentDictionary
            // so that a new download can be attempted later by a different thread. That way if the local
            // file is ever deleted (say, by being replaced with a different picture) a new download can start.
            DownloadTasks.TryRemove(fileId, out _);
        }
    }

    /// <summary>The recorded file is gone, for example because the cache was cleared, but Lexbox has it.</summary>
    private async Task<bool> IsLostButRemote(LocalResource local) =>
        !File.Exists(local.LocalPath) && await resourceService.GetResource(local.Id) is { Remote: true };

    /// <summary>Another device nearby may send the file during its download; then the download can't be recorded.</summary>
    private async Task<LocalResource> DownloadUnlessItArrives(Guid fileId)
    {
        try
        {
            return await resourceService.DownloadResource(fileId, this);
        }
        catch
        {
            if (await resourceService.GetLocalResource(fileId) is { } arrived) return arrived;
            throw;
        }
    }

    // Media files are proxied (lexbox -> FwHeadless). A cold request — e.g. the first one after the
    // backend starts, before its code paths are JIT-warmed — can exceed the proxy's timeout and come
    // back as 504 (or 502/503) even though the backend keeps working and warms up. Retrying a
    // transient failure a few times usually hits the now-warm backend and succeeds. A failed fetch
    // never reaches AddLocalResource, so retrying cannot reintroduce the duplicate-key insert.
    private const int MaxDownloadAttempts = 3;
    private static readonly HashSet<HttpStatusCode> TransientStatusCodes =
    [
        HttpStatusCode.RequestTimeout,      // 408
        HttpStatusCode.BadGateway,          // 502
        HttpStatusCode.ServiceUnavailable,  // 503
        HttpStatusCode.GatewayTimeout,      // 504
        (HttpStatusCode)520, // Non-standard status code used by Cloudflare for "Server returned unknown error", seen in CI
    ];

    private async Task<IMediaServerClient> MediaServerClient()
    {
        var httpClient = await httpClientProvider.GetHttpClient();
        var mediaClient = refitFactory.Service<IMediaServerClient>(httpClient);
        return mediaClient;
    }

    async Task<DownloadResult> IRemoteResourceService<LcmFileMetadata>.DownloadResource(string remoteId, string localResourceCachePath)
    {
        var projectResourceCachePath = ProjectResourceCachePath;
        Directory.CreateDirectory(projectResourceCachePath);
        var mediaClient = await MediaServerClient();
        var fileId = new Guid(remoteId);
        for (var attempt = 1; ; attempt++)
        {
            using var response = await mediaClient.DownloadFile(fileId);
            if (response.IsSuccessStatusCode)
            {
                await using var stream = await response.Content.ReadAsStreamAsync();
                if (stream is null) throw new FileNotFoundException(remoteId);
                var filename = response.Content.Headers.ContentDisposition?.FileName?.Replace("\"", "");
                filename = Path.GetFileName(filename);
                var tempPath = Path.Combine(projectResourceCachePath, MediaFileNames.PartialPrefix + Guid.NewGuid().ToString("N"));
                try
                {
                    await using (var tempFile = File.Create(tempPath))
                    {
                        await stream.CopyToAsync(tempFile);
                    }
                    var targetPath = Path.Combine(projectResourceCachePath, filename ?? remoteId);
                    return new DownloadResult(LocalMediaFiles.MoveToFreePath(tempPath, targetPath, await OwnedPaths()));
                }
                finally
                {
                    DeleteIfExists(tempPath);
                }
            }

            var statusCode = response.StatusCode;
            var reasonPhrase = response.ReasonPhrase;
            if (attempt >= MaxDownloadAttempts || !TransientStatusCodes.Contains(statusCode))
            {
                throw new Exception($"Failed to download file {fileId}: {statusCode} {reasonPhrase}");
            }

            await Task.Delay(TimeSpan.FromMilliseconds(200));
        }
    }

    public string ProjectResourceCachePath => config.Value.ProjectResourceCachePath(currentProjectService.Project.Name);

    /// <summary>
    /// The names that aren't free for a new file, even if their file is missing. If a resource lost its name to a new file,
    /// it would show that file as its own, and upload it for everybody.
    /// </summary>
    /// <param name="restoring">A resource whose missing file came back, so that it gets its own name back.</param>
    private async Task<HashSet<string>> OwnedPaths(Guid? restoring = null)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync();
        // stored relative to the cache folder, or absolute if they are older or outside it
        var storedPaths = await dbContext.Set<LocalResource>().Where(r => r.Id != restoring).Select(r => r.LocalPath).ToArrayAsync();
        return LocalMediaFiles.PathSet(storedPaths.Select(path => Path.Combine(config.Value.LocalResourceCachePath(), path)));
    }

    async Task<UploadResult<LcmFileMetadata>> IRemoteResourceService<LcmFileMetadata>.UploadResource(Guid resourceId, string localPath, LcmFileMetadata? metadata)
    {
        var mediaClient = await MediaServerClient();
        var fileName = metadata?.Filename ?? Path.GetFileName(localPath);
        var response = await mediaClient.UploadFile(
            // No content type: the server types the upload from the filename's extension.
            new FileInfoPart(new FileInfo(localPath), fileName),
            projectId: currentProjectService.ProjectData.Id,
            fileId: resourceId.ToString("D"),
            filename: fileName);
        var uploadedMetadata = new LcmFileMetadata(fileName,
            response.Metadata?.MimeType ?? metadata?.MimeType ?? MediaTypeNames.Application.Octet,
            response.Metadata?.Author ?? metadata?.Author,
            response.Metadata?.UploadDate ?? metadata?.UploadDate,
            response.Metadata?.SizeInBytes ?? metadata?.SizeInBytes);
        return new UploadResult<LcmFileMetadata>(resourceId.ToString("N"), uploadedMetadata);
    }

    public async Task<(HarmonyResource<LcmFileMetadata> resource, bool newResource)> SaveFile(Stream stream, LcmFileMetadata metadata)
    {
        var projectResourceCachePath = ProjectResourceCachePath;
        Directory.CreateDirectory(projectResourceCachePath);
        var targetPath = Path.Combine(projectResourceCachePath, Path.GetFileName(metadata.Filename));
        // A file with the same name is only the same file if the bytes match; otherwise (two phones'
        // IMG_0001.jpg) save this one under a free name. metadata.Filename keeps the user's name.
        var tempPath = await LocalMediaFiles.CopyToTempFile(stream);
        string localPath;
        try
        {
            var ownedPaths = await OwnedPaths();
            var copies = LocalMediaFiles.ExistingCopies(tempPath, targetPath, ownedPaths).ToArray();
            if (copies.Length > 0)
            {
                // no row means the file was left behind (failed save, or a stale LocalPath, see #2693): don't reuse it.
                // Only a local copy means another device deleted it: other devices could never get the file under that id.
                var existing = (await resourceService.AllResources())
                    .FirstOrDefault(r => (r.Remote || r.Metadata is not null) && copies.Contains(r.LocalPath));
                if (existing is not null) return (existing, newResource: false);
            }
            localPath = LocalMediaFiles.MoveToFreePath(tempPath, targetPath, ownedPaths);
        }
        finally
        {
            LocalMediaFiles.DeleteIfExists(tempPath);
        }

        // measured, never taken from the caller: other devices refuse a file of another length
        metadata = metadata with { SizeInBytes = new FileInfo(localPath).Length };

        try
        {
            IRemoteResourceService<LcmFileMetadata>? remoteResourceService = null;
            if (await httpClientProvider.ConnectionStatus() == ConnectionStatus.Online) remoteResourceService = this;
            return (await resourceService.AddLocalResource(
                localPath,
                currentProjectService.ProjectData.ClientId,
                resourceService: remoteResourceService,
                metadata: metadata,
                commitMetadata: changeWriter.NewMetadata()
            ), newResource: true);
        }
        catch (Exception e)
        {
            logger.LogError(e, "Failed to record file {Filename}", metadata.Filename);
            File.Delete(localPath);
            throw;
        }
    }

    /// <summary>
    /// What local sync needs to know about this project's media, from one snapshot.
    /// </summary>
    /// <returns>Cached: resources whose files this device has, to offer to another device.
    /// Wanted: resources the project uses whose files this device doesn't have, or only a damaged one.</returns>
    public async Task<(HarmonyResource<LcmFileMetadata>[] Cached, HarmonyResource<LcmFileMetadata>[] Wanted)> MediaForLocalSync()
    {
        // AllResources is a full outer join of live resources and local copies: a local copy with no resource is a
        // deleted picture's leftover file (the deletion came in by sync), which mustn't travel to other devices.
        var all = await resourceService.AllResources();
        var pendingUpload = (await resourceService.ListResourcesPendingUpload()).Select(r => r.Id).ToHashSet();
        var inUse = all.Where(r => !r.Local || r.Remote || pendingUpload.Contains(r.Id)).ToArray();
        return ([.. inUse.Where(r => r.Local && File.Exists(r.LocalPath))], [.. inUse.Where(r => !HasUsableFile(r))]);
    }

    /// <summary>The same as <see cref="MediaForLocalSync"/>, for one resource; null when the project doesn't use it.</summary>
    public async Task<HarmonyResource<LcmFileMetadata>?> ResourceForLocalSync(Guid resourceId)
    {
        var resource = await resourceService.GetResource(resourceId);
        if (resource is null or { Local: false } or { Remote: true }) return resource;
        return (await resourceService.ListResourcesPendingUpload()).Any(r => r.Id == resourceId) ? resource : null;
    }

    public static bool HasUsableFile(HarmonyResource<LcmFileMetadata> resource) =>
        resource.Local && new FileInfo(resource.LocalPath) is { Exists: true } file && CanHaveLength(resource, file.Length);

    /// <summary>
    /// Whether a file of this length can be the resource's file, or must be damaged. Until the file is on Lexbox, every
    /// copy has the length recorded when it was added. After that, FieldWorks may have replaced it without the recorded
    /// length changing, so any length is possible. An empty file is always damaged, unless it was added empty.
    /// </summary>
    public static bool CanHaveLength(HarmonyResource<LcmFileMetadata> resource, long length)
    {
        var recorded = resource.Metadata?.SizeInBytes;
        if (length == recorded) return true;
        // files added before lengths were recorded have none
        return length > 0 && (resource.Remote || recorded is null);
    }

    /// <exception cref="InvalidDataException">the file is damaged, see <see cref="CanHaveLength"/></exception>
    public static void EnsureCanHaveLength(HarmonyResource<LcmFileMetadata> resource, long length)
    {
        if (!CanHaveLength(resource, length))
            throw new InvalidDataException($"The file of resource {resource.Id} is damaged: it has {length} bytes instead of {resource.Metadata?.SizeInBytes}");
    }

    /// <summary>
    /// Stores a file another device sent for a resource this project already knows, and records the local copy.
    /// This makes no commit and leaves the resource's upload state alone: a picture still waiting to upload to
    /// Lexbox stays pending, so it uploads from whichever device reaches Lexbox first.
    /// </summary>
    /// <returns>false if the resource is unknown or this device already has its file; a damaged one is replaced</returns>
    /// <exception cref="InvalidDataException">the received file is damaged; nothing is stored, so it can be sent again</exception>
    public async Task<bool> AddLocalCopy(Guid resourceId, Stream content, string fileName)
    {
        var resource = await ResourceForLocalSync(resourceId);
        if (resource is null || HasUsableFile(resource)) return false;

        var projectResourceCachePath = ProjectResourceCachePath;
        Directory.CreateDirectory(projectResourceCachePath);
        var name = MediaFileNames.MakeSafe(Path.GetFileName(resource.Metadata?.Filename ?? fileName));
        var tempPath = Path.Combine(projectResourceCachePath, MediaFileNames.PartialPrefix + Guid.NewGuid().ToString("N"));
        string? localPath = null;
        try
        {
            await using (var localFile = File.Create(tempPath))
            {
                await content.CopyToAsync(localFile);
                // after a power cut a file could have the right name and length, but not its content, and be uploaded for everybody
                localFile.Flush(flushToDisk: true);
            }
            var length = new FileInfo(tempPath).Length;
            EnsureCanHaveLength(resource, length);
            if (resource.Metadata?.SizeInBytes is { } recordedLength && recordedLength != length)
            {
                logger.LogInformation("Resource {ResourceId} has {Length} bytes instead of {RecordedLength}, probably replaced in FieldWorks",
                    resourceId, length, recordedLength);
            }
            localPath = LocalMediaFiles.MoveToFreePath(tempPath, Path.Combine(projectResourceCachePath, name), await OwnedPaths(restoring: resourceId));
            if (resource.Local) await ForgetLocalFile(resourceId);
            var recorded = await resourceService.AddLocalCopy(resourceId, localPath);
            if (Path.GetFullPath(recorded.LocalPath) == Path.GetFullPath(localPath)) return true;
            // another copy (e.g. a download) was recorded first and still has its file
            logger.LogInformation("Resource {ResourceId} was cached concurrently, discarding this copy", resourceId);
            DeleteIfExists(localPath);
            return false;
        }
        catch
        {
            DeleteIfExists(localPath);
            throw;
        }
        finally
        {
            DeleteIfExists(tempPath);
        }
    }

    /// <summary>
    /// Forgets a damaged or lost file, but leaves it on the disk: it can also be the intact file of another resource, which took
    /// the name while this one's file was missing.
    /// </summary>
    private async Task ForgetLocalFile(Guid resourceId)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync();
        await dbContext.Set<LocalResource>().Where(r => r.Id == resourceId).ExecuteDeleteAsync();
    }

    private static void DeleteIfExists(string? path)
    {
        if (path is not null && File.Exists(path)) File.Delete(path);
    }

    public async Task<int> CountPendingUploads() => (await resourceService.ListResourcesPendingUpload()).Length;

    /// <returns>Whether the server could be used. Nothing is uploaded unless this is <see cref="ConnectionStatus.Online"/>.</returns>
    public async Task<ConnectionStatus> UploadPendingResources()
    {
        var status = await httpClientProvider.ConnectionStatus();
        if (status != ConnectionStatus.Online) return status;
        var allPending = await resourceService.ListResourcesPendingUpload();
        // so that files that always time out aren't always the ones it stops at
        Random.Shared.Shuffle(allPending);
        var errors = new List<Exception>();
        // damaged ones last, because a nearby device may replace them during the uploads
        foreach (var pending in allPending.OrderByDescending(HasUsableFile))
        {
            // as it is now
            if (await ResourceForLocalSync(pending.Id) is not { Local: true, Remote: false } resource) continue;
            if (!HasUsableFile(resource))
            {
                // once anything is uploaded for it, no other device uploads its good copy
                logger.LogWarning("Didn't upload the file of resource {ResourceId}, because it's damaged or missing", resource.Id);
                continue;
            }
            try
            {
                await resourceService.UploadPendingResource(resource, currentProjectService.ProjectData.ClientId, this, changeWriter.NewMetadata());
            }
            // one that fails doesn't stop the others, unless they would fail too: each can take as long as the client waits
            catch (Exception e)
            {
                errors.Add(e);
                if (IsServerUnreachable(e) || errors.Count(IsTimeout) == 2) break;
            }
        }
        if (errors.Count == 1) ExceptionDispatchInfo.Throw(errors[0]);
        if (errors.Count > 1) throw new AggregateException(errors);
        return status;
    }

    // text sync waits for the uploads, and a gateway that times out can take a minute for each file
    private static bool IsTimeout(Exception error) =>
        error is OperationCanceledException || error is ApiException response && TransientStatusCodes.Contains(response.StatusCode);

    private static bool IsServerUnreachable(Exception? error) =>
        error is not null && (error is HttpRequestException
        {
            HttpRequestError: HttpRequestError.NameResolutionError or HttpRequestError.ConnectionError or HttpRequestError.SecureConnectionError
        } || IsServerUnreachable(error.InnerException));

    public async Task DownloadResources(IEnumerable<Guid> resourceIds)
    {
        await Parallel.ForEachAsync(resourceIds, new ParallelOptions()
        {
            MaxDegreeOfParallelism = 3
        }, async (resourceId, cancellationToken) =>
        {
            await GetOrStartDownload(resourceId);
        });
    }

    public async Task<LcmFileMetadata> GetFileMetadata(Guid fileId)
    {
        var resource = await resourceService.GetResource(fileId);
        if (resource is not { Metadata: not null })
        {
            var mediaClient = await MediaServerClient();
            return await mediaClient.GetFileMetadata(fileId);
        }
        return resource.Metadata;
    }
}
