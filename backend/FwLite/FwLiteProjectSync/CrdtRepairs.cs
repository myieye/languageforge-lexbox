using FwDataMiniLcmBridge.Api;
using LcmCrdt;
using MiniLcm;
using MiniLcm.Models;
using MiniLcm.SyncHelpers;

namespace FwLiteProjectSync;

public static class CrdtRepairs
{
#pragma warning disable CS0618 // Type or member is obsolete
    /// <summary>
    /// Gives translations that were synced without an ID the ID of their fwdata translation, in the snapshot and in the crdt.
    /// It only assigns IDs. A translation it can't match is replaced with fwdata's by the sync, or kept beside it if the crdt edited it.
    /// </summary>
    public static async Task<int> SyncMissingTranslationIds(Entry[] snapshotEntries, FwDataMiniLcmApi fwDataApi, CrdtMiniLcmApi crdtApi)
    {
        using var activity = FwLiteProjectSyncActivitySource.Value.StartActivity();
        // This should only need to be run once per project.
        var syncedIdCount = 0;
        var snapshotExamples = snapshotEntries.SelectMany(e => e.Senses).SelectMany(s => s.ExampleSentences)
            .Where(e => e.Translations.Any(t => t.Id == Guid.Empty || Translation.IsMissingTranslationId(t.Id)))
            .ToArray();
        if (snapshotExamples.Length > 0)
        {
            // looked up by ID alone, because the example or its sense may have moved on either side
            var fwDataExamples = await GetExamplesById(fwDataApi);
            var crdtExamples = await GetExamplesById(crdtApi);
            var firstTranslationIds = new Dictionary<Guid, Guid>();
            var laterTranslations = new List<(ExampleSentence Example, Translation Translation)>();
            foreach (var snapshotExample in snapshotExamples)
            {
                // Match the crdt API translation ID behaviour
                // Change objects need to handle the Default ID rather than the MissingTranslationId,
                // because the API returns the Default ID and thus needs to anticipate it being passed back in.
                // The API returns an empty ID as it is.
                var first = snapshotExample.Translations[0];
                if (Translation.IsMissingTranslationId(first.Id)) first.Id = snapshotExample.DefaultFirstTranslationId;

                // if the example was deleted on either side, its translations are deleted along with it
                if (!fwDataExamples.TryGetValue(snapshotExample.Id, out var fwDataExample)
                    || !crdtExamples.TryGetValue(snapshotExample.Id, out var crdtExample)) continue;

                foreach (var (snapshotTranslation, crdtTranslation, id) in MatchMissingIds(snapshotExample, crdtExample, fwDataExample))
                {
                    snapshotTranslation.Id = id;
                    // Without a crdt translation, the deletion will sync to the fwdata translation.
                    // An older sync that stopped halfway may have left one with the ID already.
                    if (crdtTranslation is null || crdtExample.Translations.Any(t => t.Id == id)) continue;
                    syncedIdCount++;
                    if (crdtTranslation == crdtExample.Translations[0]) firstTranslationIds.Add(crdtExample.Id, id);
                    else laterTranslations.Add((crdtExample, new Translation { Id = id, Text = crdtTranslation.Text }));
                }
            }

            if (firstTranslationIds.Count > 0) await crdtApi.SetFirstTranslationIds(firstTranslationIds);
            // There is no change for setting the ID of a later translation. Add before removing, so stopping halfway loses nothing.
            // The crdt only looks at the example ID.
            foreach (var (example, translation) in laterTranslations)
                await crdtApi.AddTranslation(Guid.Empty, example.SenseId, example.Id, translation);
            foreach (var example in laterTranslations.Select(t => t.Example).Distinct())
                await crdtApi.RemoveTranslation(Guid.Empty, example.SenseId, example.Id, Guid.Empty);
        }

        activity?.AddTag("Sync.CrdtRepairs.SyncedTranslationIds", syncedIdCount);
        return syncedIdCount;
    }

    private static List<(Translation Snapshot, Translation? Crdt, Guid Id)> MatchMissingIds(ExampleSentence snapshotExample, ExampleSentence crdtExample, ExampleSentence fwDataExample)
    {
        // fwdata may have the Default ID: a new translation with it gets created there as it is
        bool IsMissing(Translation t) => t.Id == Guid.Empty
            || (t.Id == snapshotExample.DefaultFirstTranslationId && fwDataExample.Translations.All(f => f.Id != t.Id));
        // translations that share the empty ID can only be deleted together and are never reordered, so these line up
        var crdtMissing = crdtExample.Translations.Where(IsMissing).ToArray();
        var unmatched = snapshotExample.Translations.Where(IsMissing)
            .Select((s, i) => (Snapshot: s, Crdt: crdtMissing.ElementAtOrDefault(i))).ToList();
        var candidates = fwDataExample.Translations.Where(f => snapshotExample.Translations.All(s => s.Id != f.Id)).ToList();
        var matches = new List<(Translation, Translation?, Guid)>();

        // fwdata has no record of which translation it was, but the texts were the same at the last sync
        foreach (var pair in unmatched.ToArray())
        {
            var fwData = candidates.Find(f => ExampleSentenceSync.HaveSameText(pair.Snapshot, f));
            if (fwData is null) continue;
            matches.Add((pair.Snapshot, pair.Crdt, fwData.Id));
            candidates.Remove(fwData);
            unmatched.Remove(pair);
        }

        // The others were edited in fwdata, or deleted and maybe replaced. We don't guess, because a wrong guess writes a crdt edit
        // onto another translation. If the crdt edited one too, it gets an ID of its own, so the sync keeps it beside those in fwdata.
        // One the crdt didn't edit needs nothing: the sync replaces it with what fwdata has.
        // Without any candidates it was deleted in fwdata, and that wins as usual.
        if (candidates.Count == 0) return matches;
        foreach (var (snapshotTranslation, crdtTranslation) in unmatched)
        {
            if (crdtTranslation is null || ExampleSentenceSync.HaveSameText(snapshotTranslation, crdtTranslation)) continue;
            snapshotExample.Translations.Remove(snapshotTranslation);
            matches.Add((snapshotTranslation, crdtTranslation, Guid.NewGuid()));
        }
        return matches;
    }

    private static async Task<Dictionary<Guid, ExampleSentence>> GetExamplesById(IMiniLcmReadApi api)
    {
        var examples = new Dictionary<Guid, ExampleSentence>();
        await foreach (var entry in api.GetAllEntries())
        {
            foreach (var example in entry.Senses.SelectMany(s => s.ExampleSentences)) examples.TryAdd(example.Id, example);
        }
        return examples;
    }
#pragma warning restore CS0618 // Type or member is obsolete
}
