using System.Text;
using FwHeadless.Controllers;

namespace FwHeadless.Media;

/// <summary>
/// <see cref="LexCore.Entities.MediaFile.Filename"/> is a repo-relative path that is matched against
/// other paths by exact string comparison, so it must be canonicalised to a single separator convention
/// regardless of the OS that produced it (fw-headless runs on Linux '/', dev/test on Windows '\').
/// Otherwise a row stored under one convention fails to match its on-disk file and its Id — which anchors
/// the file in the CRDT/FwData bridge — gets churned into a fresh Guid.
/// </summary>
public static class MediaFilePath
{
    /// <summary>
    /// Where the server has a project's pictures and recordings. Send/Receive only carries the files that are here. In FieldWorks the user
    /// can choose another folder (LangProject.LinkedFilesRootDir), but that is on their computer.
    /// </summary>
    public static string LinkedFilesFolder(string fwDataFolder) => Path.Join(fwDataFolder, MediaFileController.LinkedFiles);

    /// <summary>
    /// When a user chooses another folder, FieldWorks can leave the files where they are. Pictures then get a full path on that computer,
    /// but Send/Receive has brought the file to our folder.
    /// </summary>
    /// <returns>Where the file is here, null if the path isn't in any LinkedFiles folder</returns>
    public static string? OfFileThatStayed(string path, string linkedFilesFolder)
    {
        const string folder = $"/{MediaFileController.LinkedFiles}/";
        path = Normalize(path);
        var start = path.LastIndexOf(folder, StringComparison.OrdinalIgnoreCase);
        return start < 0 ? null : Path.Join(linkedFilesFolder, path[(start + folder.Length)..]);
    }

    public static string Normalize(string path) => path.Replace('\\', '/');

    /// <summary>
    /// The same name in a folder of its own, like an upload. For a file that isn't there: FieldWorks may give its name to another one.
    /// </summary>
    public static string InOwnFolder(string path, Guid fileId)
    {
        if (IsInOwnFolder(path, fileId)) return path;
        var name = Normalize(path).Split('/')[^1];
        return $"{Normalize(path)[..^name.Length]}{fileId}/{name}";
    }

    public static bool IsInOwnFolder(string path, Guid fileId) => Normalize(path).Split('/') is [.., var folder, _] && folder == fileId.ToString();

    // NFC like FLEx names recordings (LabeledMultiStringView.CreateNewSoundFilename); other FLEx media keeps the source spelling.
    public static string ForUpload(string subfolder, Guid fileId, string filename) =>
        Normalize(Path.Join(MediaFileController.LinkedFiles, subfolder, fileId.ToString(), filename.Normalize(NormalizationForm.FormC)));
}
