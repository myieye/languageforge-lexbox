using FwDataMiniLcmBridge.Api;
using LcmCrdt;
using MiniLcm;
using MiniLcm.Models;

namespace FwLiteProjectSync;

/// <summary>
/// Repeats merges of entries and senses on the other side. The ordinary sync would move what it knows and delete the rest,
/// and a delete takes everything along that only the other side knows is in there.
/// </summary>
/// <param name="crdtApi">what the sync writes to, which records it in a dry run</param>
/// <param name="fwdataApi">the same for FieldWorks</param>
internal class MergeSync(CrdtMiniLcmApi crdt, FwDataMiniLcmApi fwdata, IMiniLcmApi crdtApi, IMiniLcmApi fwdataApi)
{
    /// <summary>A dry run writes to a copy of the CRDT, but not to FieldWorks</summary>
    private readonly bool _isDryRun = fwdataApi is RecordingMiniLcmApi;

    /// <summary>Merges made in FieldWorks since the last sync</summary>
    /// <returns>The snapshot with those merges, so that only the rest is synced</returns>
    public async Task<(Entry[] Snapshot, int Changes)> RepeatInCrdt(Entry[] snapshot, Entry[] fwData)
    {
        var merges = MergedEntries.Find(snapshot, fwData);
        if (merges.IsEmpty) return (snapshot, 0);
        var changes = 0;
        var known = snapshot.Select(e => e.Id).ToHashSet();
        var knownSenses = snapshot.SelectMany(e => e.Senses).Select(s => s.Id).ToHashSet();
        foreach (var entry in fwData.Where(e => !known.Contains(e.Id) && merges.Entries.Values.Contains(e.Id)))
        {
            // Entries are only merged into something that exists
            if (await crdt.GetEntry(entry.Id) is not { } existing)
            {
                existing = await crdtApi.CreateEntry(WithoutContents(entry), CreateEntryOptions.WithoutComplexFormsAndComponents);
                changes++;
            }
            // A sync that stopped halfway can have created it, with some of its senses, and even have merged the others into it
            var both = existing.Senses.IntersectBy(entry.Senses.Select(s => s.Id), s => s.Id).ExceptBy(knownSenses, s => s.Id);
            snapshot = [.. snapshot, WithoutContents(existing) with { Senses = [.. both] }];
        }

        // The CRDT can have merged some of them already: the same way, elsewhere or the other way round. That is then also where the rest goes
        foreach (var (sourceId, targetId) in merges.Entries)
        {
            var intoId = await FollowMerges(targetId);
            if (!await crdt.Merges.SubmitMergeEntries(sourceId, intoId, merges.Senses)) continue;
            Record(crdtApi, sourceId, intoId, merges.Senses);
            changes++;
        }
        foreach (var (senseId, targetId) in merges.Senses)
        {
            var intoId = await FollowMerges(targetId);
            if (!await crdt.Merges.SubmitCombineSenses(senseId, intoId)) continue;
            Record(crdtApi, senseId, intoId);
            changes++;
        }
        return (merges.ApplyTo(snapshot), changes);
    }

    private async Task<Guid> FollowMerges(Guid id) => (await crdt.Merges.GetMergedInto([id])).GetValueOrDefault(id, id);

