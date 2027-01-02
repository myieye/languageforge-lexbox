using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace FwLiteShared.LocalSync.Hosting;

/// <summary>
/// The media of a local sync host, seen from a joiner. A file travels in pieces, and each piece is a request of its own
/// with the session token, so a device that's no longer approved gets nothing more, and a lost connection costs one piece.
/// </summary>
/// <param name="partialsFolder">Where files that haven't arrived completely are kept.</param>
internal sealed class HttpMediaStore(
    HttpClient client,
    Guid projectId,
    string partialsFolder,
    TimeSpan requestTimeout,
    long spaceToKeepFree,
    CancellationToken cancellationToken) : IMediaStore
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public async Task<IReadOnlyDictionary<Guid, long>> FileLengths()
    {
        PartialMediaFile.DeleteAbandoned(partialsFolder);
        return await Get<Dictionary<Guid, long>>(ProjectPath) ?? [];
    }

    public async Task<StoredMedia?> Get(Guid resourceId)
    {
        var file = await Get<MediaFileInfo>(ResourcePath(resourceId)) ?? throw new InvalidDataException("The host sent an empty description");
        var partial = new PartialMediaFile(partialsFolder, resourceId, file, spaceToKeepFree);
        while (!partial.IsComplete)
        {
            var offset = partial.Received;
            var piece = await Send(HttpMethod.Get, $"{ResourcePath(resourceId)}/piece?offset={offset}", content: null,
                async response => await response.Content.ReadAsByteArrayAsync(cancellationToken));
            if (piece.Length == 0) throw new InvalidDataException("The host's file is shorter than it said");
            await partial.Append(offset, piece);
        }
        return new StoredMedia(await partial.OpenComplete(), file.FileName);
    }

    public async Task Put(Guid resourceId, Stream content, string fileName)
    {
        var file = await LocalSyncMediaHost.Describe(fileName, content);
        var path = $"{ResourcePath(resourceId)}?name={Uri.EscapeDataString(fileName)}&length={file.Length}&sha256={file.Sha256}";
        var received = await PutPiece(path, 0, ReadOnlyMemory<byte>.Empty);
        var buffer = new byte[PartialMediaFile.PieceSize];
        while (received < file.Length)
        {
            content.Position = received;
            var read = await content.ReadAtLeastAsync(buffer, buffer.Length, throwOnEndOfStream: false, cancellationToken);
            var before = received;
            received = await PutPiece(path, before, buffer.AsMemory(0, read));
            if (received <= before) throw new InvalidDataException("The host didn't keep a piece of the file");
        }
    }

    private async Task<long> PutPiece(string path, long offset, ReadOnlyMemory<byte> piece)
    {
        using var content = new ReadOnlyMemoryContent(piece);
        return (await Send(HttpMethod.Put, $"{path}&offset={offset}", content,
            async response => await response.Content.ReadFromJsonAsync<MediaReceived>(Json, cancellationToken)))?.Received ?? 0;
    }

    private string ProjectPath => $"{LocalSyncProtocol.MediaPath}/{projectId}";
    private string ResourcePath(Guid resourceId) => $"{ProjectPath}/{resourceId}";

    private async Task<T?> Get<T>(string path) =>
        await Send(HttpMethod.Get, path, content: null, async response => await response.Content.ReadFromJsonAsync<T>(Json, cancellationToken));

    /// <exception cref="MediaCopyStoppedException">The host can't be reached, or no longer accepts this device.</exception>
    /// <exception cref="HttpRequestException">The host refused this one request.</exception>
    private async Task<T> Send<T>(HttpMethod method, string path, HttpContent? content, Func<HttpResponseMessage, Task<T>> read)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(requestTimeout);
        using var request = new HttpRequestMessage(method, path) { Content = content };
        try
        {
            // the whole response, which HttpClient limits (see LocalSyncJoiner), arrives before the timeout ends
            using var response = await client.SendAsync(request, HttpCompletionOption.ResponseContentRead, timeout.Token);
            if (response.StatusCode == HttpStatusCode.InsufficientStorage) throw new NotEnoughSpaceException();
            response.EnsureSuccessStatusCode();
            return await read(response);
        }
        catch (OperationCanceledException e) when (!cancellationToken.IsCancellationRequested)
        {
            throw new MediaCopyStoppedException("The host didn't answer in time", e);
        }
        catch (HttpRequestException e) when (e.StatusCode is null or HttpStatusCode.Unauthorized)
        {
            throw new MediaCopyStoppedException("The connection to the host was lost", e);
        }
    }
}
