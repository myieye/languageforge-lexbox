using MiniLcm;
using MiniLcm.Models;

namespace FwLiteProjectSync;

/// <summary>
/// Experiment, never to be merged. Entries that are live in Lite but may not reach FieldWorks yet: wherever the
/// sync would use Lite's version, it uses FieldWorks' version, so there is nothing to write.
/// </summary>
public static class LabFlexHold
{
    public static Entry[] Hide(Entry[] crdtEntries, Entry[] fwdataEntries, IReadOnlySet<Guid> held)
    {
        if (held.Count == 0) return crdtEntries;
        return [.. crdtEntries.Where(e => !held.Contains(e.Id)), .. fwdataEntries.Where(e => held.Contains(e.Id))];
    }

    /// <summary>The snapshot must also remember what FieldWorks has, or the next sync reads the difference as a FieldWorks edit.</summary>
    public static async Task<ProjectSnapshot> Hide(ProjectSnapshot snapshot, IMiniLcmReadApi fwdataApi, IReadOnlySet<Guid> held) =>
        snapshot with { Entries = Hide(snapshot.Entries, await fwdataApi.GetAllEntries().ToArrayAsync(), held) };
}
