using System.Security.Cryptography;
using LcmCrdt.MediaServer;

namespace FwLiteShared.LocalSync.Hosting;

/// <summary>
/// A file on its way from another device, on whichever side receives it. What has arrived is kept in a temporary file
/// named by the content that's expected, so a copy that was cut off goes on where it stopped, also after a restart.
/// </summary>
internal sealed class PartialMediaFile
{
    /// <summary>Files travel in pieces, so that neither side ever holds a whole one in memory.</summary>
    public const int PieceSize = 256 * 1024;

    private const string Prefix = MediaFileNames.PartialPrefix + "wifi-";
    private static readonly TimeSpan KeepFor = TimeSpan.FromDays(7);
    private static readonly SemaphoreSlim WriteLock = new(1, 1);

    /// <summary>Left free for everything else on the device, first of all the project itself.</summary>
    public const long SpaceToKeepFree = 100 * 1024 * 1024;

    private readonly string _folder;
    private readonly string _path;
    private readonly long _length;
    private readonly byte[] _hash;
    private readonly long _spaceToKeepFree;

    /// <exception cref="InvalidDataException">The other device sent a description that can't be right.</exception>
    public PartialMediaFile(string folder, Guid resourceId, MediaFileInfo file, long spaceToKeepFree = SpaceToKeepFree)
    {
        try
        {
            _hash = Convert.FromHexString(file.Sha256);
        }
        catch (FormatException e)
        {
            throw new InvalidDataException("Not a SHA-256 hash", e);
        }
        if (_hash.Length != SHA256.HashSizeInBytes || file.Length is < 0 or > long.MaxValue / 2) throw new InvalidDataException("Not a description of a file");
        _folder = folder;
        _spaceToKeepFree = spaceToKeepFree;
        _length = file.Length;
        _path = Path.Combine(folder, $"{Prefix}{resourceId:N}-{_length}-{Convert.ToHexStringLower(_hash.AsSpan(0, 16))}");
    }

    public long Received => new FileInfo(_path) is { Exists: true } file ? file.Length : 0;

    public bool IsComplete => Received == _length;

    /// <summary>Adds a piece, unless it isn't the next one (another device may be sending the same file).</summary>
    /// <returns>How much has been received now.</returns>
    public async Task<long> Append(long offset, ReadOnlyMemory<byte> piece)
    {
        await WriteLock.WaitAsync();
        try
        {
            var received = Received;
            if (piece.IsEmpty || offset != received) return received;
            if (piece.Length > _length - received) throw new InvalidDataException("More was sent than the file is long");
            Directory.CreateDirectory(_folder);
            EnsureSpace(_length - received + _length);
            await using var file = new FileStream(_path, FileMode.Append, FileAccess.Write, FileShare.None);
            await file.WriteAsync(piece);
            return received + piece.Length;
        }
        finally
        {
            WriteLock.Release();
        }
    }

    /// <summary>Opens the complete file for a last copy to its final place, and removes it once that is closed.</summary>
    /// <exception cref="InvalidDataException">It isn't the file that was described; the next attempt starts over.</exception>
    public async Task<Stream> OpenComplete()
    {
        Directory.CreateDirectory(_folder);
        var file = new FileStream(_path, FileMode.OpenOrCreate, FileAccess.Read, FileShare.None, 4096, FileOptions.DeleteOnClose);
        try
        {
            if (file.Length != _length || !(await SHA256.HashDataAsync(file)).AsSpan().SequenceEqual(_hash))
                throw new InvalidDataException("The received file differs from the one that was sent");
            file.Position = 0;
            return file;
        }
        catch
        {
            await file.DisposeAsync();
            throw;
        }
    }

    /// <summary>Removes what's left of copies that nobody went on with.</summary>
    public static void DeleteAbandoned(string folder)
    {
        if (!Directory.Exists(folder)) return;
        foreach (var file in Directory.EnumerateFiles(folder, Prefix + "*"))
        {
            if (DateTime.UtcNow - File.GetLastWriteTimeUtc(file) <= KeepFor) continue;
            try
            {
                File.Delete(file);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                // it only takes up space
            }
        }
    }

    private void EnsureSpace(long needed)
    {
        long free;
        try
        {
            var path = Path.GetFullPath(_folder);
            free = new DriveInfo(OperatingSystem.IsWindows() ? Path.GetPathRoot(path)! : path).AvailableFreeSpace;
        }
        catch (Exception e) when (e is IOException or ArgumentException or UnauthorizedAccessException)
        {
            return; // unknown, e.g. on a network share
        }
        if (free - needed < _spaceToKeepFree) throw new NotEnoughSpaceException();
    }
}

public sealed class NotEnoughSpaceException() : MediaCopyStoppedException("There isn't enough space left for more pictures and recordings");
