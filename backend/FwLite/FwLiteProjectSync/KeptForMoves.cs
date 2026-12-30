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
            if (inCrdt.TryGetValue(entry.Id, out var current) && Contents(current).Any(IsOnlyMovedInCrdt))
                // What FieldWorks moved elsewhere can't be there twice
                keptEntries.Add(entry with { Senses = [.. entry.Senses.Where(s => !inFwData.ContainsKey(s.Id)).Select(WithoutMovedParts)] });
        }
        List<(Guid EntryId, Sense Sense)> keptSenses = [];
        foreach (var (entryId, sense) in goneSenses)
        {
            if (await crdt.GetSense(sense.Id) is { } current && Parts(current).Any(IsOnlyMovedInCrdt))
                keptSenses.Add((entryId, WithoutMovedParts(sense)));
        }
        if (keptEntries.Count == 0 && keptSenses.Count == 0) return fwData;

        var kept = keptEntries.SelectMany(e => e.Senses.Select(s => s.Id).Append(e.Id)).Concat(keptSenses.Select(s => s.Sense.Id)).ToHashSet();
        var snapshotEntries = snapshot.ToDictionary(e => e.Id);
        return [.. fwData.Select(e => snapshotEntries.TryGetValue(e.Id, out var entry) ? WithKeptSenses(WithLinksToKept(e, entry), entry) : e), .. keptEntries];

        // When FieldWorks moved it too, it goes there
        bool IsOnlyMovedInCrdt((Guid Id, Guid ParentId) part) => inFwData.TryGetValue(part.Id, out var fwDataParent)
            && before.TryGetValue(part.Id, out var parentBefore) && parentBefore == fwDataParent && parentBefore != part.ParentId;

        Sense WithoutMovedParts(Sense sense)
        {
            if (!Parts(sense).Any(p => inFwData.ContainsKey(p.Id))) return sense;
            var copy = sense.Copy();
            copy.ExampleSentences.RemoveAll(e => inFwData.ContainsKey(e.Id));
            copy.Pictures.RemoveAll(p => inFwData.ContainsKey(p.Id));
            return copy;
        }

        // Each in its place, or the first diff would move it
        Entry WithKeptSenses(Entry entry, Entry old)
        {
            var senses = entry.Senses.ToList();
            var order = old.Senses.Select(s => s.Id).ToList();
            foreach (var (_, sense) in keptSenses.Where(s => s.EntryId == entry.Id))
            {
                var previous = order[..order.IndexOf(sense.Id)];
                senses.Insert(senses.FindLastIndex(s => previous.Contains(s.Id)) + 1, sense);
            }
            return entry with { Senses = senses };
        }

        // FieldWorks deleted these with the entry or sense
        Entry WithLinksToKept(Entry entry, Entry old) => entry with
        {
            Components = [.. entry.Components, .. old.Components.Where(c => kept.Contains(c.ComponentSenseId ?? c.ComponentEntryId))],
            ComplexForms = [.. entry.ComplexForms, .. old.ComplexForms.Where(c => kept.Contains(c.ComplexFormEntryId) || (c.ComponentSenseId is { } id && kept.Contains(id)))],
        };
    }

    private static Dictionary<Guid, Guid> Parents(Entry[] entries) =>
        entries.SelectMany(Contents).DistinctBy(p => p.Id).ToDictionary(p => p.Id, p => p.ParentId);

    private static IEnumerable<(Guid Id, Guid ParentId)> Contents(Entry entry) => entry.Senses.SelectMany(s => Parts(s).Prepend((s.Id, entry.Id)));

    private static IEnumerable<(Guid Id, Guid ParentId)> Parts(Sense sense) =>
        sense.ExampleSentences.Select(e => (e.Id, sense.Id)).Concat(sense.Pictures.Select(p => (p.Id, sense.Id)));
}
