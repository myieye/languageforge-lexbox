using FwDataMiniLcmBridge.Api;
using LcmCrdt;
using LcmCrdt.Merging;
using Microsoft.Extensions.Logging;
using MiniLcm;
using MiniLcm.Models;

namespace FwLiteProjectSync;

/// <summary>
/// Repeats merges of entries and senses on the other side. The ordinary sync would move what it knows and delete the rest,
/// and a delete takes everything along that only the other side knows is in there.
/// </summary>
/// <param name="crdtApi">what the sync writes to, which records it in a dry run</param>
/// <param name="fwdataApi">the same for FieldWorks</param>
internal class MergeSync(CrdtMiniLcmApi crdt, FwDataMiniLcmApi fwdata, IMiniLcmApi crdtApi, IMiniLcmApi fwdataApi, ILogger logger, IReadOnlySet<Guid> singleTextFields)
{
    private static readonly MergedEntries _none = new(new Dictionary<Guid, Guid>(), new Dictionary<Guid, Guid>());

    /// <summary>Those since the last sync that <see cref="WithWhatLiteChangedInMerged"/> has found</summary>
    public MergedEntries MergesInFieldWorks { get; private set; } = _none;

    /// <summary>A dry run writes to a copy of the CRDT, but not to FieldWorks</summary>
    private readonly bool _isDryRun = fwdataApi is RecordingMiniLcmApi;

    /// <summary>
    /// Merges in the CRDT since the last sync whose author didn't know a custom field, for example with an older app. FieldWorks would join the texts,
    /// and then that would look like something to undo. Has to run before the merges of FieldWorks are repeated: their texts come with the first diff.
    /// </summary>
    public async Task<int> TakeCustomTextsAlong(Entry[] snapshot)
    {
        var changes = 0;
        foreach (var (id, intoId) in await crdt.Merges.GetMergedInto(Ids(snapshot)))
        {
            CustomFieldText[] texts = [];
            if (await crdt.GetEntry(intoId) is { } entry)
            {
                texts = await crdt.Merges.FindCustomTextsLeftBehind(id, entry);
                if (texts.Length > 0) await crdtApi.SetCustomFieldTexts<Entry>(intoId, intoId, texts);
            }
            else if (await crdt.GetSense(intoId) is { } sense)
            {
                texts = await crdt.Merges.FindCustomTextsLeftBehind(id, sense);
                if (texts.Length > 0) await crdtApi.SetCustomFieldTexts<Sense>(sense.EntryId, intoId, texts);
            }
            if (texts.Length > 0) changes++;
        }
        return changes;
    }

    private async Task<MergedEntries> FindMerges(Entry[] snapshot, Entry[] fwData)
    {
        // FieldWorks' merge leaves them out, see LexEntryMerge
        var droppedFields = await fwdata.GetCustomFieldDefinitions().Where(f => f.Type == CustomFieldType.RichMultiText).Select(f => f.Id).ToHashSetAsync();
        return MergedEntries.Find(snapshot, fwData, fwdata.GetForms, (into, other) => MergedTexts.HasAll(into, other, singleTextFields, droppedFields));
    }

