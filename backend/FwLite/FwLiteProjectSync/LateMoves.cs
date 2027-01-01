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
    /// If its old place is gone too, it is taken out of the snapshot instead, and the sync creates it where FieldWorks has it, with what FW Lite changed in it.
    /// </summary>
    /// <returns>also what the CRDT gets from FieldWorks: without examples that FW Lite deleted, which it would create along with those, and with what FW Lite wrote in them</returns>
    public static async Task<(int Changes, Entry[] FwData)> Restore(Entry[] snapshot, Entry[] fwData, CrdtMiniLcmApi crdt, IMiniLcmApi crdtApi, IReadOnlySet<Guid> singleTextFields)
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
        Dictionary<Guid, (ExampleSentence Before, ExampleSentence Lite)> examplesCreatedAnew = [];
        Dictionary<Guid, (Picture Before, Picture? Lite)> picturesCreatedAnew = [];
        var inSnapshot = Parts(snapshot).ToHashSet();
        var examplesInFwData = fwData.SelectMany(entry => entry.Senses).SelectMany(sense => sense.ExampleSentences).DistinctBy(example => example.Id).ToDictionary(example => example.Id);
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
                foreach (var example in sense.ExampleSentences)
                    if (examples.TryGetValue(example.Id, out var ofDeletedEntry)) examplesCreatedAnew[example.Id] = (example, ofDeletedEntry);
                foreach (var picture in sense.Pictures) picturesCreatedAnew[picture.Id] = (picture, lostSense.Pictures.Find(other => other.Id == picture.Id));
                toLeaveOut.UnionWith(sense.ExampleSentences.Select(example => example.Id).Where(deleted.Contains));
                foreach (var example in sense.ExampleSentences.Where(example => !examples.ContainsKey(example.Id) && !deleted.Contains(example.Id)))
                    changes += await SyncMovedAway(example);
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
                examplesCreatedAnew[example.Id] = (example, lostExample);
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
        return (changes, createdAnew.Count + examplesCreatedAnew.Count == 0 ? fwData : [.. fwData.Select(AsCreatedAnew)]);

        // FW Lite moved it into something that is still there, so it isn't created along with its old sense
        async Task<int> SyncMovedAway(ExampleSentence example)
        {
            toLeaveOut.Add(example.Id);
            if (await crdt.GetExampleSentence(example.Id) is not { } current) return 0;
            var entryId = (await crdt.GetSense(current.SenseId))!.EntryId;
            if (examplesInFwData.GetValueOrDefault(example.Id) is { } inFieldWorks) return await ExampleSentenceSync.Sync(entryId, current.SenseId, example, inFieldWorks, crdtApi);
            await crdtApi.DeleteExampleSentence(entryId, current.SenseId, example.Id);
            return 1;
        }

        Entry AsCreatedAnew(Entry entry)
        {
            if (!entry.Senses.Any(sense => createdAnew.ContainsKey(sense.Id) || sense.Pictures.Any(picture => picturesCreatedAnew.ContainsKey(picture.Id))
                || sense.ExampleSentences.Any(example => toLeaveOut.Contains(example.Id) || examplesCreatedAnew.ContainsKey(example.Id)))) return entry;
            var copy = entry.Copy();
            foreach (var sense in copy.Senses)
            {
                sense.ExampleSentences.RemoveAll(example => toLeaveOut.Contains(example.Id));
                if (createdAnew.TryGetValue(sense.Id, out var old)) TakeLiteChangesAlong(old.Before, old.Lite, sense, singleTextFields);
                foreach (var example in sense.ExampleSentences)
                    if (examplesCreatedAnew.TryGetValue(example.Id, out var oldExample)) TakeLiteChangesAlong(oldExample.Before, oldExample.Lite, example, singleTextFields);
                // FieldWorks moved them into another sense
                sense.Pictures.RemoveAll(picture => picturesCreatedAnew.TryGetValue(picture.Id, out var oldPicture) && oldPicture.Lite is null);
                foreach (var picture in sense.Pictures)
                    if (picturesCreatedAnew.TryGetValue(picture.Id, out var oldPicture)) Apply(PictureSync.DiffToUpdate(oldPicture.Before, oldPicture.Lite!), PictureSync.DiffToUpdate(oldPicture.Before, picture), picture);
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

    /// <summary>Where both changed the same, FieldWorks wins, as in the rest of the sync</summary>
    private static void TakeLiteChangesAlong(Sense before, Sense lite, Sense fwData, IReadOnlySet<Guid> singleTextFields)
    {
        if (lite.PartOfSpeechId != before.PartOfSpeechId && fwData.PartOfSpeechId == before.PartOfSpeechId) (fwData.PartOfSpeechId, fwData.PartOfSpeech) = (lite.PartOfSpeechId, lite.PartOfSpeech);
        Apply(SenseSync.SenseDiffToUpdate(before, lite), SenseSync.SenseDiffToUpdate(before, fwData), fwData);
        fwData.CustomFields = WithLiteTexts(before.CustomFields, lite.CustomFields, fwData.CustomFields, singleTextFields);
        TakeItemsAlong(before.SemanticDomains, lite.SemanticDomains, fwData.SemanticDomains, domain => domain.Id);
        foreach (var picture in lite.Pictures.Where(p => !before.Pictures.Exists(old => old.Id == p.Id) && !fwData.Pictures.Exists(other => other.Id == p.Id))) fwData.Pictures.Add(picture);
        foreach (var example in lite.ExampleSentences.Where(e => !before.ExampleSentences.Exists(old => old.Id == e.Id) && !fwData.ExampleSentences.Exists(other => other.Id == e.Id)))
        {
            var added = example.Copy();
            added.DeletedAt = null;
            fwData.ExampleSentences.Add(added);
        }
        fwData.Pictures = InOrder(before.Pictures, lite.Pictures, fwData.Pictures, picture => picture.Id);
        fwData.ExampleSentences = InOrder(before.ExampleSentences, lite.ExampleSentences, fwData.ExampleSentences, example => example.Id);
    }

    /// <summary>In the order of FW Lite, unless FieldWorks changed it. What only the other one has is before the same one as there</summary>
    private static List<T> InOrder<T>(List<T> before, List<T> lite, List<T> fwData, Func<T, Guid> id)
    {
        var liteIds = lite.ConvertAll(item => id(item));
        var beforeIds = before.ConvertAll(item => id(item));
        // What FW Lite added is at the end
        var ids = fwData.ConvertAll(item => id(item)).FindAll(item => beforeIds.Contains(item) || !liteIds.Contains(item));
        var (first, second) = beforeIds.Where(ids.Contains).SequenceEqual(ids.Where(beforeIds.Contains)) ? (liteIds, ids) : (ids, liteIds);
        var all = fwData.ConvertAll(item => id(item));
        var order = first.FindAll(all.Contains);
        for (var i = second.Count - 1; i >= 0; i--)
        {
            if (!all.Contains(second[i]) || order.Contains(second[i])) continue;
            var next = second.Skip(i + 1).Select(other => order.IndexOf(other)).FirstOrDefault(index => index >= 0, order.Count);
            order.Insert(next, second[i]);
        }
        return [.. fwData.OrderBy(item => order.IndexOf(id(item)))];
    }

    private static void TakeLiteChangesAlong(ExampleSentence before, ExampleSentence lite, ExampleSentence fwData, IReadOnlySet<Guid> singleTextFields)
    {
        Apply(ExampleSentenceSync.DiffToUpdate(before, lite), ExampleSentenceSync.DiffToUpdate(before, fwData), fwData);
        fwData.CustomFields = WithLiteTexts(before.CustomFields, lite.CustomFields, fwData.CustomFields, singleTextFields);
        TakeItemsAlong(before.Translations, lite.Translations, fwData.Translations, translation => translation.Id, ExampleSentenceSync.DiffToUpdate);
    }

    private static void Apply<T>(UpdateObjectInput<T>? liteChanges, UpdateObjectInput<T>? fwDataChanges, T target) where T : class
    {
        if (liteChanges is null) return;
        var changedInFwData = fwDataChanges?.Patch.Operations.Select(o => o.Path).ToHashSet() ?? [];
        liteChanges.Patch.Operations.RemoveAll(o => changedInFwData.Contains(o.Path));
        liteChanges.Patch.ApplyTo(target);
    }

    /// <summary>What FW Lite added, removed and changed. An item that FieldWorks deleted stays deleted</summary>
    private static void TakeItemsAlong<T>(IList<T> before, IList<T> lite, IList<T> fwData, Func<T, Guid> id, Func<T, T, UpdateObjectInput<T>?>? diff = null) where T : class
    {
        foreach (var removed in before.Where(item => lite.All(other => id(other) != id(item))))
        {
            if (fwData.FirstOrDefault(item => id(item) == id(removed)) is { } inFwData) fwData.Remove(inFwData);
        }
        foreach (var item in lite)
        {
            var itemBefore = before.FirstOrDefault(other => id(other) == id(item));
            var inFwData = fwData.FirstOrDefault(other => id(other) == id(item));
            if (itemBefore is null && inFwData is null) fwData.Add(item);
            else if (diff is not null && itemBefore is not null && inFwData is not null) Apply(diff(itemBefore, item), diff(itemBefore, inFwData), inFwData);
        }
    }

    private static CustomFieldValues? WithLiteTexts(CustomFieldValues? before, CustomFieldValues? lite, CustomFieldValues? fwData, IReadOnlySet<Guid> singleTextFields)
    {
        var changedInFwData = CustomFieldValues.Diff(before, fwData);
        var changes = Array.FindAll(CustomFieldValues.Diff(before, lite), text => !Array.Exists(changedInFwData, other => IsSameText(text, other)));
        if (fwData is null || changes.Length == 0) return fwData;
        foreach (var (fieldId, ws, text) in changes)
        {
            var texts = fwData.Texts.GetValueOrDefault(fieldId) ?? (fwData.Texts[fieldId] = new());
            if (text is null) texts.Remove(ws);
            else texts[ws] = text.Copy();
            if (texts.Count == 0) fwData.Texts.Remove(fieldId);
        }
        return fwData;

        // In a field with a single text, one in another writing system replaces it. Clearing it clears only the one that was there
        bool IsSameText(CustomFieldText text, CustomFieldText inFwData) => text.FieldId == inFwData.FieldId
            && (text.Ws == inFwData.Ws || (inFwData.Text is not null && singleTextFields.Contains(text.FieldId)));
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
