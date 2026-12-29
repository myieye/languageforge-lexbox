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
    private bool _saving;

    /// <summary>Must run before the first project is loaded or created, because liblcm, like this, keeps the first instance</summary>
    internal static void Register() =>
        SingletonsContainer.Get<CoreGlobalWritingSystemRepository>(() => new SharedWritingSystemStore());

    public override void Set(CoreWritingSystemDefinition ws) => Use(() =>
    {
        try
        {
            base.Set(ws);
        }
        catch (ArgumentException) when (base.TryGet(ws.Id, out _))
        {
            // Another project just added it. If ours is newer, the next save replaces it.
        }
    });

    public override void Save() => Use(() =>
    {
        _saving = true;
        try
        {
            base.Save();
        }
        finally
        {
            _saving = false;
        }
    });

    // Saving needs the objects themselves, everybody else gets copies, because we may read a new version into ours at any time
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
    public override void Replace(string languageTag, CoreWritingSystemDefinition newWs) => Use(() => base.Replace(languageTag, newWs));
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
            for (var attempt = 1; ; attempt++)
            {
                try
                {
                    return action();
                }
                catch (KeyNotFoundException) when (attempt < 5)
                {
                    ReadAgainFromDisk();
                }
            }
        }
    }

    /// <summary>
    /// libpalaso starts every call by reading what other apps changed. When one of them saved a writing system that we had only
    /// added, libpalaso can't tell whether the file changed and throws, on every call from then on. Without ours it just reads the file.
    /// </summary>
    private void ReadAgainFromDisk()
    {
        foreach (var (id, ws) in WritingSystems.ToArray())
        {
            if (!ws.IsChanged && File.Exists(GetFilePathFromLanguageTag(id))) WritingSystems.Remove(id);
        }
    }
}
