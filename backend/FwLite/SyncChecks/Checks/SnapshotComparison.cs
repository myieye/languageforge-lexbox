using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization.Metadata;
using MiniLcm;
using MiniLcm.Models;

namespace SyncChecks.Checks;

/// <summary>
/// Finds where two copies of the same data differ, as the MiniLcm API reads them.
/// It goes through every member of <see cref="ProjectSnapshot"/> and every property in it, so a new one is compared without a change here.
/// </summary>
public static class SnapshotComparison
{
    /// <summary>Properties that differ between two copies with the same data, by the type that declares them.</summary>
    public static readonly IReadOnlyDictionary<(Type Type, string Property), string> Ignored = new Dictionary<(Type, string), string>
    {
        [(typeof(Sense), nameof(Sense.Order))] = OrderReason,
        [(typeof(ExampleSentence), nameof(ExampleSentence.Order))] = OrderReason,
        [(typeof(Picture), nameof(Picture.Order))] = OrderReason,
        [(typeof(ComplexFormComponent), nameof(ComplexFormComponent.Order))] = OrderReason,
        [(typeof(WritingSystem), nameof(WritingSystem.Order))] = OrderReason,
        [(typeof(ReversalEntry), nameof(ReversalEntry.Order))] = ReversalOrderReason,
        [(typeof(ComplexFormComponent), nameof(ComplexFormComponent.Id))] = IdReason,
        [(typeof(ComplexFormComponent), nameof(ComplexFormComponent.MaybeId))] = IdReason,
        [(typeof(Variant), nameof(Variant.Id))] = IdReason,
        [(typeof(Variant), nameof(Variant.MaybeId))] = IdReason,
        [(typeof(WritingSystem), nameof(WritingSystem.Id))] = IdReason,
        [(typeof(WritingSystem), nameof(WritingSystem.MaybeId))] = IdReason,
    };

    private const string OrderReason = "Only the order it results in matters, and lists are compared in order";
    private const string ReversalOrderReason = "FwLite keeps numbers of its own. The order of subentries isn't judged here: the snapshot has all of them in one list";
    private const string IdReason = "FLEx has no id for it, so each FwLite project makes up its own";