    /// <summary>
    /// Somebody who deletes an entry or sense in FieldWorks doesn't know that something was merged into it in the CRDT since the last sync, and that must not go with it.
    /// So the first diff takes it as still there, with its links, and the second one creates it again.
    /// </summary>
    public async Task<Entry[]> WithWhatLiteMergedInto(Entry[] snapshot, Entry[] fwData)
    {
        var fwDataEntries = fwData.ToDictionary(e => e.Id);
        var fwDataSenses = fwData.SelectMany(e => e.Senses).Select(s => s.Id).ToHashSet();
        var goneEntries = snapshot.Where(e => !fwDataEntries.ContainsKey(e.Id)).ToArray();
        var goneSenses = snapshot.Where(e => fwDataEntries.ContainsKey(e.Id))
            .SelectMany(e => e.Senses.Where(s => !fwDataSenses.Contains(s.Id)).Select(s => (Entry: e, Sense: s))).ToArray();
        if (goneEntries.Length == 0 && goneSenses.Length == 0) return fwData;

        var mergedNow = await crdt.Merges.GetMergedInto(Ids(snapshot));
        var goneInFwDataOnly = (await crdt.GetEntriesByIds([.. goneEntries.Select(e => e.Id)])).ToDictionary(e => e.Id);
        var crdtEntryOf = goneInFwDataOnly.Values.SelectMany(e => e.Senses.Select(s => (s.Id, EntryId: e.Id))).ToDictionary(s => s.Id, s => s.EntryId);
        // Merging senses of one entry adds nothing to that entry
        var entriesMergedInto = mergedNow.Values.ToHashSet();
        foreach (var entry in snapshot)
        {
            foreach (var sense in entry.Senses)
            {
                if (mergedNow.TryGetValue(sense.Id, out var intoId) && crdtEntryOf.TryGetValue(intoId, out var entryId) && entryId != entry.Id)
                    entriesMergedInto.Add(entryId);
            }
        }

        List<Entry> keptEntries = [];
        foreach (var entry in goneEntries)
        {
            if (!goneInFwDataOnly.TryGetValue(entry.Id, out var current)) continue;
            var isKept = entriesMergedInto.Contains(entry.Id)
                // Something that was new in the CRDT isn't in the snapshot
                || (current.Senses.ExceptBy(entry.Senses.Select(s => s.Id), s => s.Id).Any() && await crdt.Merges.HasMerged(entry.Id));
            if (isKept) keptEntries.Add(entry with { Senses = [.. entry.Senses.Where(s => !fwDataSenses.Contains(s.Id)).Select(s => WithoutPartsIn(s, fwData))] });
        }
        List<(Guid EntryId, Sense Sense)> keptSenses = [];
        foreach (var (entry, sense) in goneSenses)
        {
            if (await crdt.GetSense(sense.Id) is not { } current) continue;
            var isKept = mergedNow.ContainsValue(sense.Id)
                || (current.ExampleSentences.ExceptBy(sense.ExampleSentences.Select(e => e.Id), e => e.Id).Any() && await crdt.Merges.HasMerged(sense.Id));
            if (isKept) keptSenses.Add((entry.Id, WithoutPartsIn(sense, fwData)));
        }
        if (keptEntries.Count == 0 && keptSenses.Count == 0) return fwData;

        var kept = keptEntries.SelectMany(e => e.Senses.Select(s => s.Id).Append(e.Id)).Concat(keptSenses.Select(s => s.Sense.Id)).ToHashSet();
        var snapshotEntries = snapshot.ToDictionary(e => e.Id);
        return [.. fwData.Select(e => snapshotEntries.TryGetValue(e.Id, out var before) ? WithLinksTo(e, before) : e)
            .Select(e => keptSenses.Any(s => s.EntryId == e.Id) ? WithKeptSenses(e) : e), .. keptEntries];

        // Each in its place, or the first diff would move it
        Entry WithKeptSenses(Entry entry)
        {
            var senses = entry.Senses.ToList();
            var order = snapshotEntries[entry.Id].Senses.Select(s => s.Id).ToList();
            foreach (var (_, sense) in keptSenses.Where(s => s.EntryId == entry.Id))
            {
                var before = order[..order.IndexOf(sense.Id)];
                senses.Insert(senses.FindLastIndex(s => before.Contains(s.Id)) + 1, sense);
            }
            return entry with { Senses = senses };
        }

        // FieldWorks deleted these with the entry or sense
        Entry WithLinksTo(Entry entry, Entry before) => entry with
        {
            Components = [.. entry.Components, .. before.Components.Where(c => kept.Contains(c.ComponentSenseId ?? c.ComponentEntryId))],
            VariantOf = [.. entry.VariantOf, .. before.VariantOf.Where(v => kept.Contains(v.Ends().TargetId))],
        };
    }

