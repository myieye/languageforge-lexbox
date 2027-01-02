namespace FwLiteProjectSync.Tests;

/// <summary>Small trees of senses, what two people can change in them, and what is lost when both changes are merged</summary>
public static class TreeEdits
{
    public sealed record Item(char Name, char? Parent, bool IsEdited = false);

    /// <summary>In the order of the flat list, where the subsenses follow their parent</summary>
    public sealed record Tree(List<Item> Items)
    {
        public string Order => string.Concat(Items.Select(i => i.Name));
        public char? ParentOf(char name) => Items.Single(i => i.Name == name).Parent;
        public string Children(char? parent) => string.Concat(Items.Where(i => i.Parent == parent).Select(i => i.Name));
        public bool IsWithin(char? name, char ancestor) => name is { } n && (n == ancestor || IsWithin(ParentOf(n), ancestor));
        public string Group(char name) => string.Concat(Items.Where(i => IsWithin(i.Name, name)).Select(i => i.Name));
        public override string ToString() => Write(Items);
    }

    public enum Kind { Move, Delete, Add, EditText }

    /// <param name="Index">among the other senses with that parent</param>
    /// <param name="Order">the whole list afterwards</param>
    public sealed record Edit(Kind Kind, char Sense, char? Parent, int Index, string Order, string Description)
    {
        public bool IsReorder => Description.StartsWith("reorder", StringComparison.Ordinal);
        public override string ToString() => Description;
    }

    public static IEnumerable<Tree> Trees(int maxCount)
    {
        return Enumerable.Range(2, maxCount - 1).SelectMany(count => Add([], count));

        // the next sense can only be under the previous one or one of its parents, or at the top
        static IEnumerable<Tree> Add(List<Item> items, int count)
        {
            if (items.Count == count) return [new Tree(items)];
            List<char?> possible = [null];
            for (var i = items.LastOrDefault(); i is not null; i = items.Find(p => p.Name == i.Parent)) possible.Add(i.Name);
            return possible.SelectMany(parent => Add([.. items, new Item((char)('a' + items.Count), parent)], count));
        }
    }

    /// <summary>All moves in the tree, and one of every other kind for each sense</summary>
    public static IEnumerable<Edit> InFieldWorks(Tree tree)
    {
        foreach (var name in tree.Order)
        {
            foreach (var parent in tree.Order.Select(p => (char?)p).Prepend(null).Where(p => !tree.IsWithin(p, name)))
            {
                var siblings = tree.Children(parent);
                var others = siblings.Replace($"{name}", "");
                for (var i = 0; i <= others.Length; i++)
                {
                    if (parent == tree.ParentOf(name) && i == siblings.IndexOf(name)) continue;
                    var what = parent == tree.ParentOf(name) ? "reorder" : parent is null ? "move out" : tree.ParentOf(name) is null ? "make subsense" : "move under another";
                    yield return new Edit(Kind.Move, name, parent, i, WithGroupAt(tree, name, parent, i), $"{what} {name} to {parent}{i + 1}");
                }
            }
            yield return new Edit(Kind.Delete, name, null, 0, string.Concat(tree.Order.Except(tree.Group(name))), $"delete {name}");
            yield return new Edit(Kind.Add, 'f', name, 0, tree.Order.Insert(tree.Order.IndexOf(name) + 1, "f"), $"add under {name}");
            yield return new Edit(Kind.EditText, name, null, 0, tree.Order, $"edit {name}");
        }
    }

    /// <summary>The moves that the screen offers, and all other edits</summary>
    public static IEnumerable<Edit> InFwLite(Tree tree)
    {
        foreach (var name in tree.Order)
        {
            var parent = tree.ParentOf(name);
            var index = tree.Children(parent).IndexOf(name);
            for (var i = 0; i < tree.Children(parent).Length; i++)
            {
                if (i != index) yield return new Edit(Kind.Move, name, parent, i, WithGroupAt(tree, name, parent, i), $"move {name} to {parent}{i + 1}");
            }
            yield return new Edit(Kind.Delete, name, null, 0, tree.Order.Replace($"{name}", ""), $"delete {name}");
            yield return new Edit(Kind.EditText, name, null, 0, tree.Order, $"edit {name}");
        }
        yield return new Edit(Kind.Add, 'n', null, 0, tree.Order + "n", "add last");
        yield return new Edit(Kind.Add, 'n', null, 0, "n" + tree.Order, "add first");
    }

    private static string WithGroupAt(Tree tree, char moved, char? parent, int index)
    {
        var group = tree.Group(moved);
        var rest = string.Concat(tree.Order.Except(group));
        var others = tree.Children(parent).Replace($"{moved}", "");
        var position = index < others.Length ? rest.IndexOf(others[index])
            : others.Length > 0 ? rest.IndexOf(tree.Group(others[^1]).Except(group).Last()) + 1
            : parent is { } p ? rest.IndexOf(p) + 1 : 0;
        return rest.Insert(position, group);
    }

