using LcmCrdt;
using MiniLcm.Models;

namespace FwLiteProjectSync;

/// <summary>
/// Somebody who deletes an entry or sense in FieldWorks doesn't know that somebody moved a sense or example into it in FW Lite since the last sync.
/// Deleting it would take that along, although nobody wanted to delete it.
/// </summary>
internal static class KeptForMoves
{
    /// <returns>
    /// FieldWorks's entries for the first diff, with such entries and senses as they were at the last sync, so the CRDT keeps them.
    /// The second diff has to get the real ones, and creates them again in FieldWorks.
    /// </returns>
    public static async Task<Entry[]> Add(Entry[] snapshot, Entry[] fwData, CrdtMiniLcmApi crdt)
    {
        var fwDataEntryIds = fwData.Select(e => e.Id).ToHashSet();
        var inFwData = Parents(fwData);
        var goneEntries = snapshot.Where(e => !fwDataEntryIds.Contains(e.Id)).ToArray();
        var goneSenses = snapshot.Where(e => fwDataEntryIds.Contains(e.Id))
            .SelectMany(e => e.Senses.Where(s => !inFwData.ContainsKey(s.Id)).Select(s => (EntryId: e.Id, Sense: s))).ToArray();
        if (goneEntries.Length == 0 && goneSenses.Length == 0) return fwData;

        var before = Parents(snapshot);
        var inCrdt = (await crdt.GetEntriesByIds([.. goneEntries.Select(e => e.Id)])).ToDictionary(e => e.Id);
        List<Entry> keptEntries = [];
        foreach (var entry in goneEntries)
        {
            if (inCrdt.TryGetValue(entry.Id, out var current) && Contents(current).Any(IsStranded))
                // What FieldWorks moved elsewhere can't be there twice
                keptEntries.Add(entry with
                {
                    Senses = [.. entry.Senses.Where(s => !inFwData.ContainsKey(s.Id)).Select(WithoutMovedParts)],
                    Components = [.. entry.Components.Select(WithEntryOfItsSense)],
                });
        }
        List<(Guid EntryId, Sense Sense)> keptSenses = [];
        foreach (var (entryId, sense) in goneSenses)
        {
            if (await crdt.GetSense(sense.Id) is { } current && Parts(current).Any(IsStranded))
                keptSenses.Add((entryId, WithoutMovedParts(sense)));
        }
        if (keptEntries.Count == 0 && keptSenses.Count == 0) return fwData;

        var kept = keptEntries.SelectMany(e => e.Senses.Select(s => s.Id).Append(e.Id)).Concat(keptSenses.Select(s => s.Sense.Id)).ToHashSet();
        var snapshotEntries = snapshot.ToDictionary(e => e.Id);
        return [.. fwData.Select(e => snapshotEntries.TryGetValue(e.Id, out var entry) ? WithKeptSenses(WithLinksToKept(e, entry), entry) : e), .. keptEntries];

        // When FieldWorks moved it too, or the sense that it is in now, it goes there
        bool IsStranded((Guid Id, Guid ParentId) part) => inFwData.TryGetValue(part.Id, out var fwDataParent)
            && before.TryGetValue(part.Id, out var parentBefore) && parentBefore == fwDataParent && parentBefore != part.ParentId
            && !(inFwData.TryGetValue(part.ParentId, out var entryId) && before.GetValueOrDefault(part.ParentId) != entryId);

        ComplexFormComponent WithEntryOfItsSense(ComplexFormComponent component)
        {
            if (component.ComponentSenseId is not { } senseId || !inFwData.TryGetValue(senseId, out var entryId) || entryId == component.ComponentEntryId) return component;
            var copy = component.Copy();
            copy.ComponentEntryId = entryId;
            return copy;
        }

        Sense WithoutMovedParts(Sense sense)
        {
            if (!Parts(sense).Any(p => inFwData.ContainsKey(p.Id))) return sense;
            var copy = sense.Copy();
            copy.ExampleSentences.RemoveAll(e => inFwData.ContainsKey(e.Id));
            copy.Pictures.RemoveAll(p => inFwData.ContainsKey(p.Id));
            return copy;
        }

        Entry WithKeptSenses(Entry entry, Entry old) => entry with
        {
            Senses = InTheirPlaces(entry.Senses, old.Senses, s => s.Id, keptSenses.Where(s => s.EntryId == entry.Id).Select(s => s.Sense)),
        };

        // FieldWorks deleted these with the entry or sense
        Entry WithLinksToKept(Entry entry, Entry old) => entry with
        {
            Components = InTheirPlaces(entry.Components, old.Components, c => (c.ComponentEntryId, c.ComponentSenseId),
                old.Components.Where(c => kept.Contains(c.ComponentSenseId ?? c.ComponentEntryId))),
            ComplexForms = [.. entry.ComplexForms, .. old.ComplexForms.Where(c => kept.Contains(c.ComplexFormEntryId) || (c.ComponentSenseId is { } id && kept.Contains(id)))],
        };
    }

    /// <summary>The first diff would move them if they were anywhere else</summary>
    private static List<T> InTheirPlaces<T, TKey>(IEnumerable<T> items, IEnumerable<T> old, Func<T, TKey> getKey, IEnumerable<T> kept)
    {
        var result = items.ToList();
        var order = old.Select(getKey).ToList();
        foreach (var item in kept)
        {
            var previous = order[..order.IndexOf(getKey(item))];
            result.Insert(result.FindLastIndex(i => previous.Contains(getKey(i))) + 1, item);
        }
        return result;
    }

    private static Dictionary<Guid, Guid> Parents(Entry[] entries) =>
        entries.SelectMany(Contents).DistinctBy(p => p.Id).ToDictionary(p => p.Id, p => p.ParentId);

    private static IEnumerable<(Guid Id, Guid ParentId)> Contents(Entry entry) => entry.Senses.SelectMany(s => Parts(s).Prepend((s.Id, entry.Id)));

    private static IEnumerable<(Guid Id, Guid ParentId)> Parts(Sense sense) =>
        sense.ExampleSentences.Select(e => (e.Id, sense.Id)).Concat(sense.Pictures.Select(p => (p.Id, sense.Id)));
}