    /// <summary>
    /// The first diff as if FieldWorks had made the merges of the CRDT before anything else, before the last sync even. So what FieldWorks changed in a merged entry,
    /// its links or its senses goes to where they are now. Only a changed text of the merged one itself has nowhere to go.
    /// </summary>
    public async Task<(Entry[] Snapshot, Entry[] FwData)> WithMergesOfLite(Entry[] snapshot, Entry[] fwData)
    {
        var fwDataIds = Ids(fwData).ToHashSet();
        // Of what FieldWorks deleted, nothing should be deleted in the other entry
        var merged = (await crdt.Merges.GetMergedInto(Ids(snapshot))).Where(m => fwDataIds.Contains(m.Key)).ToDictionary();
        if (merged.Count == 0) return (snapshot, fwData);

        var snapshotIds = Ids(snapshot).ToHashSet();
        foreach (var id in merged.Values.Where(id => !snapshotIds.Contains(id) && !fwDataIds.Contains(id)).Distinct())
        {
            if (await crdt.GetEntry(id) is not { } entry) continue;
            (snapshot, fwData) = ([.. snapshot, WithoutContents(entry)], [.. fwData, WithoutContents(entry)]);
        }
        var bothIds = snapshot.Select(e => e.Id).Intersect(fwData.Select(e => e.Id)).ToHashSet();
        foreach (var id in merged.Values.Where(id => !snapshotIds.Contains(id) && !fwDataIds.Contains(id)).Distinct())
        {
            if (await crdt.GetSense(id) is not { } sense || !bothIds.Contains(sense.EntryId)) continue;
            (snapshot, fwData) = (WithSense(snapshot, sense), WithSense(fwData, sense));
        }
        bothIds = [.. Ids(snapshot).Intersect(Ids(fwData))];
        var entryIds = snapshot.Select(e => e.Id).ToHashSet();
        var both = merged.Where(m => bothIds.Contains(m.Key) && bothIds.Contains(m.Value)).ToLookup(m => entryIds.Contains(m.Key));
        var merges = new MergedEntries(both[true].ToDictionary(), both[false].ToDictionary());
        return (merges.ApplyTo(snapshot), merges.ApplyTo(fwData));

        static Entry[] WithSense(Entry[] entries, Sense sense) =>
            [.. entries.Select(e => e.Id == sense.EntryId ? e with { Senses = [.. e.Senses, WithoutContents(sense)] } : e)];
    }

    private static Sense WithoutPartsIn(Sense sense, Entry[] fwData)
    {
        var elsewhere = fwData.SelectMany(e => e.Senses).SelectMany(s => s.ExampleSentences.Select(e => e.Id).Concat(s.Pictures.Select(p => p.Id))).ToHashSet();
        var copy = sense.Copy();
        copy.ExampleSentences.RemoveAll(e => elsewhere.Contains(e.Id));
        copy.Pictures.RemoveAll(p => elsewhere.Contains(p.Id));
        return copy;
    }

    public record Result(Entry[] FwData, Entry[] Crdt, int FwDataChanges, int CrdtChanges);

