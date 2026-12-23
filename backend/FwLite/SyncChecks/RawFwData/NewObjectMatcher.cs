using System.Xml.Linq;

namespace SyncChecks.RawFwData;

/// <summary>
/// Sync gives some objects it creates in FLEx a new id. This finds which new object of the target each of them stands for,
/// by class, owner, owning property and content. It never guesses: when several fit equally well, none is matched.
/// </summary>
public class NewObjectMatcher
{
    private readonly RawProject _before;
    private readonly RawProject _target;
    private readonly RawProject _result;
    private readonly Dictionary<string, string> _targetIds = [];
    private readonly List<string> _ambiguous = [];

    private NewObjectMatcher(RawProject before, RawProject target, RawProject result)
    {
        (_before, _target, _result) = (before, target, result);
        var owners = new Queue<(RawObject Target, RawObject Result)>(
            result.Objects.Values.Where(r => target.Objects.ContainsKey(r.Id)).Select(r => (target.Objects[r.Id], r)));
        while (owners.TryDequeue(out var owner))
        {
            foreach (var (property, targetIds) in owner.Target.OwnedObjects)
            {
                foreach (var match in MatchOwned(targetIds, owner.Result.OwnedObjects.GetValueOrDefault(property, [])))
                {
                    _targetIds.Add(match.Result.Id, match.Target.Id);
                    owners.Enqueue(match);
                }
            }
        }
    }

    /// <summary>The result's objects under the ids the target uses, and the classes of new objects that couldn't be told apart.</summary>
    public static (IReadOnlyDictionary<string, RawObject> Objects, IReadOnlyList<string> Ambiguous) UseTargetIds(
        RawProject before, RawProject target, RawProject result)
    {
        var matcher = new NewObjectMatcher(before, target, result);
        return (result.Objects.Values.Select(matcher.Rename).ToDictionary(o => o.Id), matcher._ambiguous);
    }

    private List<(RawObject Target, RawObject Result)> MatchOwned(string[] targetIds, string[] resultIds)
    {
        var missing = targetIds.Where(id => !_before.Objects.ContainsKey(id) && !_result.Objects.ContainsKey(id))
            .Select(id => _target.Objects.GetValueOrDefault(id)).OfType<RawObject>().ToList();
        var added = resultIds.Where(id => !_before.Objects.ContainsKey(id) && !_target.Objects.ContainsKey(id))
            .Select(id => _result.Objects.GetValueOrDefault(id)).OfType<RawObject>().ToList();
        var matches = new List<(RawObject, RawObject)>();

        // Objects with the same content are interchangeable, so among those the order decides
        foreach (var result in added.ToArray())
        {
            if (missing.Find(t => t.Class == result.Class && Differences(t, result) == 0) is { } same) Match(same, result);
        }
        foreach (var result in added.ToArray())
        {
            var candidates = missing.Where(t => t.Class == result.Class).ToArray();
            if (candidates.Length == 0) continue;
            var fewest = candidates.Min(t => Differences(t, result));
            var best = candidates.Where(t => Differences(t, result) == fewest).ToArray();
            var isContested = added.Any(other => other != result && other.Class == result.Class && Differences(best[0], other) <= fewest);
            if (best.Length == 1 && !isContested) Match(best[0], result);
            else _ambiguous.Add(result.Class);
        }
        return matches;

        void Match(RawObject target, RawObject result)
        {
            missing.Remove(target);
            added.Remove(result);
            matches.Add((target, result));
        }
    }

    private static int Differences(RawObject x, RawObject y) =>
        x.Parts.Keys.Union(y.Parts.Keys)
            .Count(part => PropertyValue.Compare(x.Parts.GetValueOrDefault(part), y.Parts.GetValueOrDefault(part)) != Difference.None);

    private RawObject Rename(RawObject obj)
    {
        if (_targetIds.Count == 0) return obj;
        return obj with
        {
            Id = TargetId(obj.Id),
            OwnerId = obj.OwnerId is null ? null : TargetId(obj.OwnerId),
            Parts = obj.Parts.ToDictionary(p => p.Key, p => RenameReferences(obj.Class, p.Key, p.Value)),
        };
    }

    private string TargetId(string id) => _targetIds.GetValueOrDefault(id, id);

    private XElement RenameReferences(string className, PropertyPart part, XElement value)
    {
        if (!value.Elements("objsur").Any(o => _targetIds.ContainsKey(o.Attribute("guid")!.Value))) return value;
        var copy = new XElement(value);
        foreach (var reference in copy.Elements("objsur")) reference.Attribute("guid")!.Value = TargetId(reference.Attribute("guid")!.Value);
        if (PropertyValue.IsUnordered(className, part.Property))
            copy.ReplaceNodes(copy.Elements().OrderBy(e => e.Attribute("guid")!.Value).ToArray());
        return copy;
    }
}
