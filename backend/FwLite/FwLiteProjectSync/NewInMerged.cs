using LcmCrdt;
using LcmCrdt.Merging;
using MiniLcm;
using MiniLcm.Models;
using MiniLcm.SyncHelpers;

namespace FwLiteProjectSync;

/// <summary>
/// While the merges of FieldWorks are synced as moves and a delete, what somebody adds to or writes in a merged word goes with it: a device that was offline doesn't know of the merge.
/// This puts it into the word that stays, with ordinary edits that every app understands. Also links that were new when the merge was synced, which the first diff deletes with the word.
/// </summary>
internal class NewInMerged(CrdtMiniLcmApi crdt, IMiniLcmApi crdtApi, IReadOnlySet<Guid> singleTextFields)
{
    private FieldWorksMerges _all = new([], [], []);
    private bool _hasChanged;

    /// <summary>Call it before the first diff. What is gone by now isn't late, but was deleted</summary>
    public async Task Start(MergedEntries merges)
    {
        var store = crdt.MergesOfFieldWorks;
        _all = await store.Load();
        foreach (var id in await store.FindRestoredOrDeletedInLite([.. _all.Entries.Keys, .. _all.Senses.Keys]))
        {
            _hasChanged |= _all.Entries.Remove(id) | _all.Senses.Remove(id);
        }
        if (!merges.IsEmpty) _all.Known.UnionWith((await store.FindLost([.. merges.Entries.Keys, .. merges.Senses.Keys], [])).Select(part => part.Id));
    }

    /// <summary>Call it after the first diff, when the merged ones are deleted in the CRDT</summary>
    public async Task<int> TakeAlong(Entry[] snapshot, MergedEntries merges)
    {
        var store = crdt.MergesOfFieldWorks;
        var all = _all;
        var hasChanged = await Remember(all, snapshot, merges) || _hasChanged;
        if (all.IsEmpty)
        {
            if (hasChanged) await store.Save(all);
            return 0;
        }

        var changes = 0;
        foreach (var part in await store.FindLost([.. all.Entries.Keys, .. all.Senses.Keys], all.Known)) changes += await TakeAlong(all, part);
        foreach (var (id, merge) in all.Entries.ToArray())
        {
            if (await store.GetEvenIfDeleted<Entry>(id) is not { DeletedAt: not null } now || Same(merge.Now, now)) continue;
            if (await GetTarget(all, id) is not { } intoId || await crdt.GetEntry(intoId) is not { } into) continue;
            var result = into.Copy();
            if (MergedTexts.CarryOver(new MergedTexts.Edit<Entry>(WithFields(merge.Now), WithFields(now)), new(WithFields(merge.IntoBefore), into, result, merge.IntoBefore), singleTextFields))
            {
                await crdtApi.UpdateEntry(into, result, crdtApi, null);
                changes++;
            }
            hasChanged = true;
            all.Entries[id] = merge with { Now = WithoutContents(now) };
        }
        foreach (var (id, merge) in all.Senses.ToArray())
        {
            if (await store.GetEvenIfDeleted<Sense>(id) is not { DeletedAt: not null } now || Same(merge.Now, now)) continue;
            if (await GetTarget(all, id) is not { } intoId || await crdt.GetSense(intoId) is not { } into) continue;
            foreach (var picture in now.Pictures.Where(p => !merge.Now.Pictures.Exists(old => old.Id == p.Id) && !into.Pictures.Exists(other => other.Id == p.Id)))
            {
                await crdtApi.SubmitCreatePicture(into.EntryId, intoId, picture);
                changes++;
            }
            var result = (await crdt.GetSense(intoId))!;
            into = result.Copy();
            result.SemanticDomains = [.. result.SemanticDomains.UnionBy(now.SemanticDomains.ExceptBy(merge.Now.SemanticDomains.Select(d => d.Id), d => d.Id), d => d.Id)];
            if (MergedTexts.CarryOver(new MergedTexts.Edit<Sense>(WithFields(merge.Now), WithFields(now)), new(WithFields(merge.IntoBefore), into, result, merge.IntoBefore), singleTextFields)
                || result.SemanticDomains.Count != into.SemanticDomains.Count)
            {
                await crdtApi.UpdateSense(into.EntryId, into, result, crdtApi);
                changes++;
            }
            hasChanged = true;
            all.Senses[id] = merge with { Now = WithoutContents(now) };
        }
        if (hasChanged || changes > 0) await store.Save(all);
        return changes;
    }

