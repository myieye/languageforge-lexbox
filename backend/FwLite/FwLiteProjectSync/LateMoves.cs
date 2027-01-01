using LcmCrdt;
using MiniLcm;
using MiniLcm.Models;
using MiniLcm.SyncHelpers;

namespace FwLiteProjectSync;

/// <summary>
/// A move in FW Lite can arrive after the sync that brought the delete of its target from FieldWorks, for example from a device that was offline.
/// The CRDT then deletes what was moved, and the sync would delete it in FieldWorks too, where it still is in its old place.
/// The other way round, FW Lite can delete a word that FieldWorks merged into another one, or took a meaning out of. What FieldWorks took out stays too, unless FW Lite deleted it by itself.
/// </summary>
internal static class LateMoves
{
    /// <summary>
    /// Creates what was lost that way again in the CRDT where it was at the last sync, with what FW Lite changed in it since, so that the sync has nothing special to do.
    /// If its old place is gone too, it is taken out of the snapshot instead, and the sync creates it where FieldWorks has it, with the texts that FW Lite changed in it.
    /// </summary>
    /// <returns>also what the CRDT gets from FieldWorks: without examples that FW Lite deleted, which it would create along with those, and with what FW Lite wrote in them</returns>
    public static async Task<(int Changes, Entry[] FwData)> Restore(Entry[] snapshot, Entry[] fwData, CrdtMiniLcmApi crdt, IMiniLcmApi crdtApi)
    {
        var inFwData = Parts(fwData).ToHashSet();
        var parentsInFwData = Parents(fwData);
        var leftInFieldWorks = Parents(snapshot).Where(part => parentsInFwData.TryGetValue(part.Key, out var parentId) && parentId != part.Value).ToDictionary();
        var (lost, deleted) = await crdt.FindMovedIntoDeleted([.. Parts(snapshot).Where(inFwData.Contains), .. snapshot.SelectMany(e => e.Components).Select(c => c.MaybeId).OfType<Guid>(),
            .. snapshot.SelectMany(e => e.VariantOf).Select(v => v.MaybeId).OfType<Guid>()], leftInFieldWorks);
        if (lost.Count == 0) return (0, fwData);

        var changes = 0;
        HashSet<Guid> toLeaveOut = [];
        Dictionary<Guid, (Sense Before, Sense Lite)> createdAnew = [];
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
                lostSense.ExampleSentences = [.. examples.Values.Where(example => example.SenseId == sense.Id).OrderBy(example => example.Order)];
                createdAnew[sense.Id] = (sense, lostSense);
                toLeaveOut.UnionWith(sense.ExampleSentences.Select(example => example.Id).Where(deleted.Contains));
                continue;
            }
            // Examples that aren't lost were deleted, or are still somewhere
            lostSense.ExampleSentences = [.. examples.Values.Where(example => example.SenseId == sense.Id).OrderBy(example => example.Order)];
            foreach (var (index, example) in sense.ExampleSentences.Index())
            {
                // moved into something else that is gone
                if (!examples.TryGetValue(example.Id, out var movedAway) || lost.GetValueOrDefault(movedAway.SenseId) is Sense) continue;
                var previous = sense.ExampleSentences.Take(index).LastOrDefault(e => lostSense.ExampleSentences.Exists(own => own.Id == e.Id));
                lostSense.ExampleSentences.Insert(lostSense.ExampleSentences.FindIndex(own => own.Id == previous?.Id) + 1, movedAway);
            }
            foreach (var example in lostSense.ExampleSentences) examples.Remove(BackIn(sense, example).Id);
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
        return (changes, createdAnew.Count == 0 ? fwData : [.. fwData.Select(AsCreatedAnew)]);

        Entry AsCreatedAnew(Entry entry)
        {
            if (!entry.Senses.Any(sense => createdAnew.ContainsKey(sense.Id) || sense.ExampleSentences.Any(example => toLeaveOut.Contains(example.Id)))) return entry;
            var copy = entry.Copy();
            foreach (var sense in copy.Senses)
            {
                sense.ExampleSentences.RemoveAll(example => toLeaveOut.Contains(example.Id));
                if (createdAnew.TryGetValue(sense.Id, out var old)) TakeLiteTextsAlong(old.Before, old.Lite, sense);
            }
            return copy;
        }

        static ExampleSentence BackIn(Sense sense, ExampleSentence example)
        {
            example.SenseId = sense.Id;
            example.DeletedAt = null;
            return example;
        }
    }

    /// <summary>Where both changed the same text, FieldWorks wins, as in the rest of the sync</summary>
    private static void TakeLiteTextsAlong(Sense before, Sense lite, Sense fwData)
    {
        if (lite.PartOfSpeechId != before.PartOfSpeechId && fwData.PartOfSpeechId == before.PartOfSpeechId) (fwData.PartOfSpeechId, fwData.PartOfSpeech) = (lite.PartOfSpeechId, lite.PartOfSpeech);
        Apply(SenseSync.SenseDiffToUpdate(before, lite), SenseSync.SenseDiffToUpdate(before, fwData), fwData);
        foreach (var example in lite.ExampleSentences)
        {
            var exampleBefore = before.ExampleSentences.Find(e => e.Id == example.Id);
            var inFwData = fwData.ExampleSentences.Find(e => e.Id == example.Id);
            if (exampleBefore is null && inFwData is null)
            {
                var added = example.Copy();
                added.DeletedAt = null;
                fwData.ExampleSentences.Add(added);
            }
            else if (exampleBefore is not null && inFwData is not null)
                Apply(ExampleSentenceSync.DiffToUpdate(exampleBefore, example), ExampleSentenceSync.DiffToUpdate(exampleBefore, inFwData), inFwData);
        }

        static void Apply<T>(UpdateObjectInput<T>? liteChanges, UpdateObjectInput<T>? fwDataChanges, T target) where T : class
        {
            if (liteChanges is null) return;
            var changedInFwData = fwDataChanges?.Patch.Operations.Select(o => o.Path).ToHashSet() ?? [];
            liteChanges.Patch.Operations.RemoveAll(o => changedInFwData.Contains(o.Path));
            liteChanges.Patch.ApplyTo(target);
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

    private static Dictionary<Guid, Guid> Parents(IEnumerable<Entry> entries) => entries
        .SelectMany(entry => entry.Senses.SelectMany(sense => sense.ExampleSentences.Select(example => (example.Id, ParentId: sense.Id)).Prepend((sense.Id, ParentId: entry.Id))))
        .DistinctBy(part => part.Id).ToDictionary(part => part.Id, part => part.ParentId);
}
