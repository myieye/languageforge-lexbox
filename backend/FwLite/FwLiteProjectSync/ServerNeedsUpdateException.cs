using LcmCrdt;
using SIL.Harmony;

namespace FwLiteProjectSync;

/// <summary>
/// The project has a change that a newer version wrote and that this one leaves out of its model. What the change did
/// looks undone, so a merge would undo it in FieldWorks.
/// </summary>
public class ServerNeedsUpdateException(SkippedChange change) : InvalidOperationException(
    "Lexbox needs an update before it can sync this project with FieldWorks, because someone uses a newer version of FieldWorks Lite. " +
    "Nothing is lost: all changes are kept and will be synced after the update.", change.Reason)
{
    public SkippedChange Change => change;

    public static async Task ThrowIfNeeded(CrdtMiniLcmApi crdtApi)
    {
        if (await crdtApi.FindSkippedChange() is { } change) throw new ServerNeedsUpdateException(change);
    }
}
