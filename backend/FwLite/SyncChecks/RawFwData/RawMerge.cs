using System.Xml.Linq;

namespace SyncChecks.RawFwData;

/// <summary>What one person did that gave way to the other.</summary>
/// <param name="Object">The object it is about</param>
/// <param name="ToDelete">Whether it went with something that the other one deleted. Otherwise both changed the same value.</param>
/// <param name="ByFwLite">Whether it was FwLite's that gave way</param>
public record RawConflict(string Object, string Subject, bool ToDelete, bool ByFwLite)
{
    public override string ToString() => $"{Subject} of {(ByFwLite ? "FwLite" : "FLEx")} gave way to {(ToDelete ? "a delete" : "the other")}";
}

/// <summary>
/// Joins what two people made of one FLEx project, property by property, by the rules under "Who wins" in the simulator's README:
/// both stay, the one in FieldWorks wins the same value, and a delete wins over an edit. It works on the files alone and asks no product code.
/// </summary>
public class RawMerge
{
    private readonly RawProject _base;
    private readonly RawProject _flex;
    private readonly RawProject _fwLite;
    private readonly List<RawConflict> _conflicts = [];

    private RawMerge(RawProject ancestor, RawProject flex, RawProject fwLite) => (_base, _flex, _fwLite) = (ancestor, flex, fwLite);

    public static (RawProject Merged, IReadOnlyList<RawConflict> Conflicts) Join(RawProject ancestor, RawProject flex, RawProject fwLite)
    {
        var merge = new RawMerge(ancestor, flex, fwLite);
        return (merge.Join(), merge._conflicts);
    }

    private RawProject Join()
    {
        var objects = new Dictionary<string, RawObject>();
        foreach (var id in _base.Objects.Keys.Union(_flex.Objects.Keys).Union(_fwLite.Objects.Keys))
        {
            var (o, a, b) = (_base.Objects.GetValueOrDefault(id), _flex.Objects.GetValueOrDefault(id), _fwLite.Objects.GetValueOrDefault(id));
            if (o is not null && (a is null || b is null))
            {
                if (a is not null) AddLost(o, a, byFwLite: false);
                if (b is not null) AddLost(o, b, byFwLite: true);
                continue;
            }
            objects.Add(id, o is null && (a is null || b is null) ? (a ?? b)! : Join(o, a!, b!));
        }
        // What is in something deleted goes along
        while (objects.Values.Where(obj => obj.OwnerId is not null && !objects.ContainsKey(obj.OwnerId)).ToArray() is { Length: > 0 } orphans)
        {
            foreach (var orphan in orphans)
            {
                objects.Remove(orphan.Id);
                _conflicts.Add(new(orphan.Id, $"{orphan.Class}.{RawComparison.Created}", true, !_flex.Objects.ContainsKey(orphan.Id)));
            }
        }
        foreach (var obj in objects.Values.ToArray()) objects[obj.Id] = WithoutGone(obj, objects);
        return new(objects);
    }

    private void AddLost(RawObject before, RawObject after, bool byFwLite) =>
        _conflicts.AddRange(ChangedParts(before, after).Select(part => new RawConflict(after.Id, $"{after.Class}.{part.ReportedName}", true, byFwLite)));

    private static IEnumerable<PropertyPart> ChangedParts(RawObject before, RawObject after) => before.Parts.Keys.Union(after.Parts.Keys)
        .Where(part => IsWork(before, part) && IsChanged(before.Parts.GetValueOrDefault(part), after.Parts.GetValueOrDefault(part)));

    /// <summary>Not a date, or a file that a program keeps for itself</summary>
    private static bool IsWork(RawObject obj, PropertyPart part) =>
        part.Property != "DateModified" && obj.Class != RawProject.OtherFileClass && !IgnoredDifferences.IsIgnored($"{obj.Class}.{part.ReportedName}", Difference.Value);

    /// <summary>The entries, or the objects outside entries, in which somebody changed something that FwLite syncs, with how many such changes each has.</summary>
    public static IReadOnlyDictionary<string, int> SyncedWork(RawProject before, RawProject after)
    {
        var counts = new Dictionary<string, int>();
        foreach (var id in before.Objects.Keys.Union(after.Objects.Keys))
        {
            var (x, y) = (before.Objects.GetValueOrDefault(id), after.Objects.GetValueOrDefault(id));
            var className = (y ?? x)!.Class;
            string[] changes = x is null ? [RawComparison.Created] : y is null ? [RawComparison.Deleted]
                : [.. ChangedParts(x, y).Select(part => part.ReportedName), .. x.OwnerId == y.OwnerId ? Array.Empty<string>() : [RawComparison.Owner]];
            var count = changes.Count(change => FwLiteSupport.Of($"{className}.{change}") == Support.Supported);
            if (count == 0) continue;
            var entry = id;
            for (var at = id; at is not null; at = (after.Objects.GetValueOrDefault(at) ?? before.Objects.GetValueOrDefault(at))?.OwnerId)
                if ((after.Objects.GetValueOrDefault(at) ?? before.Objects.GetValueOrDefault(at))?.Class == "LexEntry") entry = at;
            counts[entry] = counts.GetValueOrDefault(entry) + count;
        }
        return counts;
    }

