using LcmCrdt;
using MiniLcm;
using MiniLcm.Models;
using MiniLcm.SyncHelpers;

namespace FwLiteProjectSync;

/// <summary>
/// A move in FW Lite can arrive after the sync that brought the delete of its target from FieldWorks, for example from a device that was offline.
/// The CRDT then deletes what was moved, and the sync would delete it in FieldWorks too, where it still is in its old place.
/// </summary>
internal static class LateMoves
{
    /// <summary>
    /// Creates what was lost that way again in the CRDT, as it was at the last sync, so that the sync has nothing special to do.
    /// If its old place is gone too, it is taken out of the snapshot instead, and the sync creates it where FieldWorks has it.
    /// </summary>
    public static async Task<int> Restore(Entry[] snapshot, Entry[] fwData, CrdtMiniLcmApi crdt, IMiniLcmApi crdtApi)
    {
        var inFwData = Parts(fwData).ToHashSet();
        var lost = await crdt.FindMovedIntoDeleted([.. Parts(snapshot).Where(inFwData.Contains), .. snapshot.SelectMany(e => e.Components).Select(c => c.MaybeId).OfType<Guid>()]);
        if (lost.Count == 0) return 0;

        var changes = 0;
        foreach (var entry in snapshot)
        foreach (var sense in entry.Senses.ToArray())
        {
            if (lost.Contains(sense.Id))
            {
                if (await crdt.GetEntry(entry.Id) is not { } current)
                {
                    entry.Senses.Remove(sense);
                    continue;
                }
                var copy = sense.Copy();
                // the others were deleted or moved elsewhere
                copy.ExampleSentences.RemoveAll(example => !lost.Contains(example.Id));
                await crdtApi.SubmitCreateSense(entry.Id, copy, Between(sense, entry.Senses, current.Senses));
                changes++;
                continue;
            }
            foreach (var example in sense.ExampleSentences.Where(e => lost.Contains(e.Id)).ToArray())
            {
                if (await crdt.GetSense(sense.Id) is not { } current)
                {
                    sense.ExampleSentences.Remove(example);
                    continue;
                }
                await crdtApi.SubmitCreateExampleSentence(entry.Id, sense.Id, example.Copy(), Between(example, sense.ExampleSentences, current.ExampleSentences));
                changes++;
            }
        }

        // They were deleted along with their sense
        foreach (var entry in snapshot)
        foreach (var (index, component) in entry.Components.Index())
        {
            if (component.ComponentSenseId is not { } senseId || !lost.Contains(senseId) || component.MaybeId is not { } id || !lost.Contains(id)) continue;
            await crdtApi.SubmitCreateComplexFormComponent(component.Copy(), new(entry.Components.ElementAtOrDefault(index - 1), entry.Components.ElementAtOrDefault(index + 1)));
            changes++;
        }
        return changes;
    }

    /// <summary>Next to the nearest ones that are still there</summary>
    private static BetweenPosition Between<T>(T item, IList<T> before, IList<T> current) where T : class, IObjectWithId
    {
        var index = before.IndexOf(item);
        bool IsThere(T other) => current.Any(c => c.Id == other.Id);
        return new(before.Take(index).LastOrDefault(IsThere)?.Id, before.Skip(index + 1).FirstOrDefault(IsThere)?.Id);
    }

    private static IEnumerable<Guid> Parts(IEnumerable<Entry> entries) =>
        entries.SelectMany(entry => entry.Senses).SelectMany(sense => sense.ExampleSentences.Select(example => example.Id).Prepend(sense.Id));
}
