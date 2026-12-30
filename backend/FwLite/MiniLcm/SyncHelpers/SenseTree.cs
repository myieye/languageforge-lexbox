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
            // moved here or restored: back under its parent if that comes first
            else if (parentId is { } id && !(indexes.TryGetValue(id, out var parentIndex) && parentIndex < index)) parentId = null;

            if (parentId is not null) parents[senseId] = parentId.Value;
        }
        return parents;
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
}
