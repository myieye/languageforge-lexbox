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
    public static async Task<int> Sync(ReversalEntry[] after, IReadOnlySet<Guid> unreadIds, IMiniLcmApi api)
    {
        var before = await api.GetReversalEntries().ToDictionaryAsync(e => e.Id);
        PickOrders(before, after);

        var created = after.Where(e => !before.ContainsKey(e.Id)).ToArray();
        if (created.Length > 0)
        {
            await api.CreateReversalEntries(created);
            // An entry that came back can be a parent again
            before = await api.GetReversalEntries().ToDictionaryAsync(e => e.Id);
        }
        var changes = created.Length;

        // Parents first: when an entry and its subentry swap places, the other way round would make a loop
        foreach (var entry in after)
        {
            if (!before.Remove(entry.Id, out var current) || !HasChanges(current, entry)) continue;
            await api.UpdateReversalEntry(current, entry);
            changes++;
        }

        // Deletes last, because by now a subentry that moved away has its new parent
        var deleted = before.Keys.Except(unreadIds).ToHashSet();
        // A subentry that can't be read has left this parent, or it would be deleted too. The loop check would go on counting its old link
        foreach (var subentry in before.Values.Where(e => !deleted.Contains(e.Id) && e.ParentId is { } parentId && deleted.Contains(parentId)).ToArray())
        {
            await api.UpdateReversalEntry(subentry, subentry with { ParentId = null });
            changes++;
        }

        foreach (var id in deleted)
        {
            await api.DeleteReversalEntry(id);
            changes++;
        }

        return changes;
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
