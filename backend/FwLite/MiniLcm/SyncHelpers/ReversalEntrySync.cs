using MiniLcm.Models;

namespace MiniLcm.SyncHelpers;

/// <summary>
/// FieldWorks owns the reversal entries: this makes those of a CRDT project equal to them, whatever the last sync's snapshot says.
/// So the first sync of an old project and a sync that stopped halfway need nothing special.
/// </summary>
public static class ReversalEntrySync
{
    /// <param name="after">Parents before their subentries, and the subentries of one parent in order</param>
    /// <param name="unreadIds">Entries that FieldWorks has but that couldn't be read. They stay as they are</param>
    /// <param name="readBefore">Instead of what the API returns, which has no links to deleted senses</param>
    public static async Task<int> Sync(ReversalEntry[] after, IReadOnlySet<Guid> unreadIds, IMiniLcmApi api, Func<IAsyncEnumerable<ReversalEntry>>? readBefore = null)
    {
        readBefore ??= () => api.GetReversalEntries();
        var before = await readBefore().ToDictionaryAsync(e => e.Id);
        PickOrders(before, after);

        var created = after.Where(e => !before.ContainsKey(e.Id)).ToArray();
        if (created.Length > 0)
        {
            await api.CreateReversalEntries(created);
            // An entry that came back can be a parent again
            before = await readBefore().ToDictionaryAsync(e => e.Id);
        }

        // An index can be read whole or not at all, so an entry that can't be read has left a parent that can, or that is deleted.
        // Once that parent has another index, its old link would be hidden, but the loop check would go on counting it
        var detached = before.Values
            .Where(e => unreadIds.Contains(e.Id) && e.ParentId is { } parentId && !unreadIds.Contains(parentId))
            .Select(e => (e, e with { ParentId = null }));
        // Parents first: when an entry and its subentry swap places, the other way round would make a loop
        var updated = after
            .Where(e => before.TryGetValue(e.Id, out var current) && HasChanges(current, e))
            .Select(e => (before[e.Id], e));
        (ReversalEntry, ReversalEntry)[] updates = [.. detached, .. updated];
        if (updates.Length > 0) await api.UpdateReversalEntries(updates);

        // Deletes last, because by now a subentry that moved away has its new parent
        var deleted = before.Keys.Except(unreadIds).Except(after.Select(e => e.Id)).ToArray();
        if (deleted.Length > 0) await api.DeleteReversalEntries(deleted);

        return created.Length + updates.Length + deleted.Length;
    }

    private static bool HasChanges(ReversalEntry before, ReversalEntry after)
    {
        return before.WritingSystem != after.WritingSystem
            || before.ParentId != after.ParentId
            || before.Order != after.Order
            || before.PartOfSpeechId != after.PartOfSpeechId
            || MultiStringDiff.GetMultiStringDiff<ReversalEntry>(nameof(ReversalEntry.Form), before.Form, after.Form).Any()
            || !before.SenseIds.SequenceEqual(after.SenseIds);
    }

    /// <summary>
    /// FieldWorks numbers the subentries of a parent from 1. This keeps the numbers they have already,
    /// so that inserting one changes no other. Between top-level entries there is no order to keep.
    /// </summary>
    private static void PickOrders(Dictionary<Guid, ReversalEntry> before, ReversalEntry[] after)
    {
        foreach (var topLevel in after.Where(e => e.ParentId is null))
        {
            topLevel.Order = before.GetValueOrDefault(topLevel.Id)?.Order ?? 0;
        }

        foreach (var siblings in after.Where(e => e.ParentId is not null).GroupBy(e => e.ParentId))
        {
            var known = siblings.Select(e => before.GetValueOrDefault(e.Id) is { } b && b.ParentId == e.ParentId ? b.Order : (double?)null).ToArray();
            var last = 0d;
            foreach (var (i, entry) in siblings.Index())
            {
                if (known[i] is { } order && order > last)
                {
                    entry.Order = order;
                }
                else
                {
                    var next = known.Skip(i + 1).FirstOrDefault(o => o > last) ?? last + 2;
                    var middle = (last + next) / 2;
                    // no number is left between two that are too close, so the ones after it get new ones too
                    entry.Order = middle > last && middle < next ? middle : last + 1;
                }
                last = entry.Order;
            }
        }
    }
}
