using SyncChecks.RawFwData;

namespace SyncChecks.Replay;

/// <summary>Names what kinds of changes a commit made, such as <c>LexSense.Gloss cleared</c>, to choose commits by.</summary>
public static class ChangeKinds
{
    public static IReadOnlyList<string> Between(RawProject before, RawProject after)
    {
        var kinds = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var id in before.Objects.Keys.Union(after.Objects.Keys))
        {
            var x = before.Objects.GetValueOrDefault(id);
            var y = after.Objects.GetValueOrDefault(id);
            var className = (x ?? y)!.Class;
            if (className == RawProject.OtherFileClass) continue;
            if (x is null || y is null)
            {
                kinds.Add($"{className}.{(x is null ? RawComparison.Created : RawComparison.Deleted)}");
                continue;
            }
            if (before.IsOfHiddenWritingSystem(x) && after.IsOfHiddenWritingSystem(y)) continue;
            if (x.OwnerId != y.OwnerId) kinds.Add($"{className}.{RawComparison.Owner} changed");
            foreach (var part in x.Parts.Keys.Union(y.Parts.Keys))
            {
                if (part.Property is "DateModified" or "identity/generation") continue;
                var (from, to) = (x.Parts.GetValueOrDefault(part), y.Parts.GetValueOrDefault(part));
                if (PropertyValue.Compare(from, to) is Difference.None or Difference.EmptyVsMissing) continue;
                var how = from is null ? "set" : to is null ? "cleared" : IsReordered(from, to) ? "reordered" : "changed";
                kinds.Add($"{className}.{part.ReportedName} {how}");
            }
        }
        return [.. kinds];
    }

    private static bool IsReordered(System.Xml.Linq.XElement from, System.Xml.Linq.XElement to) =>
        from.Elements("objsur").Count() > 1
        && from.Elements("objsur").Select(o => o.Attribute("guid")!.Value).Order()
            .SequenceEqual(to.Elements("objsur").Select(o => o.Attribute("guid")!.Value).Order());

    /// <summary>The <c>Class.Property</c> of a kind.</summary>
    public static string Subject(string kind) => kind.Split(' ') switch
    {
        [.. var name, "set" or "cleared" or "changed" or "reordered"] => string.Join(' ', name),
        _ => kind,
    };
}