    /// <summary>What Lite had changed in them by now is in the first diff already, see <see cref="MergeSync.WithWhatLiteChangedInMerged"/></summary>
    private async Task<bool> Remember(FieldWorksMerges all, Entry[] snapshot, MergedEntries merges)
    {
        var isNew = false;
        var store = crdt.MergesOfFieldWorks;
        var senses = snapshot.SelectMany(e => e.Senses).ToDictionary(s => s.Id);
        var deletedInLite = await store.FindRestoredOrDeletedInLite([.. merges.Entries.Keys, .. merges.Senses.Keys]);
        merges = new(merges.Entries.Where(m => !deletedInLite.Contains(m.Key)).ToDictionary(), merges.Senses.Where(m => !deletedInLite.Contains(m.Key)).ToDictionary());
        foreach (var (id, intoId) in merges.Entries)
        {
            // One that Lite merged something into stays, or Lite merged it itself
            if (await store.GetEvenIfDeleted<Entry>(id) is not { DeletedAt: not null, Merged: null } now) continue;
            all.Entries[id] = new(intoId, WithoutContents(now), snapshot.FirstOrDefault(e => e.Id == intoId) is { } into ? WithoutContents(into) : new());
            isNew = true;
        }
        foreach (var (id, intoId) in merges.Senses)
        {
            if (await store.GetEvenIfDeleted<Sense>(id) is not { DeletedAt: not null, Merged: null } now) continue;
            all.Senses[id] = new(intoId, WithoutContents(now), senses.TryGetValue(intoId, out var into) ? WithoutContents(into) : new());
            isNew = true;
        }
        if (!isNew) return false;
        foreach (var entry in snapshot)
        {
            var isMerged = merges.Entries.ContainsKey(entry.Id);
            if (isMerged) all.Known.UnionWith(entry.Senses.Select(s => s.Id));
            foreach (var sense in entry.Senses.Where(s => isMerged || merges.Senses.ContainsKey(s.Id))) all.Known.UnionWith(sense.ExampleSentences.Select(e => e.Id));
            all.Known.UnionWith(entry.Components.Where(c => IsMerged(c.ComplexFormEntryId) || IsMerged(c.ComponentEntryId) || IsMerged(c.ComponentSenseId)).Select(c => c.MaybeId).OfType<Guid>());
            all.Known.UnionWith(entry.VariantOf.Where(v => IsMerged(v.VariantEntryId) || IsMerged(v.MainEntryId) || IsMerged(v.MainSenseId)).Select(v => v.MaybeId).OfType<Guid>());
        }
        return true;

        bool IsMerged(Guid? id) => id is { } known && (merges.Entries.ContainsKey(known) || merges.Senses.ContainsKey(known));
    }

