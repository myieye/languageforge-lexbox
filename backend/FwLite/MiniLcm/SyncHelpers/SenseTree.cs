using MiniLcm.Models;

namespace MiniLcm.SyncHelpers;

/// <summary>
/// FieldWorks has a tree of senses and owns it. FW Lite has a flat list, where a sense's subsenses should directly follow it.
/// They don't always: FieldWorks can change the tree while FW Lite moves senses, and an older app moves a sense without its subsenses.
/// </summary>
public class SenseTree(IEnumerable<Entry> fieldWorksEntries)
{
    private readonly Dictionary<Guid, (Guid EntryId, Guid? ParentId)> _fieldWorksSenses = fieldWorksEntries
        .SelectMany(e => e.Senses.Select(s => (s.Id, EntryId: e.Id, s.ParentSenseId)))
        .ToDictionary(s => s.Id, s => (s.EntryId, s.ParentSenseId));

    /// <summary>The nearest order that fits the tree: senses with the same parent keep their order, and each takes its subsenses along.</summary>
    public List<Sense> Arrange(Entry entry)
    {
        var parents = Parents(entry);
        if (parents.Count == 0) return entry.Senses;
        var children = entry.Senses.ToLookup(s => parents.TryGetValue(s.Id, out var parentId) ? parentId : (Guid?)null);
        List<Sense> arranged = [];
        AddChildren(null);
        return arranged;

        void AddChildren(Guid? parentId)
        {
            foreach (var sense in children[parentId])
            {
                arranged.Add(sense);
                AddChildren(sense.Id);
            }
        }
    }

    public HashSet<Guid> Subsenses(Entry entry) => [.. Parents(entry).Keys];

    /// <summary>The parents of the entry's subsenses in FieldWorks, once it has FW Lite's changes. A new sense has none.</summary>
    private Dictionary<Guid, Guid> Parents(Entry entry)
    {
        var parents = new Dictionary<Guid, Guid>();
        var indexes = entry.Senses.Select((sense, i) => (sense.Id, i)).ToDictionary(s => s.Id, s => s.i);
        foreach (var (senseId, index) in indexes)
        {
            var isKnown = _fieldWorksSenses.TryGetValue(senseId, out var known);
            var parentId = isKnown ? known.ParentId : entry.Senses[index].ParentSenseId;
            if (isKnown && known.EntryId == entry.Id)
            {
                // the subsenses of a sense that was deleted or moved to another entry go to its parent
                while (parentId is { } id && !indexes.ContainsKey(id)) parentId = _fieldWorksSenses[id].ParentId;
            }
            // moved here or restored: back under its parent if that is in the entry already or comes first
            else if (parentId is { } id && !IsHere(id) && !(indexes.TryGetValue(id, out var parentIndex) && parentIndex < index)) parentId = null;

            if (parentId is not null) parents[senseId] = parentId.Value;
        }
        return parents;

        bool IsHere(Guid id) => indexes.ContainsKey(id) && _fieldWorksSenses.TryGetValue(id, out var known) && known.EntryId == entry.Id;
    }

    /// <summary>Senses that aren't in their FieldWorks entry any more</summary>
    public IEnumerable<Guid> LeavingSenses(IEnumerable<Entry> entries)
    {
        var entryIds = entries.SelectMany(e => e.Senses.Select(s => (s.Id, EntryId: e.Id))).ToDictionary(s => s.Id, s => s.EntryId);
        return _fieldWorksSenses.Where(s => !entryIds.TryGetValue(s.Key, out var entryId) || entryId != s.Value.EntryId).Select(s => s.Key);
    }

    /// <summary>The stored parents of senses that FieldWorks doesn't have: they were deleted there and then restored in FW Lite</summary>
    public Dictionary<Guid, Guid> RestoredSubsenses(IEnumerable<Entry> entries) => entries
        .SelectMany(e => e.Senses)
        .Where(s => s.ParentSenseId is not null && !_fieldWorksSenses.ContainsKey(s.Id))
        .ToDictionary(s => s.Id, s => s.ParentSenseId!.Value);

