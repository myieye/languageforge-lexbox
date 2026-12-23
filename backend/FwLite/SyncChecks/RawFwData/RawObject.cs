using System.Globalization;
using System.Xml.Linq;

namespace SyncChecks.RawFwData;

/// <summary>One text, reference list or other value of an object. A text has one part per writing system.</summary>
public readonly record struct PropertyPart(string Property, string? WritingSystem = null)
{
    public const string CustomFieldPrefix = "Custom:";

    /// <summary>The name to report. Users name their custom fields themselves, so those names stay out of reports.</summary>
    public string ReportedName => Property.StartsWith(CustomFieldPrefix) ? "(custom field)" : Property;
}

/// <summary>An object of a .fwdata file, or something else in the project that is compared like one.</summary>
/// <param name="Id">The guid, or for things without one a name that is the same in each copy of the project</param>
/// <param name="OwnedObjects">Ids of the owned objects by property, in file order</param>
public record RawObject(
    string Id,
    string Class,
    string? OwnerId,
    IReadOnlyDictionary<PropertyPart, XElement> Parts,
    IReadOnlyDictionary<string, string[]> OwnedObjects)
{
    public static RawObject Read(XElement element)
    {
        var className = element.Attribute("class")!.Value;
        var parts = new Dictionary<PropertyPart, XElement>();
        var ownedObjects = new Dictionary<string, string[]>();
        foreach (var property in element.Elements())
        {
            RemoveIndentation(property);
            var name = property.Name.LocalName;
            if (name == "Custom")
            {
                name = PropertyPart.CustomFieldPrefix + property.Attribute("name")!.Value;
                property.Attribute("name")!.Remove();
            }

            var owned = property.Elements("objsur").Where(o => o.Attribute("t")!.Value == "o")
                .Select(o => o.Attribute("guid")!.Value).ToArray();
            if (owned.Length > 0) ownedObjects.Add(name, owned);

            if (IsMultilingualText(property))
            {
                foreach (var alternative in property.Elements())
                    parts.Add(new(name, alternative.Attribute("ws")!.Value), alternative);
                continue;
            }
            // liblcm rewrites a date in its current format when it saves the object. The moment it stands for must stay.
            if (name.StartsWith("Date") && property.Attribute("val") is { } date
                && DateTime.TryParse(date.Value, CultureInfo.InvariantCulture, out var moment))
            {
                date.Value = moment.ToString("O", CultureInfo.InvariantCulture);
            }
            if (PropertyValue.IsUnordered(className, name))
                property.ReplaceNodes(property.Elements().OrderBy(e => e.Attribute("guid")?.Value).ToArray());
            parts.Add(new(name), property);
        }
        return new RawObject(element.Attribute("guid")!.Value, className, element.Attribute("ownerguid")?.Value, parts, ownedObjects);
    }

    private static bool IsMultilingualText(XElement property) =>
        property.HasElements && property.Elements().All(e => e.Name.LocalName is "AUni" or "AStr" && e.Attribute("ws") is not null);

    // Whitespace can be the whole text of a run. Only whitespace directly between elements is layout.
    private static void RemoveIndentation(XElement element)
    {
        foreach (var text in element.DescendantNodesAndSelf().OfType<XText>().ToArray())
        {
            if (text.Parent!.HasElements && string.IsNullOrWhiteSpace(text.Value)) text.Remove();
        }
    }
}