    /// <summary>
    /// FLEx stores the publications an entry is not in, as a collection without an order.
    /// It keeps an order of a variant link's types, but FwLite takes them as a set.
    /// The semantic domains of a sense are a collection too: liblcm sorts it by id when it saves it, so they can have another order until the project is read again.
    /// </summary>
    private static readonly string[] UnorderedLists =
    [
        $"{nameof(ProjectSnapshot.Entries)}.{nameof(Entry.PublishIn)}",
        $"{nameof(ProjectSnapshot.Entries)}.{nameof(Entry.Senses)}.{nameof(Sense.SemanticDomains)}",
        $"{nameof(ProjectSnapshot.Entries)}.{nameof(Entry.VariantOf)}.{nameof(Variant.Types)}",
        $"{nameof(ProjectSnapshot.Entries)}.{nameof(Entry.Variants)}.{nameof(Variant.Types)}",
    ];

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        TypeInfoResolver = new DefaultJsonTypeInfoResolver { Modifiers = { RemoveIgnored } },
    };

    public static IReadOnlyList<Finding> Compare(FindingKind kind, ProjectSnapshot expected, ProjectSnapshot actual)
    {
        var members = typeof(ProjectSnapshot).GetProperties(BindingFlags.Public | BindingFlags.Instance);
        var (x, y) = (ToComparable(expected), ToComparable(actual));
        return Compare(kind, members.Select(m => (m.Name, x[m.Name], y[m.Name])), allowNewProperties: false);

        Dictionary<string, JsonNode?> ToComparable(ProjectSnapshot snapshot)
        {
            var json = members.ToDictionary(m => m.Name, m => ToJson(m.GetValue(snapshot)));
            LeaveOutCopiedDescriptions(json);
            return json;
        }
    }

    /// <summary>
    /// A sense only refers to a semantic domain, so it holds no description. Older versions copied it onto the sense, and those copies stay until the project is rebuilt.
    /// Only an exact copy of what the domain itself has is left out. Any other description on a sense still counts.
    /// </summary>
    private static void LeaveOutCopiedDescriptions(Dictionary<string, JsonNode?> snapshot)
    {
        const string description = nameof(SemanticDomain.Description);
        var descriptions = Objects(snapshot[nameof(ProjectSnapshot.SemanticDomains)])
            .DistinctBy(domain => domain["Id"]!.ToString()).ToDictionary(domain => domain["Id"]!.ToString(), domain => domain[description]);
        var held = Objects(snapshot[nameof(ProjectSnapshot.Entries)])
            .SelectMany(entry => Objects(entry[nameof(Entry.Senses)])).SelectMany(sense => Objects(sense[nameof(Sense.SemanticDomains)]));
        foreach (var domain in held)
        {
            if (descriptions.TryGetValue(domain["Id"]!.ToString(), out var own) && JsonNode.DeepEquals(own, domain[description])) domain[description] = new JsonObject();
        }

        static IEnumerable<JsonObject> Objects(JsonNode? list) => (list as JsonArray)?.OfType<JsonObject>() ?? [];
    }

    /// <summary>
    /// Finds where one FwLite project differs from an earlier state of itself. Positions and ids have to be the same too.
    /// A property that <paramref name="earlier"/> doesn't have isn't a difference, because an older release may have written it.
    /// </summary>
    public static IReadOnlyList<Finding> CompareWithEarlier(FindingKind kind, JsonObject earlier, ProjectSnapshot now)
    {
        var (before, current) = (ToComparable(earlier), ToComparable(ToFullJson(now)));
        return Compare(kind, before.Select(p => (p.Key, p.Value, current.GetValueOrDefault(p.Key))), allowNewProperties: true);

        static Dictionary<string, JsonNode?> ToComparable(JsonObject snapshot)
        {
            var json = snapshot.DeepClone().AsObject().ToDictionary(p => p.Key, p => p.Value);
            LeaveOutCopiedDescriptions(json);
            return json;
        }
    }

    /// <summary>Everything in a project, as the synced state is saved.</summary>
    public static JsonObject ToFullJson(ProjectSnapshot snapshot) => JsonSerializer.SerializeToNode(snapshot)!.AsObject();

    private static IReadOnlyList<Finding> Compare(FindingKind kind, IEnumerable<(string Name, JsonNode? Expected, JsonNode? Actual)> members, bool allowNewProperties)
    {
        var differences = new List<string>();
        foreach (var (name, expected, actual) in members) CompareValues(name, expected, actual);
        return [.. differences.CountBy(d => d).Select(d => new Finding(kind, d.Key, d.Value))];

        void CompareValues(string path, JsonNode? x, JsonNode? y)
        {
            if (JsonNode.DeepEquals(x, y)) return;
            // Releases from before custom fields wrote nothing about them
            if (allowNewProperties && x is null && path == nameof(ProjectSnapshot.CustomFieldDefinitions)) return;
            // An edit that says nothing about custom texts leaves an object without any
            if (x is null && path.EndsWith($".{nameof(IHasCustomFields.CustomFields)}")
                && (allowNewProperties || y![nameof(CustomFieldValues.Texts)]!.AsObject().Count == 0)) return;
            if (x is JsonArray xs && y is JsonArray ys) CompareLists(path, xs, ys);
            else if (x is JsonObject xObject && y is JsonObject yObject && !IsText(xObject) && !IsText(yObject))
            {
                var names = xObject.Select(p => p.Key);
                foreach (var name in allowNewProperties ? names : names.Union(yObject.Select(p => p.Key)))
                    CompareValues($"{path}.{name}", xObject[name], yObject[name]);
            }
            else differences.Add(path);
        }

        void CompareLists(string path, JsonArray xs, JsonArray ys)
        {
            if (Ids(xs) is not { } xIds || Ids(ys) is not { } yIds)
            {
                if (xs.Count != ys.Count) differences.Add($"{path} (count)");
                else foreach (var (x, y) in xs.Zip(ys)) CompareValues(path, x, y);
                return;
            }
            differences.AddRange(xIds.Keys.Except(yIds.Keys).Select(_ => $"{path} (missing)"));
            differences.AddRange(yIds.Keys.Except(xIds.Keys).Select(_ => $"{path} (extra)"));
            var shared = xIds.Keys.Intersect(yIds.Keys).ToArray();
            // The lists directly in the snapshot have no order of their own: each side sorts them its own way
            if (path.Contains('.') && !UnorderedLists.Contains(path) && !shared.SequenceEqual(yIds.Keys.Where(xIds.ContainsKey))) differences.Add($"{path} (order)");
            foreach (var id in shared) CompareValues(path, xIds[id], yIds[id]);
        }
    }

    private static OrderedDictionary<string, JsonNode>? Ids(JsonArray items)
    {
        var byId = new OrderedDictionary<string, JsonNode>();
        foreach (var item in items)
        {
            if (item is not JsonObject obj || obj["Id"]?.ToString() is not { } id || !byId.TryAdd(id, obj)) return items.Count == 0 ? byId : null;
        }
        return byId;
    }

    // Text is keyed by writing system code, which starts in lower case, unlike a property name
    internal static bool IsText(JsonObject node) => node.Count == 0 || node.Any(p => char.IsLower(p.Key[0]));

    internal static JsonNode? ToJson(object? value) => JsonSerializer.SerializeToNode(value, JsonOptions);

    private static void RemoveIgnored(JsonTypeInfo typeInfo)
    {
        for (var i = typeInfo.Properties.Count - 1; i >= 0; i--)
        {
            if (Ignored.ContainsKey((typeInfo.Type, typeInfo.Properties[i].Name))) typeInfo.Properties.RemoveAt(i);
        }
    }
}
