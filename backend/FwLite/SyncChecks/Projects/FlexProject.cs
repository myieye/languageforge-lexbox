using System.Security.Cryptography;
using FwDataMiniLcmBridge;
using FwDataMiniLcmBridge.Api;
using SyncChecks.RawFwData;

namespace SyncChecks.Projects;

/// <summary>A FLEx project in a <see cref="Workspace"/>.</summary>
public class FlexProject(FwDataProject project, FwDataFactory factory)
{
    // Closing a project adds its writing systems to the files all projects share, and liblcm throws when another one just added the same
    private static readonly SemaphoreSlim CloseLock = new(1);

    private (string Hash, RawProject Files)? _lastRead;

    public FwDataProject Project => project;

    public FwDataMiniLcmApi Open() => factory.GetFwDataMiniLcmApi(project, saveOnDispose: false);

    /// <summary>
    /// liblcm writes the .fwdata file on another thread and writing systems only on closing, so files are complete only after this.
    /// The product doesn't wait like this. Use it to read files, never to prove that the product saves in time.
    /// </summary>
    public async Task CloseAndWaitUntilWritten()
    {
        await CloseLock.WaitAsync();
        try
        {
            await factory.CloseProjectAsync(project);
        }
        finally
        {
            CloseLock.Release();
        }
    }

    /// <summary>What the files hold now. Returns the same object as last time if no file has changed since.</summary>
    public RawProject ReadFiles()
    {
        var hash = HashFiles();
        if (_lastRead?.Hash != hash) _lastRead = (hash, RawProject.Load(project));
        return _lastRead.Value.Files;
    }

    private string HashFiles()
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        foreach (var path in Directory.EnumerateFiles(project.ProjectFolder, "*", SearchOption.AllDirectories).Order(StringComparer.Ordinal))
        {
            if (IgnoredDifferences.IsIgnoredFile(path)) continue;
            hash.AppendData(System.Text.Encoding.UTF8.GetBytes(path));
            hash.AppendData(File.ReadAllBytes(path));
        }
        return Convert.ToHexString(hash.GetHashAndReset());
    }
}
