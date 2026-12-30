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
    /// Creates what was lost that way again in the CRDT where it was at the last sync, with what FW Lite changed in it since, so that the sync has nothing special to do.
    /// If its old place is gone too, it is taken out of the snapshot instead, and the sync creates it where FieldWorks has it.
    /// </summary>
    /// <returns>also the examples that the sync creates along with those although FW Lite deleted them</returns>
    public static async Task<(int Changes, ExampleSentence[] ToDeleteAgain)> Restore(Entry[] snapshot, Entry[] fwData, CrdtMiniLcmApi crdt, IMiniLcmApi crdtApi)
    {
        var inFwData = Parts(fwData).ToHashSet();
        var (lost, deleted) = await crdt.FindMovedIntoDeleted([.. Parts(snapshot).Where(inFwData.Contains), .. snapshot.SelectMany(e => e.Components).Select(c => c.MaybeId).OfType<Guid>(),
            .. snapshot.SelectMany(e => e.VariantOf).Select(v => v.MaybeId).OfType<Guid>()]);
        if (lost.Count == 0) return (0, []);

        var changes = 0;
        List<ExampleSentence> toDeleteAgain = [];
        var inSnapshot = Parts(snapshot).ToHashSet();
        // Not what FieldWorks deleted in the meantime
        var examples = lost.Values.OfType<ExampleSentence>().Where(example => inFwData.Contains(example.Id) || !inSnapshot.Contains(example.Id)).ToDictionary(example => example.Id);
        foreach (var entry in snapshot)
        foreach (var sense in entry.Senses.ToArray())
        {
            if (lost.GetValueOrDefault(sense.Id) is not Sense lostSense) continue;
            if (await crdt.GetEntry(entry.Id) is not { } current)
            {
                entry.Senses.Remove(sense);
                toDeleteAgain.AddRange(sense.ExampleSentences.Where(example => deleted.Contains(example.Id)));
                continue;
            }
            // Those that FW Lite has in it, and those that were moved into something else that is gone. The others were deleted, or are still somewhere
            lostSense.ExampleSentences = [.. examples.Values
                .Select(example => (Example: example, Index: sense.ExampleSentences.FindIndex(e => e.Id == example.Id)))
                .Where(e => e.Example.SenseId == sense.Id || (e.Index >= 0 && lost.GetValueOrDefault(e.Example.SenseId) is not Sense))
                .OrderBy(e => e.Index < 0).ThenBy(e => e.Index).ThenBy(e => e.Example.Order)
                .Select(e => BackIn(sense, e.Example))];
            foreach (var example in lostSense.ExampleSentences) examples.Remove(example.Id);
            lostSense.EntryId = entry.Id;
            lostSense.DeletedAt = null;
            await crdtApi.SubmitCreateSense(entry.Id, lostSense, Between(sense, entry.Senses, current.Senses));
            changes++;
        }

        foreach (var entry in snapshot)
        foreach (var sense in entry.Senses)
        foreach (var example in sense.ExampleSentences.ToArray())
        {
            if (!examples.TryGetValue(example.Id, out var lostExample)) continue;
            if (await crdt.GetSense(sense.Id) is not { } current)
            {
                sense.ExampleSentences.Remove(example);
                continue;
            }
            await crdtApi.SubmitCreateExampleSentence(entry.Id, sense.Id, BackIn(sense, lostExample), Between(example, sense.ExampleSentences, current.ExampleSentences));
            changes++;
        }

        // They were deleted along with their sense. The sync creates those that FieldWorks still has
        foreach (var entry in snapshot)
        {
            entry.Components.RemoveAll(component => component.MaybeId is { } id && lost.ContainsKey(id));
            entry.VariantOf.RemoveAll(variant => variant.MaybeId is { } id && lost.ContainsKey(id));
            entry.Variants.RemoveAll(variant => variant.MaybeId is { } id && lost.ContainsKey(id));
        }
        return (changes, [.. toDeleteAgain]);

        static ExampleSentence BackIn(Sense sense, ExampleSentence example)
        {
            example.SenseId = sense.Id;
            example.DeletedAt = null;
            return example;
        }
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
