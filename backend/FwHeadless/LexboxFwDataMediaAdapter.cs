using FwDataMiniLcmBridge.Media;
using FwHeadless.Media;
using LexCore.Entities;
using LexCore.Exceptions;
using Microsoft.Extensions.Options;
using MiniLcm;
using MiniLcm.Media;
using SIL.LCModel;
using MediaFile = LexCore.Entities.MediaFile;

namespace FwHeadless;

//will be used to lookup ids from lexbox db based on the MediaUri
public class LexboxFwDataMediaAdapter(IOptions<FwHeadlessConfig> config, MediaFileService mediaFileService) : IMediaAdapter
{
    public string LinkedFilesFolder(LcmCache cache) => MediaFilePath.LinkedFilesFolder(cache.ProjectId.ProjectFolder);

    public MediaUri MediaUriFromPath(string path, LcmCache cache)
    {
        if (!Path.IsPathRooted(path)) throw new ArgumentException("Path must be absolute, " + path, nameof(path));
        // Resolve via the Files row, not the file on disk: a pending row reserves the anticipated path of a
        // not-yet-uploaded binary, so the file may legitimately be absent while the reference is still valid.
        // A path with a row (pending or backed) resolves to its MediaUri; a path with neither row nor file
        // reads back as the not-found sentinel, same as the no-row case did before.
        var projectId = config.Value.LexboxProjectId(cache);
        var mediaFile = mediaFileService.FindMediaFile(projectId, path);
        if (mediaFile is null && MediaFilePath.OfFileThatStayed(path, LinkedFilesFolder(cache)) is { } ourPath && ourPath != path)
            mediaFile = mediaFileService.FindMediaFile(projectId, ourPath);
        return mediaFile is null ? MediaUri.NotFound : MediaUriForMediaFile(mediaFile);
    }

    public string? PathFromMediaUri(MediaUri mediaUri, LcmCache cache)
    {
        var mediaFile = mediaFileService.FindMediaFile(mediaUri.FileId);
        if (mediaFile is null) return null;
        var fullFilePath = Path.Join(cache.ProjectId.ProjectFolder, mediaFile.Filename);
        return fullFilePath;
    }

    private MediaUri MediaUriForMediaFile(MediaFile mediaFile)
    {
        return new MediaUri(mediaFile.Id, config.Value.MediaFileAuthority);
    }
}
