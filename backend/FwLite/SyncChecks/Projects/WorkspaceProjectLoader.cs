using System.Reflection;
using FwDataMiniLcmBridge;
using FwDataMiniLcmBridge.LcmUtils;
using Microsoft.Extensions.Options;
using SIL.LCModel;
using SIL.LCModel.Core.WritingSystems;
using SIL.LCModel.Utils;

namespace SyncChecks.Projects;

/// <summary>
/// liblcm keeps a copy of every writing system in a folder that all projects of a user share, and fills in a new writing system from it.
/// This gives each workspace a folder of its own. Otherwise results depend on which scenarios ran before in the same process.
/// </summary>
public sealed class WorkspaceProjectLoader : ProjectLoader, IDisposable
{
    // The key liblcm uses. The store in the container can be of a derived class, whose own name would not find it.
    private static readonly string ContainerKey = typeof(CoreGlobalWritingSystemRepository).FullName!;
    private static readonly ReaderWriterLockSlim ContainerLock = new(LockRecursionPolicy.SupportsRecursion);

    private readonly CoreGlobalWritingSystemRepository _sharedWritingSystems;

    public WorkspaceProjectLoader(IOptions<FwDataBridgeConfig> config) : base(config)
    {
        var folder = Path.Combine(config.Value.ProjectsFolder, "..", "shared-writing-systems");
        // The public constructor only takes the folder of the user
        _sharedWritingSystems = (CoreGlobalWritingSystemRepository)Activator.CreateInstance(typeof(CoreGlobalWritingSystemRepository),
            BindingFlags.Instance | BindingFlags.NonPublic, null, [Path.GetFullPath(folder)], null)!;
    }

    public override LcmCache LoadCache(FwDataProject project)
    {
        // liblcm takes the folder from a static container while it loads a project, and only starts to use it afterwards
        LcmCache cache;
        ContainerLock.EnterReadLock();
        try
        {
            cache = base.LoadCache(project);
        }
        finally
        {
            ContainerLock.ExitReadLock();
        }
        UseSharedWritingSystems(cache.ServiceLocator.WritingSystemManager.WritingSystemStore);
        return cache;
    }

    public override LcmCache NewProject(FwDataProject project, IReadOnlyList<string> analysisWss, IReadOnlyList<string> vernacularWss, string uiWs = "en")
    {
        // liblcm fills and closes a new project before anyone can reach it, so its folder has to be in the container. No other project may be loaded meanwhile.
        Init();
        ContainerLock.EnterWriteLock();
        var ofThisProcess = SingletonsContainer.Get<CoreGlobalWritingSystemRepository>();
        try
        {
            SingletonsContainer.Remove(ContainerKey);
            SingletonsContainer.Add(ContainerKey, _sharedWritingSystems);
            return base.NewProject(project, analysisWss, vernacularWss, uiWs);
        }
        finally
        {
            SingletonsContainer.Remove(ContainerKey);
            SingletonsContainer.Add(ContainerKey, ofThisProcess);
            ContainerLock.ExitWriteLock();
        }
    }

    private void UseSharedWritingSystems(object store)
    {
        var replaced = 0;
        for (var type = store.GetType(); type is not null; type = type.BaseType)
        {
            // Each base class keeps a reference of its own
            foreach (var field in type.GetFields(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
            {
                if (field.GetValue(store) is not CoreGlobalWritingSystemRepository) continue;
                field.SetValue(store, _sharedWritingSystems);
                replaced++;
            }
        }
        if (replaced == 0) throw new MissingFieldException(store.GetType().Name, "global repository");
    }

    public void Dispose() => _sharedWritingSystems.Dispose();
}
