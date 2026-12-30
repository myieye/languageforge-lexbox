using LcmCrdt.Utils;
using SIL.Harmony.Changes;
using SIL.Harmony.Core;

namespace LcmCrdt.Changes.Dynamic;

/// <summary>
/// Entries with the same headword in the default vernacular writing system, and morph types of the same order: "lead" the stem and
/// "lead" the root are homographs, "-er" the suffix and "er" the stem aren't. As LibLCM's HomographFormKey and HomographMorphOrder.
/// </summary>
public sealed record HomographGroup(string Headword, int MorphTypeOrder)
{
    /// <summary>Null without a headword: these are never homographs</summary>
    /// <param name="writingSystem">the default vernacular one</param>
    public static HomographGroup? Of(Entry entry, WritingSystemId writingSystem, IReadOnlyDictionary<MorphTypeKind, int> morphTypeOrders) =>
        HeadwordOf(entry, writingSystem) is { } headword ? new(headword, OrderOf(entry, morphTypeOrders)) : null;

    /// <summary>Not trimmed and without affix marks, as in LibLCM</summary>
    private static string? HeadwordOf(Entry entry, WritingSystemId ws) =>
        entry.CitationForm.Values.TryGetValue(ws, out var citation) && !string.IsNullOrEmpty(citation) ? citation
        : entry.LexemeForm.Values.TryGetValue(ws, out var lexeme) && !string.IsNullOrEmpty(lexeme) ? lexeme
        : null;

    private static int OrderOf(Entry entry, IReadOnlyDictionary<MorphTypeKind, int> orders) =>
        orders.GetValueOrDefault(entry.MorphType, orders.GetValueOrDefault(MorphTypeKind.Stem));

    /// <summary>What an entry can be found by, one for each writing system: an entry doesn't know which is the default one</summary>
    internal static IEnumerable<string> LookupKeys(Entry entry) =>
        from ws in entry.CitationForm.Values.Keys.Union(entry.LexemeForm.Values.Keys)
        where !ws.IsAudio
        let headword = HeadwordOf(entry, ws)
        where headword is not null
        select LookupKey(ws, headword);

    /// <summary>The ids of those that can have a homograph among the others. Some may not, because of another morph type or default writing system</summary>
    internal static HashSet<Guid> WithHomographs(IReadOnlyCollection<Entry> entries)
    {
        var shared = entries.SelectMany(LookupKeys).CountBy(key => key).Where(k => k.Value > 1).Select(k => k.Key).ToHashSet();
        return [.. entries.Where(e => LookupKeys(e).Any(shared.Contains)).Select(e => e.Id)];
    }

    private static string LookupKey(WritingSystemId ws, string headword) => $"headword/{ws.Code}/{headword}";

    /// <summary>Cheap, for the many edits that change nothing about homographs</summary>
    internal static bool HasSameForms(Entry a, Entry b) => a.MorphType == b.MorphType && LookupKeys(a).ToHashSet().SetEquals(LookupKeys(b));

    private static async ValueTask<string?> GetLookupKey(Entry entry, IChangeContext context)
    {
        // in the order of WritingSystemsOrdered
        var writingSystem = await context.GetObjectsOfType<WritingSystem>().Where(ws => ws.Type == WritingSystemType.Vernacular)
            .OrderBy(ws => ws.Order).ThenBy(ws => ws.Id).FirstOrDefaultAsync();
        return writingSystem is not null && HeadwordOf(entry, writingSystem.WsId) is { } headword ? LookupKey(writingSystem.WsId, headword) : null;
    }

    private static async ValueTask<Dictionary<MorphTypeKind, int>> GetMorphTypeOrders(IChangeContext context)
    {
        Dictionary<MorphTypeKind, int> orders = [];
        await foreach (var morphType in context.GetObjectsOfType<MorphType>()) orders.TryAdd(morphType.Kind, morphType.SecondaryOrder);
        return orders;
    }

    internal static async ValueTask<bool> IsSame(Entry a, Entry b, IChangeContext context)
    {
        if (await GetLookupKey(a, context) != await GetLookupKey(b, context)) return false;
        if (a.MorphType == b.MorphType) return true;
        var orders = await GetMorphTypeOrders(context);
        return OrderOf(a, orders) == OrderOf(b, orders);
    }

    /// <summary>The living homographs of this entry, without itself, in the order of their numbers</summary>
    internal static async ValueTask<Entry[]> GetOthers(Entry entry, IChangeContext context)
    {
        if (await GetLookupKey(entry, context) is not { } key) return [];
        var others = await context.GetObjectsWithKey(key).OfType<Entry>().Where(e => e.Id != entry.Id).ToArrayAsync();
        // Rarely needed, and every read goes through all snapshots
        if (others.Any(o => o.MorphType != entry.MorphType))
        {
            var orders = await GetMorphTypeOrders(context);
            others = [.. others.Where(o => OrderOf(o, orders) == OrderOf(entry, orders))];
        }
        return [.. others.OrderBy(e => e.HomographNumber)]; // ties stay in the order of their ids
    }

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
