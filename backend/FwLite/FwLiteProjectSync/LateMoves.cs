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
    /// <summary>Creates what was lost that way again in the CRDT, as it was at the last sync, so that the sync has nothing special to do.</summary>
    public static async Task<int> Restore(Entry[] snapshot, Entry[] fwData, CrdtMiniLcmApi crdt, IMiniLcmApi crdtApi)
    {
        var inFwData = Parts(fwData).ToHashSet();
        var lost = await crdt.FindMovedIntoDeleted([.. Parts(snapshot).Where(inFwData.Contains), .. snapshot.SelectMany(e => e.Components).Select(c => c.MaybeId).OfType<Guid>()]);
        if (lost.Count == 0) return 0;

        var changes = 0;
        foreach (var entry in snapshot)
        foreach (var (index, sense) in entry.Senses.Index())
        {
            if (lost.Contains(sense.Id))
            {
                var copy = sense.Copy();
                // the others were deleted or moved elsewhere
                copy.ExampleSentences.RemoveAll(example => !lost.Contains(example.Id));
                await crdtApi.SubmitCreateSense(entry.Id, copy, Between(entry.Senses, index));
                changes++;
                continue;
            }
            foreach (var (exampleIndex, example) in sense.ExampleSentences.Index().Where(e => lost.Contains(e.Item.Id)))
            {
                await crdtApi.SubmitCreateExampleSentence(entry.Id, sense.Id, example.Copy(), Between(sense.ExampleSentences, exampleIndex));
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

    private static BetweenPosition Between<T>(IList<T> items, int index) where T : IObjectWithId =>
        new(items.ElementAtOrDefault(index - 1)?.Id, items.ElementAtOrDefault(index + 1)?.Id);

    private static IEnumerable<Guid> Parts(IEnumerable<Entry> entries) =>
        entries.SelectMany(entry => entry.Senses).SelectMany(sense => sense.ExampleSentences.Select(example => example.Id).Prepend(sense.Id));
}