    private async Task<int> TakeAlong(FieldWorksMerges all, IObjectWithId part)
    {
        switch (part)
        {
            // Maybe FieldWorks has just brought back the one that it was added to
            case Sense sense when await crdt.GetEntry(await GetTarget(all, sense.EntryId) ?? sense.EntryId) is { Id: var entryId }:
                sense.EntryId = entryId;
                sense.DeletedAt = null;
                sense.ExampleSentences = [];
                await crdtApi.SubmitCreateSense(entryId, sense);
                return 1;
            // Maybe of a sense that is new itself
            case ExampleSentence example when await crdt.GetSense(await GetTarget(all, example.SenseId) ?? example.SenseId) is { } sense:
                example.SenseId = sense.Id;
                example.DeletedAt = null;
                await crdtApi.SubmitCreateExampleSentence(sense.EntryId, sense.Id, example);
                return 1;
            case ComplexFormComponent link when await GetEnds(link.ComplexFormEntryId, link.ComponentEntryId, link.ComponentSenseId) is { } ends:
                // Only once: it gets another id, and somebody can delete that one
                all.Known.Add(link.Id);
                if ((await crdt.GetEntry(ends.OwnerId))!.Components.Exists(c => c.ComponentEntryId == ends.TargetId && c.ComponentSenseId == ends.SenseId)) return 0;
                await crdtApi.SubmitCreateComplexFormComponent(link with { Id = Guid.NewGuid(), DeletedAt = null, ComplexFormEntryId = ends.OwnerId, ComponentEntryId = ends.TargetId, ComponentSenseId = ends.SenseId });
                return 1;
            case Variant link when await GetEnds(link.VariantEntryId, link.MainEntryId, link.MainSenseId) is { } ends:
                all.Known.Add(link.Id);
                if ((await crdt.GetEntry(ends.OwnerId))!.VariantOf.Any(v => v.MainEntryId == ends.TargetId && v.MainSenseId == ends.SenseId)) return 0;
                await crdtApi.SubmitCreateVariant(link with { Id = Guid.NewGuid(), DeletedAt = null, VariantEntryId = ends.OwnerId, MainEntryId = ends.TargetId, MainSenseId = ends.SenseId });
                return 1;
            default: return 0;
        }

        async Task<(Guid OwnerId, Guid TargetId, Guid? SenseId)?> GetEnds(Guid ownerId, Guid targetId, Guid? senseId)
        {
            ownerId = await GetTarget(all, ownerId) ?? ownerId;
            if (senseId is { } id)
            {
                // It names the entry that the sense is in now
                if (await crdt.GetSense(await GetTarget(all, id) ?? id) is not { } sense) return null;
                (targetId, senseId) = (sense.EntryId, sense.Id);
            }
            else targetId = await GetTarget(all, targetId) ?? targetId;
            if (ownerId == targetId || await crdt.GetEntry(ownerId) is null || await crdt.GetEntry(targetId) is null) return null;
            return (ownerId, targetId, senseId);
        }
    }

    /// <summary>Where it is after all merges on both sides. Null if it isn't merged</summary>
    private async Task<Guid?> GetTarget(FieldWorksMerges all, Guid id)
    {
        HashSet<Guid> visited = [];
        var next = id;
        while (visited.Add(next))
        {
            if (await crdt.GetEntry(next) is not null || await crdt.GetSense(next) is not null) break;
            if (all.Entries.TryGetValue(next, out var entry)) next = entry.IntoId;
            else if (all.Senses.TryGetValue(next, out var sense)) next = sense.IntoId;
            else next = (await crdt.Merges.GetMergedInto([next])).GetValueOrDefault(next, next);
        }
        return next == id ? null : next;
    }

    private static bool Same(Entry before, Entry now) =>
        EntrySync.EntryDiffToUpdate(before, now) is null && CustomFieldValues.Diff(before.CustomFields, now.CustomFields).Length == 0;

    private static bool Same(Sense before, Sense now) =>
        SenseSync.SenseDiffToUpdate(before, now) is null && CustomFieldValues.Diff(before.CustomFields, now.CustomFields).Length == 0
        && before.Pictures.Select(p => p.Id).SequenceEqual(now.Pictures.Select(p => p.Id)) && before.SemanticDomains.Select(d => d.Id).SequenceEqual(now.SemanticDomains.Select(d => d.Id));

    private static T WithFields<T>(T o) where T : IHasCustomFields
    {
        o.CustomFields ??= new();
        return o;
    }

    private static Entry WithoutContents(Entry entry) => entry.Copy() with { Senses = [], Components = [], ComplexForms = [], VariantOf = [], Variants = [] };

    private static Sense WithoutContents(Sense sense)
    {
        var copy = sense.Copy();
        copy.ExampleSentences = [];
        return copy;
    }
}