    /// <summary>Merges made in FieldWorks since the last sync</summary>
    /// <returns>The snapshot with those merges, so that only the rest is synced. And FieldWorks's entries, with what the CRDT changed in a merged text</returns>
    public async Task<(Entry[] Snapshot, Entry[] FwData, int Changes)> RepeatInCrdt(Entry[] snapshot, Entry[] fwData)
    {
        var merges = await FindMerges(snapshot, fwData);
        if (merges.IsEmpty) return (snapshot, fwData, 0);
        var changes = 0;
        var lastSync = snapshot;
        var edited = await EditedInCrdt(snapshot, merges);
        // Before the merges of FieldWorks are repeated below, or those would count as Lite's
        var mergedInCrdt = await MergesOf(edited);
        var known = snapshot.Select(e => e.Id).ToHashSet();
        var knownSenses = snapshot.SelectMany(e => e.Senses).Select(s => s.Id).ToHashSet();
        foreach (var entry in fwData.Where(e => !known.Contains(e.Id) && merges.Entries.Values.Contains(e.Id)))
        {
            // Entries are only merged into something that exists
            if (await crdt.GetEntry(entry.Id) is not { } existing)
            {
                existing = await crdtApi.CreateEntry(WithoutContents(entry), CreateEntryOptions.ForSync);
                changes++;
            }
            // A sync that stopped halfway can have created it, with some of its senses, and even have merged the others into it
            var both = existing.Senses.IntersectBy(entry.Senses.Select(s => s.Id), s => s.Id).ExceptBy(knownSenses, s => s.Id);
            snapshot = [.. snapshot, WithoutContents(existing) with { Senses = [.. both] }];
        }
        knownSenses = [.. snapshot.SelectMany(e => e.Senses).Select(s => s.Id)];
        foreach (var entry in fwData)
        {
            foreach (var sense in entry.Senses.Where(s => !knownSenses.Contains(s.Id) && merges.Senses.Values.Contains(s.Id)))
            {
                var index = Array.FindIndex(snapshot, e => e.Id == entry.Id);
                if (index < 0) continue;
                // When Lite deleted the entry, the sense only goes into the snapshot. Then what was merged into it comes back, and isn't deleted
                var intoId = await FollowMerges(entry.Id);
                if (await crdt.GetEntry(intoId) is not null && await crdt.GetSense(sense.Id) is null)
                {
                    await crdtApi.SubmitCreateSense(intoId, WithoutContents(sense));
                    changes++;
                }
                snapshot = [.. snapshot];
                snapshot[index] = snapshot[index] with { Senses = [.. snapshot[index].Senses, WithoutContents(sense)] };
            }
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
        var withMerges = merges.ApplyTo(snapshot);
        // Several merges into something that Lite deleted can leave its contents in another order than FieldWorks. The diff would count moving them, and nothing would change.
        // What Lite merged into something that is still there isn't deleted, and keeps the moves
        Guid[] targets = [.. merges.Entries.Values.Concat(merges.Senses.Values).Distinct()];
        var mergedInto = await crdt.Merges.GetMergedInto(targets);
        HashSet<Guid> deleted = [];
        foreach (var target in targets)
        {
            var id = mergedInto.GetValueOrDefault(target, target);
            if (await crdt.GetEntry(id) is null && await crdt.GetSense(id) is null) deleted.Add(target);
        }
        var inFieldWorks = fwData.ToDictionary(e => e.Id);
        withMerges = [.. withMerges.Select(e => inFieldWorks.TryGetValue(e.Id, out var merged) ? InOrderOf(e, merged) : e)];
        return (withMerges, WithEditedTexts(lastSync, fwData, fwData, edited, merges, mergedInCrdt), changes);

        Entry InOrderOf(Entry entry, Entry merged)
        {
            if (!deleted.Contains(entry.Id) && !entry.Senses.Any(s => deleted.Contains(s.Id))) return entry;
            var senses = entry.Senses.Select(s =>
            {
                if (!deleted.Contains(s.Id) || merged.Senses.Find(other => other.Id == s.Id) is not { } mergedSense) return s;
                var copy = s.Copy();
                copy.ExampleSentences = [.. Sorted(s.ExampleSentences, mergedSense.ExampleSentences)];
                return copy;
            });
            return entry with { Senses = [.. deleted.Contains(entry.Id) ? Sorted(senses, merged.Senses) : senses] };
        }
    }

    /// <summary>What the CRDT merged of these, also what they were merged into</summary>
    private async Task<MergedEntries> MergesOf(Entry[] edited)
    {
        return new(await Follow(edited), await Follow(edited.SelectMany(e => e.Senses)));

        async Task<Dictionary<Guid, Guid>> Follow<T>(IEnumerable<T> edited) where T : class, IMergeable
        {
            Dictionary<Guid, Guid> mergedInto = [];
            foreach (var start in edited)
            {
                for (var next = start; next?.Merged?.IntoId is { } intoId && mergedInto.TryAdd(next.Id, intoId);) next = await crdt.Merges.GetEvenIfMerged<T>(intoId);
            }
            return mergedInto;
        }
    }

    /// <summary>
    /// For merges made in FieldWorks that are synced as moves and a delete: takes along what Lite changed in the merged ones since the last sync, with ordinary edits.
    /// The first diff gets the two sides as if Lite had made its changes before the last sync, so that FieldWorks's merge had them too.
    /// One that Lite merged something into is left as it is: <see cref="WithWhatLiteMergedInto"/> keeps it.
    /// So is one that was merged into something that Lite deleted: nobody deleted that one, and the second diff takes it out again.
    /// </summary>
    public async Task<(Entry[] Snapshot, Entry[] FwData)> WithWhatLiteChangedInMerged(Entry[] snapshot, Entry[] fwData)
    {
        var merges = MergesInFieldWorks = await FindMerges(snapshot, fwData);
        if (merges.IsEmpty) return (snapshot, fwData);
        var now = await crdtApi.GetAllEntries().ToArrayAsync();
        var mergedInLite = await crdt.Merges.GetMergedInto(Ids(snapshot));
        (snapshot, merges) = WithMergesIntoDeleted(snapshot, fwData, merges, now, mergedInLite);
        if (merges.IsEmpty) return (snapshot, fwData);
        var targetsOfLite = mergedInLite.Values.ToHashSet();
        var kept = now.Concat(snapshot).Where(e => merges.Entries.ContainsKey(e.Id) && e.Senses.Select(s => s.Id).Prepend(e.Id).Any(targetsOfLite.Contains))
            .SelectMany(e => e.Senses.Select(s => s.Id).Prepend(e.Id)).Concat(targetsOfLite)
            .Where(id => merges.Entries.ContainsKey(id) || merges.Senses.ContainsKey(id)).ToHashSet();

        var edited = await EditedInCrdt(snapshot, merges);
        var editedMerges = await MergesOf(edited);
        // What stays keeps its texts
        var (entriesBefore, allSensesBefore) = (snapshot.ToDictionary(e => e.Id), Senses(snapshot).ToDictionary(s => s.Id));
        edited = [.. edited.Select(e => (kept.Contains(e.Id) ? entriesBefore[e.Id] : e) with { Senses = [.. e.Senses.Select(s => kept.Contains(s.Id) ? allSensesBefore[s.Id] : s)] })];
        fwData = WithEditedTexts(snapshot, fwData, fwData, edited, merges, editedMerges);

        merges = new(merges.Entries.Where(m => !kept.Contains(m.Key)).ToDictionary(), merges.Senses.Where(m => !kept.Contains(m.Key)).ToDictionary());
        (snapshot, fwData) = (Copy(snapshot), Copy(fwData));
        // Without the contents, because those can have been in another one at the last sync. They stay where they are
        Follow(merges.Entries, snapshot, fwData, [.. now.Select(e => e with { Senses = [.. e.Senses.Select(WithoutContents)] })], e => e.Senses, s => s.Id);
        var (sensesBefore, senses, sensesNow) = (Senses(snapshot), Senses(fwData), Senses(now));
        Follow(merges.Senses, sensesBefore, senses, sensesNow, s => s.ExampleSentences, e => e.Id);
        Follow(merges.Senses, sensesBefore, senses, sensesNow, s => s.Pictures, p => p.Id);
        foreach (var (sourceId, targetId) in merges.Senses)
        {
            if (sensesBefore.FirstOrDefault(s => s.Id == sourceId) is not { } before || sensesNow.FirstOrDefault(s => s.Id == sourceId) is not { } source) continue;
            var target = senses.First(s => s.Id == targetId);
            target.SemanticDomains = [.. target.SemanticDomains.UnionBy(source.SemanticDomains.ExceptBy(before.SemanticDomains.Select(d => d.Id), d => d.Id), d => d.Id)];
        }
        return (snapshot, fwData);

        static Entry[] Copy(Entry[] entries) => [.. entries.Select(e => e with { Senses = [.. e.Senses.Select(s => s.Copy())] })];
        static Sense[] Senses(Entry[] entries) => [.. entries.SelectMany(e => e.Senses)];
    }

    /// <summary>
    /// Takes the merges into something that Lite deleted as if they had been there at the last sync already. Then the first diff has nothing to do for them,
    /// and the CRDT keeps what was merged. Written as moves and a delete, it would be deleted on both sides.
    /// </summary>
    /// <returns>the snapshot with those merges, and the others</returns>
    private static (Entry[] Snapshot, MergedEntries Others) WithMergesIntoDeleted(Entry[] snapshot, Entry[] fwData, MergedEntries merges, Entry[] now, IReadOnlyDictionary<Guid, Guid> mergedInLite)
    {
        var (idsBefore, idsNow) = (Ids(snapshot).ToHashSet(), Ids(now).ToHashSet());
        // The snapshot doesn't know senses that are new in FieldWorks
        var newInDeleted = fwData.Where(e => IsDeleted(e.Id))
            .SelectMany(e => e.Senses.Where(s => !idsBefore.Contains(s.Id) && merges.Senses.Values.Contains(s.Id)).Select(s => (EntryId: e.Id, Sense: s))).ToArray();
        var intoDeleted = new MergedEntries(merges.Entries.Where(m => IsDeleted(m.Value)).ToDictionary(),
            merges.Senses.Where(m => IsDeleted(m.Value) || newInDeleted.Any(s => s.Sense.Id == m.Value)).ToDictionary());
        if (intoDeleted.IsEmpty) return (snapshot, merges);
        snapshot = [.. snapshot.Select(e => e with { Senses = [.. e.Senses, .. newInDeleted.Where(s => s.EntryId == e.Id).Select(s => WithoutContents(s.Sense))] })];
        var inFieldWorks = fwData.ToDictionary(e => e.Id);
        return ([.. intoDeleted.ApplyTo(snapshot).Select(e => inFieldWorks.TryGetValue(e.Id, out var merged) ? AsInFieldWorks(e, merged) : e)], new(merges.Entries.Except(intoDeleted.Entries).ToDictionary(), merges.Senses.Except(intoDeleted.Senses).ToDictionary()));

        // Not what Lite merged into something that is still there
        bool IsDeleted(Guid id) => idsBefore.Contains(id) && !idsNow.Contains(mergedInLite.GetValueOrDefault(id, id));

        // With the texts and the order of FieldWorks, or the diff would count changes of something that is gone. What is in it can still be there
        Entry AsInFieldWorks(Entry entry, Entry merged)
        {
            var senses = entry.Senses.Select(s =>
            {
                if (!intoDeleted.Senses.Values.Contains(s.Id) || merged.Senses.Find(other => other.Id == s.Id) is not { } mergedSense) return s;
                var copy = WithoutContents(mergedSense);
                copy.ExampleSentences = [.. Sorted(s.ExampleSentences, mergedSense.ExampleSentences)];
                copy.Pictures = s.Pictures;
                return copy;
            }).ToList();
            if (!intoDeleted.Entries.Values.Contains(entry.Id)) return entry with { Senses = senses };
            return merged with { Senses = [.. Sorted(senses, merged.Senses)], Components = entry.Components, ComplexForms = entry.ComplexForms, VariantOf = entry.VariantOf, Variants = entry.Variants };
        }
    }

    private static IEnumerable<T> Sorted<T>(IEnumerable<T> items, List<T> like) where T : IObjectWithId =>
        items.OrderBy(item => like.FindIndex(other => other.Id == item.Id) is >= 0 and var index ? index : int.MaxValue);

    /// <summary>What Lite put into a merged one goes to where it was merged, and what Lite moved out of it stays where Lite moved it</summary>
    private static void Follow<TParent, T>(IReadOnlyDictionary<Guid, Guid> merged, TParent[] before, TParent[] fwData, TParent[] now, Func<TParent, List<T>> contents, Func<T, Guid> getId)
        where TParent : class, IObjectWithId
    {
        // A picture can be in two
        var parentNow = now.SelectMany(p => contents(p).Select(c => (Id: getId(c), ParentId: p.Id))).DistinctBy(c => c.Id).ToDictionary(c => c.Id, c => c.ParentId);
        foreach (var (sourceId, targetId) in merged)
        {
            if (Find(before, sourceId) is not { } source || Find(fwData, targetId) is not { } target || Find(now, sourceId) is not { } current) continue;
            foreach (var item in contents(current).ExceptBy(contents(source).Select(getId), getId).ToArray())
            {
                var (parentBefore, parentInFwData) = (ParentOf(before, getId(item)), ParentOf(fwData, getId(item)));
                // FieldWorks moved or deleted it too, and that wins
                if (parentBefore?.Id != parentInFwData?.Id) continue;
                contents(source).Add(Take(parentBefore, item));
                contents(target).Add(Take(parentInFwData, item));
            }
            foreach (var item in contents(source).Where(c => contents(target).Any(t => getId(t) == getId(c))).ToArray())
            {
                if (!parentNow.TryGetValue(getId(item), out var parentId) || parentId == sourceId) continue;
                // It would be deleted there with the rest
                if (Find(before, parentId) is not null && Find(fwData, parentId) is null) continue;
                Take(source, item);
                if (Find(before, targetId) is { } targetBefore) contents(targetBefore).Add(item);
                else Take(target, item);
            }
        }

        static TParent? Find(TParent[] parents, Guid id) => parents.FirstOrDefault(p => p.Id == id);
        TParent? ParentOf(TParent[] parents, Guid id) => parents.FirstOrDefault(p => contents(p).Any(c => getId(c) == id));
        T Take(TParent? parent, T item)
        {
            if (parent is null) return item;
            var index = contents(parent).FindIndex(c => getId(c) == getId(item));
            var taken = contents(parent)[index];
            contents(parent).RemoveAt(index);
            return taken;
        }
    }

    /// <summary>What was merged in FieldWorks, and what it was merged into, as they are in the CRDT. After a sync that was killed it can have merged them already.</summary>
    private async Task<Entry[]> EditedInCrdt(Entry[] snapshot, MergedEntries merges)
    {
        HashSet<Guid> entryIds = [.. merges.Entries.Keys, .. merges.Entries.Values];
        HashSet<Guid> senseIds = [.. merges.Senses.Keys, .. merges.Senses.Values];
        List<Entry> edited = [];
        foreach (var entry in snapshot.Where(e => entryIds.Contains(e.Id) || e.Senses.Any(s => senseIds.Contains(s.Id))))
        {
            List<Sense> senses = [];
            foreach (var sense in entry.Senses.Where(s => senseIds.Contains(s.Id)))
            {
                if (await crdt.Merges.GetEvenIfMerged<Sense>(sense.Id) is { } current) senses.Add(current);
            }
            edited.Add((await crdt.Merges.GetEvenIfMerged<Entry>(entry.Id) ?? entry) with { Senses = senses });
        }
        return [.. edited];
    }

    /// <param name="lastSync">without the merges, and without what is new since: its texts would look like old ones</param>
    /// <param name="fwData">what the first diff gets. Only copies of its entries are changed</param>
    /// <param name="merged">the entries of the side that merged, as they are now</param>
    /// <param name="edited">the entries of the other side</param>
    /// <param name="editedMerges">what the other side merged itself. Not needed for the merges of Lite: those of FieldWorks are in all of these by then</param>
    private Entry[] WithEditedTexts(Entry[] lastSync, Entry[] fwData, Entry[] merged, Entry[] edited, MergedEntries merges, MergedEntries editedMerges)
    {
        var (entriesBefore, entriesMerged, entriesEdited) = (lastSync.ToDictionary(e => e.Id), merged.ToDictionary(e => e.Id), edited.ToDictionary(e => e.Id));
        var (sensesBefore, sensesMerged, sensesEdited) = (Senses(lastSync), Senses(merged), Senses(edited));
        // For the merges of Lite, carrying over the text of the merged one does the same
        var isMergedInFwData = ReferenceEquals(merged, fwData);
        return [.. fwData.Select(entry =>
        {
            var copy = entry with { LexemeForm = entry.LexemeForm.Copy(), CitationForm = entry.CitationForm.Copy(), Note = entry.Note.Copy(), LiteralMeaning = entry.LiteralMeaning.Copy(), CustomFields = entry.CustomFields?.Copy(), Senses = [.. entry.Senses.Select(s => s.Copy())] };
            var isChanged = false;
            var isMergedToo = merges.Entries.Any(m => m.Value == entry.Id && (editedMerges.Entries.ContainsKey(m.Key) || editedMerges.Entries.ContainsKey(entry.Id)));
            foreach (var id in From(merges.Entries, entry.Id))
            {
                if (entriesBefore.TryGetValue(id, out var before) && entriesEdited.TryGetValue(id, out var now)
                    && entriesMerged.TryGetValue(entry.Id, out var intoMerged))
                {
                    var intoBefore = entriesBefore.GetValueOrDefault(entry.Id) ?? new() { CustomFields = new() };
                    isChanged |= MergedTexts.CarryOver(new(before, now, isMergedToo, HasMerged(editedMerges.Entries, id, From(merges.Entries, entry.Id))), new MergedTexts.Target<Entry>(intoBefore, intoMerged, copy, entriesEdited.GetValueOrDefault(entry.Id, intoBefore)), singleTextFields);
                }
            }
            // A text of one that was merged on there went along with it
            if (isMergedInFwData && entriesEdited.TryGetValue(entry.Id, out var editedEntry) && entriesMerged.TryGetValue(entry.Id, out var mergedEntry) && !editedMerges.Entries.ContainsKey(entry.Id))
            {
                var target = new MergedTexts.Target<Entry>(entriesBefore.GetValueOrDefault(entry.Id) ?? new() { CustomFields = new() }, mergedEntry, copy, editedEntry);
                Guid[] sources = [.. From(merges.Entries, entry.Id).Where(id => id != entry.Id && entriesBefore.ContainsKey(id))];
                isChanged |= MergedTexts.KeepFirstTexts([.. sources.Select(id => entriesBefore[id])], [.. sources.Where(id => HasMerged(editedMerges.Entries, entry.Id, [id])).Select(id => entriesBefore[id])], target, singleTextFields);
            }
            foreach (var sense in copy.Senses)
            {
                var isSenseMergedToo = merges.Senses.Any(m => m.Value == sense.Id && (editedMerges.Senses.ContainsKey(m.Key) || editedMerges.Senses.ContainsKey(sense.Id)));
                foreach (var id in From(merges.Senses, sense.Id))
                {
                    if (sensesBefore.TryGetValue(id, out var before) && sensesEdited.TryGetValue(id, out var now)
                        && sensesMerged.TryGetValue(sense.Id, out var intoMerged))
                    {
                        var intoBefore = sensesBefore.GetValueOrDefault(sense.Id) ?? new() { CustomFields = new() };
                        isChanged |= MergedTexts.CarryOver(new(before, now, isSenseMergedToo, HasMerged(editedMerges.Senses, id, From(merges.Senses, sense.Id))), new MergedTexts.Target<Sense>(intoBefore, intoMerged, sense, sensesEdited.GetValueOrDefault(sense.Id, intoBefore)), singleTextFields);
                    }
                }
                if (!isMergedInFwData || !sensesEdited.TryGetValue(sense.Id, out var editedSense) || !sensesMerged.TryGetValue(sense.Id, out var mergedSense) || editedMerges.Senses.ContainsKey(sense.Id)) continue;
                var target = new MergedTexts.Target<Sense>(sensesBefore.GetValueOrDefault(sense.Id) ?? new() { CustomFields = new() }, mergedSense, sense, editedSense);
                Guid[] senseSources = [.. From(merges.Senses, sense.Id).Where(id => id != sense.Id && sensesBefore.ContainsKey(id))];
                isChanged |= MergedTexts.KeepFirstTexts([.. senseSources.Select(id => sensesBefore[id])], [.. senseSources.Where(id => HasMerged(editedMerges.Senses, sense.Id, [id])).Select(id => sensesBefore[id])], target, singleTextFields);
            }
            return isChanged ? copy : entry;
        })];

        static bool HasMerged(IReadOnlyDictionary<Guid, Guid> merged, Guid id, IEnumerable<Guid> others) => others.Any(other =>
        {
            HashSet<Guid> visited = [other];
            while (merged.TryGetValue(other, out var intoId))
            {
                if (intoId == id) return true;
                if (!visited.Add(intoId)) return false;
                other = intoId;
            }
            return false;
        });
        static Dictionary<Guid, Sense> Senses(Entry[] entries) => entries.SelectMany(e => e.Senses).ToDictionary(s => s.Id);
        // The one that stays too: somebody can have changed its text on one side, and the merge on the other
        static IEnumerable<Guid> From(IReadOnlyDictionary<Guid, Guid> merged, Guid id) =>
            merged.Where(m => m.Value == id).Select(m => m.Key).ToArray() is { Length: > 0 } sources ? [.. sources, id] : [];
    }

    private async Task<Guid> FollowMerges(Guid id) => (await crdt.Merges.GetMergedInto([id])).GetValueOrDefault(id, id);

    /// <summary>
    /// Somebody who deletes an entry or sense in FieldWorks doesn't know that something was merged or moved into it in the CRDT since the last sync, and that must not go with it.
    /// So the first diff takes it as still there, with its links, and the second one creates it again.
    /// </summary>
    public async Task<Entry[]> WithWhatLiteMergedInto(Entry[] snapshot, Entry[] fwData)
    {
        var fwDataEntries = fwData.ToDictionary(e => e.Id);
        var fwDataSenses = fwData.SelectMany(e => e.Senses).Select(s => s.Id).ToHashSet();
        // What FieldWorks moved elsewhere isn't gone with it, and must not be there twice
        var fwDataParts = fwData.SelectMany(e => e.Senses).SelectMany(Parts).ToHashSet();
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

        // Nobody wanted to delete a sense or part that Lite moved here and that is still at its old place in FieldWorks. When FieldWorks moved it too, or the sense that it is in now, it goes there
        var (parentsBefore, parentsInFwData) = (Parents(snapshot), Parents(fwData));
        bool HasMovedIn(IEnumerable<(Guid Id, Guid ParentId)> now) => now.Any(part => parentsInFwData.TryGetValue(part.Id, out var inFwData)
            && (!parentsBefore.TryGetValue(part.Id, out var before) || (before == inFwData && before != part.ParentId))
            && !(parentsInFwData.TryGetValue(part.ParentId, out var entryId) && parentsBefore.GetValueOrDefault(part.ParentId) != entryId));

        List<Entry> keptEntries = [];
        foreach (var entry in goneEntries)
        {
            if (!goneInFwDataOnly.TryGetValue(entry.Id, out var current)) continue;
            var isKept = entriesMergedInto.Contains(entry.Id)
                || HasMovedIn(ParentsIn(current))
                // Something that was new in the CRDT isn't in the snapshot
                || (Contents(current).Except(Contents(entry)).Any() && await crdt.Merges.HasMerged(entry.Id));
            if (!isKept) continue;
            keptEntries.Add(entry with
            {
                Senses = [.. entry.Senses.Where(s => !fwDataSenses.Contains(s.Id)).Select(WithoutMovedParts)],
                Components = [.. entry.Components.Select(WithEntryOfItsSense)],
            });
        }
        List<(Guid EntryId, Sense Sense)> keptSenses = [];
        foreach (var (entry, sense) in goneSenses)
        {
            if (await crdt.GetSense(sense.Id) is not { } current) continue;
            var isKept = mergedNow.ContainsValue(sense.Id)
                || HasMovedIn(Parts(current).Select(id => (id, current.Id)))
                || (Parts(current).Except(Parts(sense)).Any() && await crdt.Merges.HasMerged(sense.Id));
            if (isKept) keptSenses.Add((entry.Id, WithoutMovedParts(sense)));
        }
        if (keptEntries.Count == 0 && keptSenses.Count == 0) return fwData;

        var kept = keptEntries.SelectMany(e => e.Senses.Select(s => s.Id).Append(e.Id)).Concat(keptSenses.Select(s => s.Sense.Id)).ToHashSet();
        var snapshotEntries = snapshot.ToDictionary(e => e.Id);
        return [.. fwData.Select(e => snapshotEntries.TryGetValue(e.Id, out var before) ? WithLinksTo(e, before) : e)
            .Select(e => keptSenses.Any(s => s.EntryId == e.Id) ? WithKeptSenses(e) : e), .. keptEntries];

        static IEnumerable<Guid> Contents(Entry entry) => entry.Senses.SelectMany(s => Parts(s).Prepend(s.Id));
        static IEnumerable<(Guid Id, Guid ParentId)> ParentsIn(Entry entry) => entry.Senses.SelectMany(s => Parts(s).Select(id => (id, s.Id)).Prepend((s.Id, entry.Id)));
        static Dictionary<Guid, Guid> Parents(Entry[] entries) => entries.SelectMany(ParentsIn).DistinctBy(p => p.Id).ToDictionary(p => p.Id, p => p.ParentId);
        static IEnumerable<Guid> Parts(Sense sense) => sense.ExampleSentences.Select(e => e.Id).Concat(sense.Pictures.Select(p => p.Id));

        Sense WithoutMovedParts(Sense sense)
        {
            if (!Parts(sense).Any(fwDataParts.Contains)) return sense;
            var copy = sense.Copy();
            copy.ExampleSentences.RemoveAll(e => fwDataParts.Contains(e.Id));
            copy.Pictures.RemoveAll(p => fwDataParts.Contains(p.Id));
            return copy;
        }

        ComplexFormComponent WithEntryOfItsSense(ComplexFormComponent component)
        {
            if (component.ComponentSenseId is not { } senseId || !parentsInFwData.TryGetValue(senseId, out var entryId) || entryId == component.ComponentEntryId) return component;
            var copy = component.Copy();
            copy.ComponentEntryId = entryId;
            return copy;
        }

        Entry WithKeptSenses(Entry entry) => entry with
        {
            Senses = InTheirPlaces(entry.Senses, snapshotEntries[entry.Id].Senses, s => s.Id, keptSenses.Where(s => s.EntryId == entry.Id).Select(s => s.Sense)),
        };

        // The first diff would move them if they were anywhere else
        static List<T> InTheirPlaces<T, TKey>(IEnumerable<T> items, IEnumerable<T> old, Func<T, TKey> getKey, IEnumerable<T> kept)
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

        // FieldWorks deleted these with the entry or sense
        Entry WithLinksTo(Entry entry, Entry before) => entry with
        {
            Components = InTheirPlaces(entry.Components, before.Components, c => (c.ComponentEntryId, c.ComponentSenseId),
                before.Components.Where(c => kept.Contains(c.ComponentSenseId ?? c.ComponentEntryId))),
            VariantOf = [.. entry.VariantOf, .. before.VariantOf.Where(v => kept.Contains(v.Ends().TargetId))],
        };
    }

    /// <summary>
    /// The first diff as if FieldWorks had made the merges of the CRDT before anything else, before the last sync even. So what FieldWorks changed in a merged entry,
    /// its links, its senses or its texts goes to where they are now.
    /// </summary>
    public async Task<(Entry[] Snapshot, Entry[] FwData)> WithMergesOfLite(Entry[] snapshot, Entry[] fwData)
    {
        var fwDataIds = Ids(fwData).ToHashSet();
        // Of what FieldWorks deleted, nothing should be deleted in the other entry
        var merged = (await crdt.Merges.GetMergedInto(Ids(snapshot))).Where(m => fwDataIds.Contains(m.Key)).ToDictionary();
        if (merged.Count == 0) return (snapshot, fwData);

        var lastSync = snapshot;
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
        var both = merged.Where(m => bothIds.Contains(m.Value)).ToLookup(m => entryIds.Contains(m.Key));
        var merges = new MergedEntries(both[true].ToDictionary(), both[false].ToDictionary());
        var targetIds = merges.Entries.Values.ToHashSet();
        // Not where the snapshot has it: a move, or the undo of another merge, can have taken the sense to another entry since
        foreach (var id in merges.Senses.Values.Distinct())
        {
            if (await crdt.GetSense(id) is { } sense) targetIds.Add(sense.EntryId);
        }
        var targets = await crdt.GetEntriesByIds(targetIds);
        return (merges.ApplyTo(snapshot, joinVariants: true), merges.ApplyTo(WithEditedTexts(lastSync, fwData, [.. targets], fwData, merges, _none), joinVariants: true));

        static Entry[] WithSense(Entry[] entries, Sense sense) =>
            [.. entries.Select(e => e.Id == sense.EntryId ? e with { Senses = [.. e.Senses, WithoutContents(sense)] } : e)];
    }

    public record Result(Entry[] FwData, Entry[] Crdt, int Changes, int Refused = 0);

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
        if (mergedEntries.Count == 0 && mergedSenses.Count == 0) return new(fwData, crdtEntries, 0);

        var changes = 0;
        var entries = fwData.ToDictionary(e => e.Id);
        var entryOf = fwData.SelectMany(e => e.Senses.Select(s => (s.Id, EntryId: e.Id))).ToDictionary(s => s.Id, s => s.EntryId);
        var left = mergedSenses.ToDictionary();
        HashSet<Guid> refused = [];
        // The one with the chosen headword first: it brings its form along, and the form of the target becomes an allomorph. Later its text would be overwritten
        var headwordWs = (await fwdata.GetWritingSystems()).Vernacular[0].WsId;
        foreach (var (sourceId, targetId) in mergedEntries.OrderByDescending(m => Form(target[m.Value]) is { } chosen && chosen == Form(entries[m.Key])))
        {
            await CreateMissingEntry(targetId);
            var combined = left.Where(c => IsInOneOfTheTwo(c.Key) && IsInOneOfTheTwo(c.Value)).ToDictionary();
            // Not through the validation: a merge that it would refuse is already made, and refusing it would stop every later sync
            IMiniLcmApi api = _isDryRun ? fwdataApi : fwdata;
            var current = await fwdata.GetEntry(targetId) ?? entries[targetId];
            if (!await TryMerge(sourceId, targetId, () => api.MergeEntries(entries[sourceId], current, target[targetId], combined))) continue;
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
                changes++;
                entries[entry.Id] = entries[entry.Id] with { Senses = [.. entries[entry.Id].Senses, WithoutContents(sense)] };
                entryOf[intoId] = entry.Id;
            }
            if (_isDryRun) Record(fwdataApi, senseId, intoId);
            else if (!await TryMerge(senseId, intoId, () => fwdata.CombineSenses(senseId, intoId, sense))) continue;
            changes++;
        }