    private static bool IsChanged(XElement? before, XElement? after) => PropertyValue.Compare(before, after) is not (Difference.None or Difference.EmptyVsMissing);

    private RawObject Join(RawObject? o, RawObject a, RawObject b)
    {
        if (ReferenceEquals(a, b)) return a;
        var parts = new Dictionary<PropertyPart, XElement>();
        foreach (var part in a.Parts.Keys.Union(b.Parts.Keys))
        {
            var (before, flex, fwLite) = (o?.Parts.GetValueOrDefault(part), a.Parts.GetValueOrDefault(part), b.Parts.GetValueOrDefault(part));
            XElement? joined;
            if (!IsChanged(before, fwLite) || !IsChanged(flex, fwLite)) joined = flex;
            else if (!IsChanged(before, flex)) joined = fwLite;
            else if (IsList(before) && IsList(flex) && IsList(fwLite) && PropertyValue.IsUnordered(a.Class, part.Property) | IsSequence(before, flex, fwLite)) joined = JoinLists(before, flex, fwLite);
            // A list of codes in one text
            else if (a.Class == "LangProject" && part.Property.EndsWith("Wss")) joined = JoinCodes(before, flex, fwLite, part.Property is "AnalysisWss" or "VernWss");
            else
            {
                joined = flex;
                if (IsWork(a, part)) _conflicts.Add(new(a.Id, $"{a.Class}.{part.ReportedName}", false, true));
            }
            if (joined is not null) parts.Add(part, joined);
        }
        return a with { OwnerId = a.OwnerId == o?.OwnerId ? b.OwnerId : a.OwnerId, Parts = parts };
    }

    private static bool IsList(XElement? value) => value is null || value.HasElements && value.Elements().All(e => e.Name == "objsur");

    // A reference to a single object is written like a list with one item, so a second item in any version says that it is a list
    private static bool IsSequence(params XElement?[] versions) => versions.Any(v => v?.Elements().Count() > 1);

    private static XElement? JoinLists(XElement? before, XElement? flex, XElement? fwLite)
    {
        var result = JoinItems(Ids(before), Ids(flex), Ids(fwLite));
        if (result.Count == 0) return null;
        var items = (flex?.Elements() ?? []).Concat(fwLite?.Elements() ?? []).DistinctBy(Id).ToDictionary(Id);
        return new XElement((flex ?? fwLite)!.Name, result.Select(id => items[id]));

        static string[] Ids(XElement? list) => [.. list?.Elements().Select(Id) ?? []];
        static string Id(XElement item) => item.Attribute("guid")!.Value;
    }

    private static XElement JoinCodes(XElement? before, XElement? flex, XElement? fwLite, bool isSorted)
    {
        var codes = JoinItems(Codes(before), Codes(flex), Codes(fwLite));
        if (isSorted) codes.Sort(StringComparer.Ordinal);
        return new XElement((flex ?? fwLite)!.Name, new XElement("Uni", string.Join(' ', codes)));

        static string[] Codes(XElement? list) => list?.Value.Split(' ', StringSplitOptions.RemoveEmptyEntries) ?? [];
    }

    private static List<string> JoinItems(string[] o, string[] a, string[] b)
    {
        var common = a.Intersect(b).Intersect(o).ToArray();
        // Only FwLite's order counts where FieldWorks left it alone
        var flexMoved = !common.SequenceEqual(o.Intersect(common));
        var (first, second) = flexMoved ? (a, b) : (b, a);
        var result = first.Where(id => second.Contains(id) || !o.Contains(id)).ToList();
        foreach (var (index, id) in second.Index())
        {
            if (o.Contains(id) || result.Contains(id)) continue;
            var previous = second[..index].LastOrDefault(result.Contains);
            result.Insert(previous is null ? 0 : result.IndexOf(previous) + 1, id);
        }
        return result;
    }

    private RawObject WithoutGone(RawObject obj, Dictionary<string, RawObject> objects)
    {
        var parts = new Dictionary<PropertyPart, XElement>();
        foreach (var (part, value) in obj.Parts)
        {
            var kept = value;
            if (value.Elements("objsur").Any(IsGone))
            {
                kept = new XElement(value);
                kept.Elements("objsur").Where(IsGone).Remove();
                if (!kept.HasElements) continue;
            }
            parts.Add(part, PropertyValue.IsUnordered(obj.Class, part.Property) && kept.Elements("objsur").Count() > 1
                ? new XElement(kept.Name, kept.Attributes(), kept.Elements().OrderBy(e => e.Attribute("guid")?.Value)) : kept);
        }
        return obj with
        {
            Parts = parts,
            OwnedObjects = parts.Where(p => p.Value.Elements("objsur").Any(IsOwned))
                .ToDictionary(p => p.Key.Property, p => p.Value.Elements("objsur").Where(IsOwned).Select(e => e.Attribute("guid")!.Value).ToArray()),
        };

        // Old projects refer to things that they never had
        bool IsGone(XElement reference) => reference.Attribute("guid")!.Value is var id && !objects.ContainsKey(id)
            && (_base.Objects.ContainsKey(id) || _flex.Objects.ContainsKey(id) || _fwLite.Objects.ContainsKey(id));
        static bool IsOwned(XElement reference) => reference.Attribute("t")?.Value == "o";
    }
}
