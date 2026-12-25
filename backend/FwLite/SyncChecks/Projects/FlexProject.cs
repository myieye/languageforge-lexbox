using System.Security.Cryptography;
using FwDataMiniLcmBridge;
using FwDataMiniLcmBridge.Api;
using SIL.LCModel.Infrastructure;
using SyncChecks.GeneratedProjects;
using SyncChecks.RawFwData;

namespace SyncChecks.Projects;

/// <summary>A FLEx project in a <see cref="Workspace"/>.</summary>
/// <param name="original">The project this one is a copy of. While the copy is unchanged, its files needn't be parsed again.</param>
public class FlexProject(FwDataProject project, FwDataFactory factory, FlexProject? original = null)
{
    // Closing a project adds its writing systems to the files all projects share, and liblcm throws when another one just added the same
    private static readonly SemaphoreSlim CloseLock = new(1);

    private (string Hash, RawProject Files)? _lastRead = original?.ReadLast();

    public FwDataProject Project => project;

    /// <summary>The state of the last sync, which FwHeadless keeps beside the project</summary>
    public string SyncedStatePath => Path.Combine(project.ProjectsPath, $"{project.Name}_snapshot.json");

    public FwDataMiniLcmApi Open()
    {
        var api = factory.GetFwDataMiniLcmApi(project, saveOnDispose: false);
        api.ReadCustomFieldValues = true;
        return api;
    }

    /// <summary>Changes the project the way FLEx does, without any FwLite code, and closes it.</summary>
    public async Task Edit(Action<ProjectEditor> edit)
    {
        using (var api = Open())
        {
            // Edits that users can undo also date the entry
            UndoableUnitOfWorkHelper.Do("Undo", "Redo", api.Cache.ActionHandlerAccessor, () => edit(new ProjectEditor(api.Cache, "edited")));
            // Writing systems are saved only if something says so
            lock (ProcessHome.WritingSystemsLock) api.Cache.ServiceLocator.WritingSystemManager.Save();
            api.Save();
        }
        await CloseAndWaitUntilWritten();
    }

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

    private (string Hash, RawProject Files) ReadLast()
    {
        ReadFiles();
        return _lastRead!.Value;
    }

    private string HashFiles()
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        foreach (var path in Directory.EnumerateFiles(project.ProjectFolder, "*", SearchOption.AllDirectories).Order(StringComparer.Ordinal))
        {
            if (IgnoredDifferences.IsIgnoredFile(path)) continue;
            hash.AppendData(System.Text.Encoding.UTF8.GetBytes(Path.GetRelativePath(project.ProjectFolder, path)));
            hash.AppendData(File.ReadAllBytes(path));
        }
        return Convert.ToHexString(hash.GetHashAndReset());
    }
}
