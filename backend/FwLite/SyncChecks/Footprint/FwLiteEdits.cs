using MiniLcm;
using MiniLcm.Models;
using SyncChecks.RawFwData;

namespace SyncChecks.Footprint;

public static class FwLiteEdits
{
    /// <summary>Saves a changed copy of an entry, like the app does.</summary>
    public static async Task EditEntry(this IMiniLcmApi api, RawObject entry, Action<Entry> edit)
    {
        var before = await api.GetEntry(entry.Guid) ?? throw new InvalidOperationException("FwLite doesn't have the entry");
        var after = before.Copy();
        edit(after);
        await api.UpdateEntry(before, after);
    }
}
