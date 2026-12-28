using System.Security.Cryptography;
using LcmCrdt;
using LcmCrdt.MediaServer;
using MiniLcm.Media;
using SIL.Harmony.Resource;

namespace FwLiteShared.LocalSync.Hosting;

/// <summary>
/// The media side of a local sync host, beside <see cref="LocalSyncHost"/> for the commits. Like that, it serves only the
/// hosted project, and approval is checked before these handlers are reached.
/// </summary>
public class LocalSyncMediaHost(LcmMediaService mediaService, CurrentProjectService currentProjectService)
{
    public async Task<Dictionary<Guid, long>> FileLengths(Guid projectId)
    {
        AssertHosted(projectId);
        PartialMediaFile.DeleteAbandoned(mediaService.ProjectResourceCachePath);
        return (await mediaService.MediaForLocalSync()).Cached.ToDictionary(r => r.Id, r => new FileInfo(r.LocalPath!).Length);
    }

    /// <returns>null if the host has no file for this id, or it isn't one of the hosted project</returns>
    public async Task<MediaFileInfo?> Describe(Guid projectId, Guid resourceId)
    {
        AssertHosted(projectId);
        if (await WithFile(resourceId) is not { } resource) return null;
        await using var file = File.OpenRead(resource.LocalPath!);
        return await Describe(resource.Metadata?.Filename ?? Path.GetFileName(resource.LocalPath!), file);
    }

    internal static async Task<MediaFileInfo> Describe(string fileName, Stream file) =>
        new(fileName, file.Length, Convert.ToHexStringLower(await SHA256.HashDataAsync(file)));

    /// <returns>At most <see cref="PartialMediaFile.PieceSize"/> bytes; null like <see cref="Describe(Guid, Guid)"/>.</returns>
    public async Task<byte[]?> ReadPiece(Guid projectId, Guid resourceId, long offset)
    {
        AssertHosted(projectId);
        if (await WithFile(resourceId) is not { } resource) return null;
        await using var file = File.OpenRead(resource.LocalPath!);
        if (offset < 0 || offset > file.Length) throw new InvalidDataException("The file isn't that long");
        file.Position = offset;
        var piece = new byte[Math.Min(PartialMediaFile.PieceSize, file.Length - offset)];
        await file.ReadExactlyAsync(piece);
        return piece;
    }

    /// <param name="piece">Empty to only ask how much of the file the host has.</param>
    /// <returns>null if the hosted project has no such picture or recording</returns>
    /// <exception cref="InvalidDataException">The file is damaged, or can't be the one of this resource.</exception>
    public async Task<MediaReceived?> Receive(Guid projectId, Guid resourceId, MediaFileInfo file, long offset, ReadOnlyMemory<byte> piece)
    {
        AssertHosted(projectId);
        if (await mediaService.ResourceForLocalSync(resourceId) is not { } resource) return null;
        if (LcmMediaService.HasUsableFile(resource)) return new MediaReceived(file.Length);
        LcmMediaService.EnsureCanHaveLength(resource, file.Length);

        var partial = new PartialMediaFile(mediaService.ProjectResourceCachePath, resourceId, file);
        var received = await partial.Append(offset, piece);
        // also when it had all arrived before, but the app was closed at that point
        if (partial.IsComplete)
        {
            await using var content = await partial.OpenComplete();
            await mediaService.AddLocalCopy(resourceId, content, file.FileName);
        }
        return new MediaReceived(received);
    }

    private async Task<HarmonyResource<LcmFileMetadata>?> WithFile(Guid resourceId) =>
        await mediaService.ResourceForLocalSync(resourceId) is { Local: true } resource && File.Exists(resource.LocalPath) ? resource : null;

    private void AssertHosted(Guid projectId)
    {
        var hostedId = currentProjectService.ProjectData.Id;
        if (projectId != hostedId) throw new LocalSyncProjectNotFoundException(projectId, hostedId);
    }
}
