using LcmCrdt;
using MiniLcm.Models;

namespace FwLiteProjectSync;

/// <summary>
/// A move in FW Lite can arrive after the sync that brought the delete of its target from FieldWorks, for example from a device that was offline.
/// The CRDT then deletes what was moved, and the sync would delete it in FieldWorks too, where it still is in its old place.
/// </summary>
internal static class LateMoves
{
    /// <returns>The snapshot without what was lost that way, so that the first diff creates it again where FieldWorks has it</returns>
    public static async Task<Entry[]> WithoutLost(Entry[] snapshot, Entry[] fwData, CrdtMiniLcmApi crdt)
    {
        var inFwData = Parts(fwData).Select(part => part.Id).ToHashSet();
        var lost = await crdt.FindMovedIntoDeleted(Parts(snapshot).Where(part => inFwData.Contains(part.Id)));
        if (lost.Count == 0) return snapshot;
        return [.. snapshot.Select(entry => Parts([entry]).Any(part => lost.Contains(part.Id)) ? WithoutThem(entry) : entry)];

        Entry WithoutThem(Entry entry)
        {
            var copy = entry.Copy();
            copy.Senses.RemoveAll(sense => lost.Contains(sense.Id));
            foreach (var sense in copy.Senses) sense.ExampleSentences.RemoveAll(example => lost.Contains(example.Id));
            return copy;
        }
    }

    private static IEnumerable<(Guid Id, Guid ParentId)> Parts(IEnumerable<Entry> entries) =>
        entries.SelectMany(entry => entry.Senses.SelectMany(sense => sense.ExampleSentences.Select(example => (example.Id, sense.Id)).Prepend((sense.Id, entry.Id))));
}
