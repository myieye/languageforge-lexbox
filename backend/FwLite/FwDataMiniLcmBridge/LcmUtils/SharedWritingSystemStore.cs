using SIL.LCModel.Core.WritingSystems;
using SIL.LCModel.Utils;
using SIL.WritingSystems;

namespace FwDataMiniLcmBridge.LcmUtils;

/// <summary>
/// The writing systems that all projects on this machine share, also those open in other apps.
/// liblcm uses one instance for every open project, but libpalaso's version isn't safe for that: it hands out its live
/// list and objects, and it assumes that nobody else adds a writing system between a project's lookup, add and save.
/// If somebody does, it throws, which stops a close or a new project halfway, or every load until a restart.
/// </summary>
/// <remarks>
/// The interface is listed again so that projects call the <see cref="CanSet"/> below; libpalaso's isn't virtual.
/// </remarks>
internal sealed class SharedWritingSystemStore : CoreGlobalWritingSystemRepository, IWritingSystemRepository<CoreWritingSystemDefinition>
{
    // Held for one call only, never while a project loads. Always taken before libpalaso's own lock between apps.
    private readonly Lock _lock = new();
    private readonly HashSet<string> _onlyAdded = new(StringComparer.OrdinalIgnoreCase);
    private bool _saving;

    /// <summary>Must run before the first project is loaded or created, because liblcm, like this, keeps the first instance</summary>
    internal static void Register() => SingletonsContainer.Get<CoreGlobalWritingSystemRepository>(Create);

    /// <summary>
    /// libpalaso's constructor creates the folder, but as long as there is none, liblcm and FieldWorks fill it from the
    /// folders of older versions when they migrate a project. So don't leave a new folder behind before a project loads.
    /// </summary>
    internal static SharedWritingSystemStore Create()
    {
        var isNew = !Directory.Exists(CurrentVersionPath(GlobalWritingSystemRepository.DefaultBasePath));
        var store = new SharedWritingSystemStore();
        if (isNew)
        {
            try
            {
                Directory.Delete(store.PathToWritingSystems);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                // Another app already uses it, or we may not delete it
            }
        }
        return store;
    }

    public override void Set(CoreWritingSystemDefinition ws) => Use(() =>
    {
        try
        {
            base.Set(ws);
            // Don't look whether the file exists: another app may have saved it a moment ago
            _onlyAdded.Add(ws.Id);
        }
        catch (ArgumentException) when (base.TryGet(ws.Id, out _))
        {
            // Another project just added it. If ours is newer, the next save replaces it.
        }
    });

    public override void Save() => Use(SaveOnce);

    private void SaveOnce()
    {
        _saving = true;
        try
        {
            base.Save();
            _onlyAdded.Clear();
        }
        finally
        {
            _saving = false;
        }
    }

    // Saving needs the objects themselves, everybody else gets copies, because we may read a new version into ours at any time.
    // To change one, use Replace: Set ignores a changed copy, because it can't tell it from another project's.
    public override IEnumerable<CoreWritingSystemDefinition> AllWritingSystems =>
        Use(() => _saving ? base.AllWritingSystems : base.AllWritingSystems.Select(Copy).ToArray());

    public override CoreWritingSystemDefinition Get(string id) => Use(() => Copy(base.Get(id)));

    public override bool TryGet(string id, out CoreWritingSystemDefinition ws)
    {
        var found = Use(() => base.TryGet(id, out var ours) ? Copy(ours) : null);
        ws = found!;
        return found is not null;
    }

    public new bool CanSet(CoreWritingSystemDefinition ws) => Use(() => base.CanSet(ws));
    public override bool CanSave(CoreWritingSystemDefinition ws) => Use(() => base.CanSave(ws));
    public override bool Contains(string id) => Use(() => base.Contains(id));
    public override int Count => Use(() => base.Count);
    public override void Remove(string id) => Use(() => base.Remove(id));
    public override void Replace(string languageTag, CoreWritingSystemDefinition newWs) => Use(() =>
    {
        var hadFile = File.Exists(GetFilePathFromLanguageTag(languageTag));
        base.Replace(languageTag, newWs);
        // libpalaso knows that file, which was only away while replacing
        if (hadFile && string.Equals(languageTag, newWs.Id, StringComparison.OrdinalIgnoreCase)) _onlyAdded.Remove(newWs.Id);
    });

    public override void Conflate(string wsToConflate, string wsToConflateWith) => Use(() => base.Conflate(wsToConflate, wsToConflateWith));

    private static CoreWritingSystemDefinition Copy(CoreWritingSystemDefinition ws) => new(ws, cloneId: true);

    private void Use(Action action) => Use(() =>
    {
        action();
        return true;
    });

    private T Use<T>(Func<T> action)
    {
        lock (_lock)
        {
            if (!Directory.Exists(PathToWritingSystems)) CreateGlobalWritingSystemRepositoryDirectory(PathToWritingSystems);
            for (var attempt = 1; ; attempt++)
            {
                try
                {
                    return action();
                }
                catch (KeyNotFoundException) when (attempt < 5)
                {
                    ReadAgainFromDisk(all: attempt > 1);
                }
            }
        }
    }

    /// <summary>
    /// libpalaso starts every call by reading what other apps changed. When one of them saved a writing system that we had only
    /// added, libpalaso can't tell whether the file changed and throws, on every call from then on. Without ours it just reads the file.
    /// </summary>
    /// <param name="all">Also drop those we didn't expect to be the cause. That can lose an unsaved replacement, but not the whole store</param>
    private void ReadAgainFromDisk(bool all)
    {
        var files = Directory.GetFiles(PathToWritingSystems, "*.ldml")
            .Select(Path.GetFileNameWithoutExtension)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var savedByOthers = (all ? WritingSystems.Keys : _onlyAdded).Where(files.Contains).ToArray();
        foreach (var id in savedByOthers)
        {
            _onlyAdded.Remove(id);
            if (WritingSystems.TryGetValue(id, out var ws) && !ws.IsChanged) WritingSystems.Remove(id);
        }

        // Until it saves, libpalaso takes these for our own additions: it ignores later changes to their files and overwrites them
        if (savedByOthers.Length == 0) return;
        try
        {
            SaveOnce();
        }
        catch (Exception e) when (e is IOException or KeyNotFoundException)
        {
            // This call may only have wanted to read. The project saves again later, and hears about it then.
        }
    }
}