    /// <summary>
    /// FieldWorks owns the tree. For each two senses with the same parent, the side that changed their order wins; what one side put there is
    /// where that side has it.
    /// </summary>
    public static IEnumerable<string> WhatIsLost(Tree before, Edit flex, Edit lite, List<Item> after)
    {
        var parents = before.Items.ToDictionary(i => i.Name, i => i.Parent);
        if (flex.Kind is Kind.Move or Kind.Add) parents[flex.Sense] = flex.Parent;
        if (lite.Kind is Kind.Add) parents[lite.Sense] = null;
        HashSet<char> deleted = [];
        // FieldWorks deletes the subsenses too, and FW Lite only the sense, whose subsenses go to its parent
        if (flex.Kind is Kind.Delete) deleted.UnionWith(before.Group(flex.Sense));
        if (lite.Kind is Kind.Delete) deleted.Add(lite.Sense);
        var names = parents.Keys.Except(deleted).Order().ToList();
        var result = after.ToDictionary(i => i.Name);
        if (result.Count != after.Count) yield return "a sense is there twice";
        foreach (var name in names.Except(result.Keys)) yield return $"{name} is gone";
        foreach (var name in result.Keys.Except(names)) yield return $"{name} is still there";
        foreach (var edit in new[] { flex, lite }.Where(e => e.Kind is Kind.EditText && !deleted.Contains(e.Sense)))
            if (result.TryGetValue(edit.Sense, out var edited) && !edited.IsEdited) yield return $"the text of {edit.Sense} is lost";

        names = [.. names.Where(result.ContainsKey)];
        foreach (var name in names)
            if (ParentOf(name) != result[name].Parent) yield return $"{name} is under {result[name].Parent?.ToString() ?? "none"}, not {ParentOf(name)?.ToString() ?? "none"}";

        foreach (var siblings in names.GroupBy(ParentOf).Select(g => g.ToList()))
        {
            var order = after.Select(i => i.Name).Where(siblings.Contains).ToList();
            // Where the two changes contradict each other, any order is right
            if (Orders(siblings).Any(o => Violations(o, areBothRight: false).Count == 0) && Violations(order, areBothRight: true) is { Count: > 0 } wrong)
                yield return $"order {string.Concat(order)}: {string.Join(" ", wrong)}";
        }

        char? ParentOf(char name)
        {
            var parent = parents[name];
            while (parent is { } p && deleted.Contains(p)) parent = parents[p];
            return parent;
        }

        List<string> Violations(IList<char> order, bool areBothRight) =>
            [.. from i in Enumerable.Range(0, order.Count) from j in Enumerable.Range(i + 1, order.Count - i - 1) where !MayPrecede(order[i], order[j], areBothRight) select $"{order[j]}<{order[i]}"];

        bool MayPrecede(char x, char y, bool areBothRight)
        {
            if (Has(flex.Order) && Has(lite.Order) && Precedes(flex.Order) == Precedes(lite.Order)) return Precedes(flex.Order);
            if (areBothRight && (IsMovedBy(flex, x) || IsMovedBy(flex, y)) && (IsMovedBy(lite, x) || IsMovedBy(lite, y))) return true;
            if (!Has(before.Order)) return Precedes(Has(flex.Order) ? flex.Order : lite.Order);
            // it comes from elsewhere in the tree, or to there: FieldWorks' place
            if (before.ParentOf(x) != before.ParentOf(y) && Has(flex.Order)) return Precedes(flex.Order);
            var was = Precedes(before.Order);
            return (Has(flex.Order) && Precedes(flex.Order) != was) || (Has(lite.Order) && Precedes(lite.Order) != was) ? !was : was;

            // when two neighbours change places, nobody can tell which of them was moved
            bool IsMovedBy(Edit edit, char name) => edit.Kind is Kind.Add ? name == edit.Sense
                : edit.Kind is Kind.Move && (before.Group(edit.Sense).Contains(name) || IsSwap(edit, name));
            bool IsSwap(Edit edit, char name) => edit.Parent == before.ParentOf(edit.Sense) && before.ParentOf(edit.Sense) is var parent
                && Math.Abs(before.Children(parent).IndexOf(edit.Sense) - edit.Index) == 1 && before.Group(before.Children(parent)[edit.Index]).Contains(name);
            bool Has(string order) => order.Contains(x) && order.Contains(y);
            bool Precedes(string order) => order.IndexOf(x) < order.IndexOf(y);
        }
    }

    private static IEnumerable<List<char>> Orders(List<char> names) => names.Count <= 1 ? [names]
        : names.SelectMany(first => Orders([.. names.Where(n => n != first)]).Select(rest => rest.Prepend(first).ToList()));

    public static string Write(List<Item> items)
    {
        var children = items.ToLookup(i => i.Parent);
        return Under(null);

        string Under(char? parent) => string.Join(",", children[parent].Select(i => children.Contains(i.Name) ? $"{i.Name}({Under(i.Name)})" : $"{i.Name}"));
    }
}