    /// <summary>
    /// Merges that the CRDT has and FieldWorks doesn't. Only what was in the snapshot counts: an entry that came back in FieldWorks after its merge was synced
    /// is wanted there, and so it also comes back in the CRDT.
    /// </summary>
    /// <param name="snapshot">without the merges of the CRDT</param>
    /// <param name="crdtEntries">with everything that FieldWorks changed</param>
    public async Task<Result> RepeatInFwData(Entry[] snapshot, Entry[] fwData, Entry[] crdtEntries)
    {
        var target = crdtEntries.ToDictionary(e => e.Id);
        var targetSenses = crdtEntries.SelectMany(e => e.Senses.Select(s => (Entry: e, Sense: s))).ToDictionary(s => s.Sense.Id);
        var merged = await crdt.Merges.GetMergedInto(Ids(snapshot));
        // What was deleted after it was merged is deleted in FieldWorks too
        var mergedEntries = fwData.Where(e => merged.TryGetValue(e.Id, out var intoId) && target.ContainsKey(intoId)).ToDictionary(e => e.Id, e => merged[e.Id]);
        var mergedSenses = fwData.SelectMany(e => e.Senses).Where(s => merged.TryGetValue(s.Id, out var intoId) && targetSenses.ContainsKey(intoId))
            .ToDictionary(s => s.Id, s => merged[s.Id]);
        if (mergedEntries.Count == 0 && mergedSenses.Count == 0) return new(fwData, crdtEntries, 0, 0);

        var changes = 0;
        var entries = fwData.ToDictionary(e => e.Id);
        var entryOf = fwData.SelectMany(e => e.Senses.Select(s => (s.Id, EntryId: e.Id))).ToDictionary(s => s.Id, s => s.EntryId);
        var left = mergedSenses.ToDictionary();
        foreach (var (sourceId, targetId) in mergedEntries)
        {
            await CreateMissingEntry(targetId);
            var combined = left.Where(c => IsInOneOfTheTwo(c.Key) && IsInOneOfTheTwo(c.Value)).ToDictionary();
            // Not through the validation: a merge that it would refuse is already made, and refusing it would stop every later sync
            IMiniLcmApi api = _isDryRun ? fwdataApi : fwdata;
            await api.MergeEntries(entries[sourceId], (await fwdata.GetEntry(targetId)) ?? entries[targetId], target[targetId], combined);
            changes++;
            foreach (var senseId in combined.Keys) left.Remove(senseId);
            foreach (var senseId in entryOf.Where(s => s.Value == sourceId).Select(s => s.Key).ToArray()) entryOf[senseId] = targetId;

            bool IsInOneOfTheTwo(Guid senseId) => entryOf.TryGetValue(senseId, out var entryId) && (entryId == sourceId || entryId == targetId);
        }
        foreach (var (senseId, intoId) in left)
        {
            var (entry, sense) = targetSenses[intoId];
            if (!entryOf.ContainsKey(intoId))
            {
                await CreateMissingEntry(entry.Id);
                await fwdataApi.CreateSense(entry.Id, WithoutContents(sense));
                entries[entry.Id] = entries[entry.Id] with { Senses = [.. entries[entry.Id].Senses, WithoutContents(sense)] };
                entryOf[intoId] = entry.Id;
            }
            if (_isDryRun) Record(fwdataApi, senseId, intoId);
            else await fwdata.CombineSenses(senseId, intoId, sense);
            changes++;
        }

        if (_isDryRun) return new(new MergedEntries(mergedEntries, mergedSenses).ApplyTo([.. entries.Values]), crdtEntries, changes, 0);
        var after = await fwdataApi.GetAllEntries().ToArrayAsync();
        var (numbered, numberChanges) = await SyncHomographNumbers(fwData, after, crdtEntries);
        return new(after, numbered, changes, numberChanges);

        async Task CreateMissingEntry(Guid id)
        {
            if (entries.ContainsKey(id)) return;
            entries[id] = await fwdataApi.CreateEntry(WithoutContents(target[id]), CreateEntryOptions.WithoutComplexFormsAndComponents);
            changes++;
        }
    }

    /// <summary>FieldWorks numbers the homographs again when it merges. The second diff would put the old numbers back, and the next sync the new ones.</summary>
    private async Task<(Entry[] Crdt, int Changes)> SyncHomographNumbers(Entry[] before, Entry[] after, Entry[] crdtEntries)
    {
        var numbers = before.ToDictionary(e => e.Id, e => e.HomographNumber);
        var changed = after.Where(e => numbers.TryGetValue(e.Id, out var number) && number != e.HomographNumber).ToDictionary(e => e.Id, e => e.HomographNumber);
        var changes = 0;
        for (var i = 0; i < crdtEntries.Length; i++)
        {
            var entry = crdtEntries[i];
            if (!changed.TryGetValue(entry.Id, out var number) || entry.HomographNumber == number) continue;
            await crdtApi.SubmitUpdateEntry(entry.Id, new UpdateObjectInput<Entry>().Set(e => e.HomographNumber, number));
            crdtEntries[i] = entry with { HomographNumber = number };
            changes++;
        }
        return (crdtEntries, changes);
    }

    private static IEnumerable<Guid> Ids(Entry[] entries) => entries.SelectMany(e => e.Senses.Select(s => s.Id).Prepend(e.Id));

    private static Entry WithoutContents(Entry entry)
    {
        var copy = entry.Copy();
        return copy with { Senses = [], Components = [], ComplexForms = [], VariantOf = [], Variants = [] };
    }

    private static Sense WithoutContents(Sense sense)
    {
        var copy = sense.Copy();
        copy.ExampleSentences = [];
        copy.Pictures = [];
        return copy;
    }

    private static void Record(IMiniLcmApi api, Guid sourceId, Guid intoId, IReadOnlyDictionary<Guid, Guid> senses) =>
        (api as RecordingMiniLcmApi)?.RecordMergeEntries(sourceId, intoId, senses);

    private static void Record(IMiniLcmApi api, Guid senseId, Guid intoId) =>
        (api as RecordingMiniLcmApi)?.RunRecords.Add(new("CombineSenses", $"Merge sense {senseId} into {intoId}"));
}
