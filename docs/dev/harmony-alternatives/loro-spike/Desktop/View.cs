using LoroCs;

/// Read-time rules: hide deleted, hide orphans, follow MergedInto, order by (Order, Id), break parent cycles.
sealed class View
{
    public readonly Dictionary<string, List<string>> SensesByEntry = new();
    public readonly Dictionary<string, Dictionary<string, LoroValue>> Senses;
    public readonly Dictionary<string, string?> PosParent = new();
    public readonly string Canon;

    public View(Project p)
    {
        var entries = p.ReadAll("Entry"); Senses = p.ReadAll("Sense"); var pos = p.ReadAll("Pos");
        string Target(string id)
        {
            var seen = new List<string>();
            while (entries.TryGetValue(id, out var e) && e.Str("MergedInto") is { } next)
            {
                if (seen.Contains(id)) return seen.Skip(seen.IndexOf(id)).Min(StringComparer.Ordinal)!;
                seen.Add(id); id = next;
            }
            return id;
        }
        foreach (var (id, e) in entries) if (e.Str("DeletedAt") is null) SensesByEntry[id] = [];
        foreach (var (id, s) in Senses.OrderBy(s => s.Value.Num("Order")).ThenBy(s => s.Key, StringComparer.Ordinal))
            if (s.Str("DeletedAt") is null && s.Str("EntryId") is { } eid && SensesByEntry.TryGetValue(Target(eid), out var list)) list.Add(id);

        foreach (var (id, f) in pos) PosParent[id] = f.Str("ParentId") is { } par && pos.ContainsKey(par) ? par : null;
        foreach (var start in PosParent.Keys.Order(StringComparer.Ordinal).ToArray())
        {
            var path = new List<string>(); var cur = start;
            while (cur is not null && !path.Contains(cur)) { path.Add(cur); cur = PosParent[cur]; }
            if (cur is not null) PosParent[path.Skip(path.IndexOf(cur)).Min(StringComparer.Ordinal)!] = null;
        }

        var sb = new System.Text.StringBuilder();
        foreach (var (e, ss) in SensesByEntry.OrderBy(x => x.Key, StringComparer.Ordinal))
            sb.Append(e).Append(": ").AppendJoin(", ", ss.Select(s => $"{s}[{string.Join(' ', Senses[s].Where(f => f.Key.StartsWith("Gloss/")).OrderBy(f => f.Key).Select(f => $"{f.Key[6..]}={(f.Value is LoroValue.String(var gs) ? gs : null)}"))}]")).Append('\n');
        foreach (var (c, par) in PosParent.OrderBy(x => x.Key, StringComparer.Ordinal)) sb.Append($"pos {c} -> {par ?? "root"}\n");
        Canon = sb.ToString();
    }
}
