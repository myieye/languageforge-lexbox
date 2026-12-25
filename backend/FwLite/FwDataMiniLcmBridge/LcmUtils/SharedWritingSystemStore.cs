using SIL.LCModel.Core.WritingSystems;
using SIL.LCModel.Utils;

namespace FwDataMiniLcmBridge.LcmUtils;

/// <summary>
/// The writing systems that all projects on this machine share. liblcm uses one instance for every open project.
/// When a project saves, libpalaso looks up each writing system here and adds it if it's missing, without a lock around both.
/// If another project adds it in between, libpalaso throws, which stops the close or the new project halfway.
/// </summary>
internal sealed class SharedWritingSystemStore : CoreGlobalWritingSystemRepository
{
    /// <summary>Must run before the first project is loaded or created, because liblcm, like this, keeps the first instance</summary>
    internal static void Register() =>
        SingletonsContainer.Get<CoreGlobalWritingSystemRepository>(() => new SharedWritingSystemStore());

    public override void Set(CoreWritingSystemDefinition ws)
    {
        try
        {
            base.Set(ws);
        }
        catch (ArgumentException) when (TryGet(ws.Id, out _))
        {
            // Another project just added it. If ours is newer, the next save replaces it.
        }
    }
}
