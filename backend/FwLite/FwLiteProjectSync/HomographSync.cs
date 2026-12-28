using FwDataMiniLcmBridge.Api;
using LcmCrdt.Changes.Dynamic;
using MiniLcm;
using MiniLcm.Models;

namespace FwLiteProjectSync;

/// <summary>
/// Both sides number homographs themselves, by the same rules, so the sync of entries leaves the numbers out: one entry's number only means something
/// together with those of the others, and each side may have more or fewer of them. This compares them when the entries are there. Usually nothing is left to do.
/// </summary>
internal static class HomographSync
{
    public static Entry[] WithoutNumbers(IEnumerable<Entry> entries) => [.. entries.Select(e => e with { HomographNumber = 0 })];

    /// <summary>
    /// Brings an order that was chosen in FieldWorks to the CRDT. Those that FieldWorks doesn't have, or has with another headword, keep their places:
    /// a restored entry can be the first one.
    /// Where nothing changed in FieldWorks since the last sync, the CRDT keeps its own order.
    /// </summary>
    /// <param name="crdt">with everything else that FieldWorks changed</param>
    /// <returns>the entries of the CRDT with the new numbers</returns>
    public static async Task<(Entry[] Crdt, int Changes)> ToCrdt(Entry[] snapshot, Entry[] fwData, Entry[] crdt, IMiniLcmApi crdtApi)
    {
        if (await crdtApi.GetWritingSystems() is not { Vernacular: [var defaultWs, ..] }) return (crdt, 0);
        Dictionary<MorphTypeKind, int> morphTypes = [];
        await foreach (var morphType in crdtApi.GetMorphTypes()) morphTypes.TryAdd(morphType.Kind, morphType.SecondaryOrder);
        var synced = snapshot.ToDictionary(e => e.Id);
        var inFwData = fwData.ToLookup(GroupOf);

        Dictionary<Guid, int> numbers = [];
        foreach (var homographs in crdt.GroupBy(GroupOf).Where(g => g.Key is not null))
        {
            var places = homographs.OrderBy(e => e.HomographNumber).Select(e => e.Id).ToArray();
            Entry[] ordered = [.. inFwData[homographs.Key].Where(e => places.Contains(e.Id)).OrderBy(e => e.HomographNumber)];
            if (!ordered.Any(HasChanged)) continue;
            if (ordered.Length == places.Length && ordered.Length == inFwData[homographs.Key].Count())
            {
                // As they are, because FieldWorks can group them by something else, see ToFwData
                foreach (var entry in ordered) numbers[entry.Id] = entry.HomographNumber;
                continue;
            }
            var next = new Queue<Guid>(ordered.Select(e => e.Id));
            var known = next.ToHashSet();
            foreach (var (index, id) in places.Index()) numbers[known.Contains(id) ? next.Dequeue() : id] = places.Length == 1 ? 0 : index + 1;
        }

        var changes = 0;
        for (var i = 0; i < crdt.Length; i++)
        {
            if (!numbers.TryGetValue(crdt[i].Id, out var number) || crdt[i].HomographNumber == number) continue;
            if (changes++ == 0) crdt = [.. crdt];
            crdt[i] = crdt[i] with { HomographNumber = number };
            await SetNumber(crdt[i].Id, number, crdtApi);
        }
        return (crdt, changes);

        HomographGroup? GroupOf(Entry entry) => HomographGroup.Of(entry, defaultWs.WsId, morphTypes);
        bool HasChanged(Entry entry) => !synced.TryGetValue(entry.Id, out var before) || before.HomographNumber != entry.HomographNumber || GroupOf(before) != GroupOf(entry);
    }

    /// <summary>
    /// FieldWorks has the last word: it can number by another writing system than the default one, or by an allomorph, which the CRDT doesn't know.
    /// What it doesn't take goes to the CRDT now, not in the next sync.
    /// </summary>
    public static async Task<(int CrdtChanges, int FwDataChanges)> ToFwData(Entry[] crdt, IMiniLcmApi crdtApi, FwDataMiniLcmApi fwdata)
    {
        var (changes, refused) = fwdata.SetHomographNumbers(crdt);
        foreach (var (entryId, number) in refused) await SetNumber(entryId, number, crdtApi);
        return (refused.Count, changes);
    }

    private static Task SetNumber(Guid entryId, int number, IMiniLcmApi crdtApi) =>
        crdtApi.SubmitUpdateEntry(entryId, new UpdateObjectInput<Entry>().Set(e => e.HomographNumber, number));
}
