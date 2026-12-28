using LcmCrdt.Utils;
using SIL.Harmony.Changes;
using SIL.Harmony.Core;

namespace LcmCrdt.Changes.Dynamic;

/// <summary>
/// Entries with the same headword in the default vernacular writing system, and morph types of the same order: "lead" the stem and
/// "lead" the root are homographs, "-er" the suffix and "er" the stem aren't. As LibLCM's HomographFormKey and HomographMorphOrder.
/// </summary>
/// <param name="Key">also has the writing system</param>
public sealed record HomographGroup(string Key, int MorphTypeOrder)
{
    /// <summary>Null without a headword: these are never homographs</summary>
    /// <param name="writingSystem">the default vernacular one</param>
    public static HomographGroup? Of(Entry entry, WritingSystemId writingSystem, IReadOnlyDictionary<MorphTypeKind, int> morphTypeOrders) =>
        Headword(entry, writingSystem) is { } headword ? new(LookupKey(writingSystem, headword), OrderOf(entry, morphTypeOrders)) : null;

    /// <inheritdoc cref="Of(Entry, WritingSystemId, IReadOnlyDictionary{MorphTypeKind, int})"/>
    internal static async ValueTask<HomographGroup?> Of(Entry entry, IChangeContext context)
    {
        // in the order of WritingSystemsOrdered
        var writingSystem = await context.GetObjectsOfType<WritingSystem>().Where(ws => ws.Type == WritingSystemType.Vernacular)
            .OrderBy(ws => ws.Order).ThenBy(ws => ws.Id).FirstOrDefaultAsync();
        return writingSystem is null ? null : Of(entry, writingSystem.WsId, await GetMorphTypeOrders(context));
    }

    /// <summary>The living ones, in the order of their numbers</summary>
    internal async ValueTask<Entry[]> GetOthers(Guid entryId, IChangeContext context)
    {
        var entries = await context.GetObjectsWithKey(Key).OfType<Entry>().Where(e => e.Id != entryId).ToArrayAsync();
        if (entries.Length == 0) return entries;
        var orders = await GetMorphTypeOrders(context);
        return [.. entries.Where(e => OrderOf(e, orders) == MorphTypeOrder).OrderBy(e => e.HomographNumber).ThenBy(e => e.Id)];
    }

    private static async ValueTask<IReadOnlyDictionary<MorphTypeKind, int>> GetMorphTypeOrders(IChangeContext context)
    {
        Dictionary<MorphTypeKind, int> orders = [];
        await foreach (var morphType in context.GetObjectsOfType<MorphType>()) orders.TryAdd(morphType.Kind, morphType.SecondaryOrder);
        return orders;
    }

    private static int OrderOf(Entry entry, IReadOnlyDictionary<MorphTypeKind, int> orders) =>
        orders.GetValueOrDefault(entry.MorphType, orders.GetValueOrDefault(MorphTypeKind.Stem));

    /// <summary>What an entry can be found by, one for each writing system: which of them counts isn't known here</summary>
    internal static IEnumerable<string> LookupKeys(Entry entry) =>
        from ws in entry.CitationForm.Values.Keys.Union(entry.LexemeForm.Values.Keys)
        where !ws.IsAudio
        let headword = Headword(entry, ws)
        where headword is not null
        select LookupKey(ws, headword);

    private static string LookupKey(WritingSystemId ws, string headword) => $"headword/{ws.Code}/{headword}";

    /// <summary>Not trimmed and without affix marks, as in LibLCM</summary>
    private static string? Headword(Entry entry, WritingSystemId ws) =>
        entry.CitationForm.Values.TryGetValue(ws, out var citation) && !string.IsNullOrEmpty(citation) ? citation
        : entry.LexemeForm.Values.TryGetValue(ws, out var lexeme) && !string.IsNullOrEmpty(lexeme) ? lexeme
        : null;

    /// <summary>Cheap, for the many edits that change nothing about homographs</summary>
    internal static bool HasSameForms(Entry a, Entry b) => a.MorphType == b.MorphType && LookupKeys(a).ToHashSet().SetEquals(LookupKeys(b));

    internal static int FirstFree(ISet<int> taken) => Enumerable.Range(1, taken.Count + 1).First(n => !taken.Contains(n));

    /// <summary>1, 2, 3 and so on, or 0 for an entry that is alone</summary>
    internal static void EmitInOrder(IReadOnlyList<Entry> entries, IChangeContext context)
    {
        for (var i = 0; i < entries.Count; i++)
        {
            var number = entries.Count == 1 ? 0 : i + 1;
            if (entries[i].HomographNumber != number) context.Emit(new SetHomographNumberChange(entries[i].Id, number));
        }
    }
}