        if (_isDryRun) return new(new MergedEntries(mergedEntries, mergedSenses).ApplyTo([.. entries.Values]), crdtEntries, changes);
        var after = await fwdataApi.GetAllEntries().ToArrayAsync();
        // A word and its meaning that were refused together were one merge
        var refusedMerges = refused.Count(id => !entryOf.TryGetValue(id, out var entryId) || !refused.Contains(entryId));
        return new(after, WithRefused(crdtEntries, after), changes, refusedMerges);

        // liblcm takes back what it did until then. If this stopped the sync, it would also stop every later one
        async Task<bool> TryMerge(Guid id, Guid intoId, Func<Task> merge)
        {
            try
            {
                await merge();
                return true;
            }
            catch (Exception e)
            {
                logger.LogError(e, "FieldWorks can't merge {Id} into {IntoId}. Its contents move, and the rest of it stays and comes back in the CRDT", id, intoId);
                refused.Add(id);
                return false;
            }
        }

        // The second diff would delete them, with everything that only FieldWorks knows
        Entry[] WithRefused(Entry[] crdt, Entry[] fwData)
        {
            if (refused.Count == 0) return crdt;
            return
            [
                .. crdt.Select(e => e with { Senses = [.. e.Senses, .. (fwData.FirstOrDefault(f => f.Id == e.Id)?.Senses ?? []).Where(s => refused.Contains(s.Id)).Select(WithoutContents)] }),
                .. fwData.Where(e => refused.Contains(e.Id)).Select(e => WithoutContents(e) with { Senses = [.. e.Senses.Where(s => refused.Contains(s.Id)).Select(WithoutContents)] })
            ];
        }

        string? Form(Entry entry) => entry.LexemeForm.Values.TryGetValue(headwordWs, out var form) ? form : null;

        async Task CreateMissingEntry(Guid id)
        {
            if (entries.ContainsKey(id)) return;
            entries[id] = await fwdataApi.CreateEntry(WithoutContents(target[id]), CreateEntryOptions.ForSync);
            changes++;
        }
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
