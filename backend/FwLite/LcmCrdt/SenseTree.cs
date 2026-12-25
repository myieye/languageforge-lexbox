using LcmCrdt.Changes;
using MiniLcm.SyncHelpers;
using SIL.Harmony.Changes;

namespace LcmCrdt;

/// <summary>Experiment only: lets tests switch a rule off to see that they notice.</summary>
internal static class SenseTreeRules
{
    /// <summary>rule 3</summary>
    internal static bool RefuseLoops { get; set; } = true;
    /// <summary>rule 5</summary>
    internal static bool ClearHiddenParents { get; set; } = true;
}

/// <param name="ParentId">as stored: it can point to a deleted sense, or to one in another entry</param>
internal record SenseNode(Guid Id, double Order, Guid? ParentId);

/// <summary>The senses of one entry as a tree. A stored parent that isn't one of them is skipped.</summary>
internal class SenseTree
{
    private readonly Dictionary<Guid, SenseNode> _nodes;
    private readonly ILookup<Guid?, SenseNode> _children;

    public SenseTree(IEnumerable<SenseNode> senses)
    {
        _nodes = senses.ToDictionary(s => s.Id);
        _children = _nodes.Values.OrderBy(s => s.Order).ThenBy(s => s.Id).ToLookup(ParentOf);
    }

    public IReadOnlyDictionary<Guid, SenseNode> Nodes => _nodes;
    public SenseNode[] ChildrenOf(Guid? id) => [.. _children[id]];
    public Guid? ParentOf(SenseNode node) => IsHidden(node) ? null : node.ParentId;
    public Guid? ParentOf(Guid id) => ParentOf(_nodes[id]);
    /// <summary>It has a parent, but that is deleted or in another entry.</summary>
    public bool IsHidden(SenseNode node) => node.ParentId is { } parentId && !_nodes.ContainsKey(parentId);

    public Guid RootOf(Guid id)
    {
        while (ParentOf(id) is { } parentId) id = parentId;
        return id;
    }

    /// <summary>The sense and everything below it, in reading order.</summary>
    public IEnumerable<SenseNode> Subtree(Guid id) => _children[id].SelectMany(c => Subtree(c.Id)).Prepend(_nodes[id]);

    public List<SenseNode> ReadingOrder() => [.. _children[null].SelectMany(s => Subtree(s.Id))];

    /// <summary>Sorts the senses of an entry in reading order and leaves only the parents that count.</summary>
    public static void Apply(List<Sense> senses)
    {
        if (senses.TrueForAll(s => s.ParentSenseId is null)) return;
        var tree = new SenseTree(senses.Select(s => new SenseNode(s.Id, s.Order, s.ParentSenseId)));
        var position = tree.ReadingOrder().Select((s, i) => (s.Id, i)).ToDictionary(s => s.Id, s => s.i);
        foreach (var sense in senses) sense.ParentSenseId = tree.ParentOf(sense.Id);
        // the fallback is only reachable when tests switch the loop check off
        senses.Sort((a, b) => position.GetValueOrDefault(a.Id, int.MaxValue).CompareTo(position.GetValueOrDefault(b.Id, int.MaxValue)));
    }
}

/// <summary>
/// Everything that writes parents goes through here, so that no hidden parent wakes up or blocks a move later (rule 5),
/// orders follow the tree (rule 6), and a delete or a move to another entry keeps the subsenses (rules 7 and 8).
/// </summary>
internal static class SenseTreeWriter
{
    /// <param name="siblings">neighbors among the new siblings; without any, the sense goes after the last one</param>
    public static List<IChange> Create(SenseTree entry, Sense sense, Guid entryId, BetweenPosition? siblings, Func<Sense, IEnumerable<IChange>> createChanges)
    {
        var parentId = sense.ParentSenseId is { } id && entry.Nodes.ContainsKey(id) ? sense.ParentSenseId : null;
        List<IChange> changes = [.. ClearHiddenParentAbove(entry, parentId)];
        var node = new SenseNode(sense.Id, double.NaN, null);
        var orders = PickOrders(entry, [node], parentId, siblings);
        sense.Order = orders[sense.Id];
        orders.Remove(sense.Id);
        changes.AddRange(createChanges(sense));
        if (parentId is not null) changes.Add(new SetParentChange<Sense>(sense.Id, parentId));
        changes.AddRange(ToChanges(orders));
        return changes;
    }

    /// <summary>Moves a sense with its subsenses, within its entry or to another one.</summary>
    public static List<IChange> Move(SenseTree source, SenseTree target, Guid targetEntryId, Guid senseId, Guid? parentId, BetweenPosition siblings)
    {
        var isOtherEntry = source != target;
        var moving = source.Subtree(senseId).ToList();
        if (parentId is not null && !target.Nodes.ContainsKey(parentId.Value)) parentId = null;
        // somebody put the new parent below this sense in the meantime: the earlier one wins
        if (moving.Any(s => s.Id == parentId)) return [];

        List<IChange> changes = [.. ClearHiddenParentAbove(target, parentId)];
        if (isOtherEntry && SenseTreeRules.ClearHiddenParents)
        {
            var movingIds = moving.Select(s => s.Id).ToHashSet();
            changes.AddRange(target.Nodes.Values
                .Where(s => s.ParentId is { } id && movingIds.Contains(id))
                .Select(s => new SetParentChange<Sense>(s.Id, null)));
        }
        var orders = PickOrders(target, moving, parentId, siblings);
        if (isOtherEntry)
        {
            foreach (var sense in moving)
            {
                changes.Add(new MoveSenseToEntryChange(sense.Id, targetEntryId, orders.Remove(sense.Id, out var order) ? order : sense.Order));
            }
        }
        if (source.Nodes[senseId].ParentId != parentId) changes.Add(new SetParentChange<Sense>(senseId, parentId));
        changes.AddRange(ToChanges(orders));
        return changes;
    }

