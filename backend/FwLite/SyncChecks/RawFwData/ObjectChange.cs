using System.Xml.Linq;

namespace SyncChecks.RawFwData;

/// <summary>A property of one object that has another value than before.</summary>
/// <param name="Id">The object's id. A new object has the name <see cref="NewId"/> gives it, unless the scenario chose its id.</param>
/// <param name="Subject"><c>Class.Property</c>, and for text also the writing system: <c>LexSense.Gloss[en]</c></param>
/// <param name="Value">
/// What it is now, empty if there is nothing. Lists are ids with a space between them.
/// Text whose formatting or writing system isn't the usual one has the attributes in front: <c>&lt;ws=fr&gt;text</c>.
/// </param>
public record ObjectChange(string Id, string Subject, string Value)
{
    public static string NewId(string className) => $"new {className}";

    /// <summary>Without the writing system, which is how <see cref="FwLiteSupport"/> and findings name it.</summary>
    public string SubjectWithoutWritingSystem => Subject.Split('[') is [var start, var rest] ? start + rest[(rest.IndexOf(']') + 1)..] : Subject;
}

/// <summary>Lists what changed between two versions of a FLEx project's files.</summary>
public static class RawChanges
{
    private const string DateModified = "DateModified";

    /// <param name="chosenIds">Ids of new objects that the scenario chose. Others are random, so only their class says which they are.</param>
    public static IReadOnlyList<ObjectChange> Between(RawProject before, RawProject after, IReadOnlySet<string> chosenIds)
    {
        if (ReferenceEquals(before, after)) return [];
        var changes = new List<ObjectChange>();
        var changedIds = new HashSet<string>();
        var onlyDated = new List<RawObject>();
        foreach (var id in before.Objects.Keys.Union(after.Objects.Keys))
        {
            var (old, now) = (before.Objects.GetValueOrDefault(id), after.Objects.GetValueOrDefault(id));
            var countBefore = changes.Count;
            if (old is null) AddCreated(now!);
            else if (now is null) changes.Add(new(id, $"{old.Class}.{RawComparison.Deleted}", old.OwnerId ?? ""));
            else AddChanged(old, now);
            if (changes.Count > countBefore) changedIds.Add(id);
        }

        // Saving dates the project, and changing an object dates the entry it is in
        foreach (var id in changedIds.ToArray())
        {
            for (var owner = OwnerOf(id); owner is not null && changedIds.Add(owner); owner = OwnerOf(owner)) { }
        }
        changes.AddRange(onlyDated
            .Where(o => !changedIds.Contains(o.Id) && (o.Class != "LangProject" || (changedIds.Count == 0 && onlyDated.All(d => d.Class == "LangProject"))))
            .Select(o => new ObjectChange(o.Id, $"{o.Class}.{DateModified} (nothing else changed)", "")));
        return changes;

        string? OwnerOf(string id) => (after.Objects.GetValueOrDefault(id) ?? before.Objects.GetValueOrDefault(id))?.OwnerId;

        string Label(string id) =>
            before.Objects.ContainsKey(id) || chosenIds.Contains(id) || !after.Objects.TryGetValue(id, out var created) ? id : ObjectChange.NewId(created.Class);

        void AddCreated(RawObject now)
        {
            changes.Add(new(Label(now.Id), $"{now.Class}.{RawComparison.Created}", now.OwnerId is null ? "" : Label(now.OwnerId)));
            // What liblcm puts in a new file says no more than that there is one
            if (now.Class.StartsWith('(')) return;
            foreach (var (part, value) in now.Parts)
            {
                if (part.Property.StartsWith("Date")) continue;
                if (Describe(now, part, value) is var text && text is not ("" or "0" or "False")) changes.Add(new(Label(now.Id), SubjectOf(now, part), text));
            }
        }

        void AddChanged(RawObject old, RawObject now)
        {
            if (old.OwnerId != now.OwnerId) changes.Add(new(now.Id, $"{now.Class}.{RawComparison.Owner}", Label(now.OwnerId ?? "")));
            foreach (var part in old.Parts.Keys.Union(now.Parts.Keys))
            {
                var (oldValue, newValue) = (old.Parts.GetValueOrDefault(part), now.Parts.GetValueOrDefault(part));
                var difference = PropertyValue.Compare(oldValue, newValue);
                if (difference == Difference.None || (difference == Difference.EmptyVsMissing && HasTexts(part)) || IgnoredDifferences.IsIgnored($"{now.Class}.{part.ReportedName}", difference)) continue;
                if (part.Property == DateModified) onlyDated.Add(now);
                else changes.Add(new(now.Id, SubjectOf(now, part) + (difference == Difference.Value ? "" : $" ({difference})"), Describe(now, part, newValue)));
            }

            // The empty element of a property says nothing beside the texts the other version has in it
            bool HasTexts(PropertyPart part) =>
                part.WritingSystem is null && old.Parts.Keys.Concat(now.Parts.Keys).Any(p => p.Property == part.Property && p.WritingSystem is not null);
        }

        string Describe(RawObject obj, PropertyPart part, XElement? value)
        {
            if (value is null) return "";
            if (value.Elements("objsur").Any())
            {
                var ids = value.Elements("objsur").Select(o => Label(o.Attribute("guid")!.Value));
                // A random id would put a new object at a random place in a collection
                return string.Join(' ', PropertyValue.IsUnordered(obj.Class, part.Property) ? ids.Order(StringComparer.Ordinal) : ids);
            }
            if (value.Attribute("val") is { } simple) return simple.Value;
            if (value.Name == "AUni" || value.Elements().All(e => e.Name == "Uni")) return value.Value;
            var runs = value.Name == "AStr" ? value : value.Element("Str");
            return runs is null
                ? value.ToString(SaveOptions.DisableFormatting)
                : string.Concat(runs.Elements("Run").Select(r => FormatRun(r.Attributes().Select(a => (a.Name.LocalName, a.Value)), r.Value, part.WritingSystem)));
        }
    }

    /// <summary>Text with its formatting in front, unless that is only the writing system it is expected to have.</summary>
    public static string FormatRun(IEnumerable<(string Name, string Value)> attributes, string text, string? expectedWritingSystem)
    {
        var format = attributes.Where(a => a.Name != "space" && a != ("ws", expectedWritingSystem)).Select(a => $"{a.Name}={a.Value}").Order(StringComparer.Ordinal).ToArray();
        return format.Length == 0 ? text : $"<{string.Join(' ', format)}>{text}";
    }

    private static string SubjectOf(RawObject obj, PropertyPart part) =>
        part.WritingSystem is null ? $"{obj.Class}.{part.ReportedName}" : $"{obj.Class}.{part.ReportedName}[{part.WritingSystem}]";
}