    /// <summary>
    /// What FieldWorks moved. Only senses with the same parent are compared: a flat list doesn't tell whether a, b, c became a(c), b by a move of c or of b,
    /// and a move of b would undo one that FW Lite made. What got another parent is placed there like a new sense, and what is under it isn't moved.
    /// </summary>
    /// <param name="after">in the order of FieldWorks' tree</param>
    /// <param name="isStillThere">Whether FW Lite still has the sense in this entry. If not, its subsenses can't follow it, so they are moved too.</param>
    /// <returns>null when there are no subsenses</returns>
    internal static async Task<KnownPlaces<Sense>?> FindPlaces(IList<Sense> before, IList<Sense> after, bool knowsParentsBefore, Func<Guid, Task<bool>> isStillThere)
    {
        if (before.Concat(after).All(s => s.ParentSenseId is null)) return null;
        var synced = before.Index().DistinctBy(s => s.Item.Id).ToDictionary(s => s.Item.Id, s => (s.Index, s.Item.ParentSenseId));
        var parents = after.ToDictionary(s => s.Id, s => s.ParentSenseId);
        var withSameParent = after.Where(HasSameParent).ToArray();
        // with what is under them, so that as few as possible are moved
        var sizes = after.ToDictionary(s => s.Id, _ => 1);
        foreach (var sense in withSameParent.Reverse())
            if (sense.ParentSenseId is { } parentId && sizes.ContainsKey(parentId)) sizes[parentId] += sizes[sense.Id];

        HashSet<Guid> stays = [];
        foreach (var siblings in withSameParent.GroupBy(s => s.ParentSenseId).Select(g => g.ToArray()))
        {
            stays.UnionWith(DiffCollection.LongestChain(siblings.Length, i => sizes[siblings[i].Id], (i, j) => IndexBefore(siblings[i].Id) < IndexBefore(siblings[j].Id))
                .Select(i => siblings[i].Id));
        }

        foreach (var subsenses in after.Where(s => stays.Contains(s.Id)).GroupBy(s => s.ParentSenseId).ToArray())
            if (subsenses.Key is { } parentId && parents.ContainsKey(parentId) && !stays.Contains(parentId) && !await isStillThere(parentId)) stays.ExceptWith(subsenses.Select(s => s.Id));

        // When a sense is moved, the subsenses that stay under it are still at its old place, so they are a group of their own
        var withSubsensesThatStay = after.Where(s => stays.Contains(s.Id)).Select(s => s.ParentSenseId).ToHashSet();
        var groups = new Dictionary<Guid, Guid?>();
        foreach (var sense in after)
        {
            groups[sense.Id] = sense.ParentSenseId is not { } parentId || !groups.TryGetValue(parentId, out var group) ? null
                : !stays.Contains(parentId) && withSubsensesThatStay.Contains(parentId) ? parentId : group;
        }
        return new KnownPlaces<Sense>(s => stays.Contains(s.Id), s => groups[s.Id]);

        int IndexBefore(Guid id) => synced[id].Index;

        bool HasSameParent(Sense sense)
        {
            if (!synced.TryGetValue(sense.Id, out var old)) return false;
            if (old.ParentSenseId == sense.ParentSenseId && (knowsParentsBefore || sense.ParentSenseId is null)) return true;
            // When its parent is unknown, or gone because it was merged, the lists have to tell: is anything between the two that isn't under the new parent?
            if (sense.ParentSenseId is not { } parentId || (knowsParentsBefore && (old.ParentSenseId is not { } oldParentId || parents.ContainsKey(oldParentId)))) return false;
            return synced.TryGetValue(parentId, out var parent) && parent.Index < old.Index
                && before.Skip(parent.Index + 1).Take(old.Index - parent.Index - 1).All(s => !parents.ContainsKey(s.Id) || IsUnder(s.Id, parentId));
        }

        bool IsUnder(Guid id, Guid ancestorId)
        {
            for (var parentId = parents[id]; parentId is { } p; parentId = parents.GetValueOrDefault(p))
                if (p == ancestorId) return true;
            return false;
        }
    }
}