    public static List<IChange> Delete(SenseTree entry, Guid senseId)
    {
        var parentId = entry.ParentOf(senseId);
        var children = entry.ChildrenOf(senseId);
        if (children.Length == 0) return [new DeleteChange<Sense>(senseId)];
        return
        [
            .. ClearHiddenParentAbove(entry, parentId),
            .. children.Select(c => new SetParentChange<Sense>(c.Id, parentId)),
            new DeleteChange<Sense>(senseId),
            // the subsenses take its place: that only shows if the orders follow the tree
            .. ToChanges(Renumber([.. entry.ReadingOrder().Where(s => s.Id != senseId)], onlyIfNeeded: true)),
        ];
    }

    /// <summary>Brings the orders in line with the tree, for apps that only know the flat list.</summary>
    public static IEnumerable<IChange> TidyOrders(SenseTree entry) => ToChanges(Renumber(entry.ReadingOrder(), onlyIfNeeded: true));

    // only the top sense of the branch can have a hidden parent, all the others have one that counts
    private static IEnumerable<IChange> ClearHiddenParentAbove(SenseTree entry, Guid? parentId)
    {
        if (parentId is null || !SenseTreeRules.ClearHiddenParents) yield break;
        var root = entry.RootOf(parentId.Value);
        if (entry.IsHidden(entry.Nodes[root])) yield return new SetParentChange<Sense>(root, null);
    }

    private static IEnumerable<IChange> ToChanges(Dictionary<Guid, double> orders) =>
        orders.Select(o => new Changes.SetOrderChange<Sense>(o.Key, o.Value));

    /// <returns>the orders that have to change</returns>
    private static Dictionary<Guid, double> PickOrders(SenseTree entry, List<SenseNode> moving, Guid? parentId, BetweenPosition? siblings)
    {
        var movingIds = moving.Select(s => s.Id).ToHashSet();
        var others = entry.ReadingOrder().Where(s => !movingIds.Contains(s.Id)).ToList();
        var index = FindIndex();
        var all = others.ToList();
        all.InsertRange(index, moving);
        // also an entry that is in line already, with the sense in place: nothing to do
        if (IsInLine(all)) return [];
        if (!IsInLine(others)) return Renumber(all);

        double? before = index == 0 ? null : others[index - 1].Order;
        double? after = index == others.Count ? null : others[index].Order;
        for (var i = 0; i < moving.Count; i++)
        {
            all[index + i] = moving[i] with
            {
                Order = (before, after) switch
                {
                    (null, null) => i + 1,
                    (_, null) => before.Value + i + 1,
                    (null, _) => after.Value - moving.Count + i,
                    _ => before.Value + (after.Value - before.Value) * (i + 1) / (moving.Count + 1),
                }
            };
        }
        // no room left between the neighbors
        if (!IsInLine(all)) return Renumber(all);
        return all.GetRange(index, moving.Count).ToDictionary(s => s.Id, s => s.Order);

        int FindIndex()
        {
            if (FindSibling(siblings?.Previous) is { } previous) return EndOf(previous);
            if (FindSibling(siblings?.Next) is { } next) return others.FindIndex(s => s.Id == next);
            return parentId is null ? others.Count : EndOf(parentId.Value);
        }

        // someone may have put the neighbor below another sense: then its ancestor among the siblings is the neighbor
        Guid? FindSibling(Guid? id)
        {
            while (id is not null && entry.Nodes.ContainsKey(id.Value) && !movingIds.Contains(id.Value))
            {
                var parent = entry.ParentOf(id.Value);
                if (parent == parentId) return id;
                id = parent;
            }
            return null;
        }

        int EndOf(Guid id)
        {
            var subtree = entry.Subtree(id).Select(s => s.Id).ToHashSet();
            return others.FindLastIndex(s => subtree.Contains(s.Id)) + 1;
        }
    }

    private static bool IsInLine(List<SenseNode> senses)
    {
        for (var i = 0; i < senses.Count; i++)
        {
            if (!double.IsFinite(senses[i].Order) || (i > 0 && senses[i - 1].Order >= senses[i].Order)) return false;
        }
        return true;
    }

    private static Dictionary<Guid, double> Renumber(List<SenseNode> senses, bool onlyIfNeeded = false)
    {
        if (onlyIfNeeded && IsInLine(senses)) return [];
        return senses.Select((s, i) => (s.Id, s.Order, New: i + 1d))
            .Where(s => s.Order != s.New)
            .ToDictionary(s => s.Id, s => s.New);
    }
}
