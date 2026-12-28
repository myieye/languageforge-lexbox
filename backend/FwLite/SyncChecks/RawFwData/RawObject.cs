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
    /// <summary>The part of speech of a sense, which FLEx keeps in a separate object that several senses can share.</summary>
    public static readonly PropertyPart PartOfSpeech = new("(part of speech)");

    public const string OtherAllomorphClass = "MoForm(not the lexeme form)";
    public const string OtherTranslationClass = "CmTranslation(not of an example)";
    public const string PublicationClass = "CmPossibility(publication)";
    public const string VariantClass = "LexEntryRef(variant)";

    public static RawObject Read(XElement element)
    {
        var className = element.Attribute("class")!.Value;
        // FLEx uses the same class for complex forms and variants, but FwLite syncs other fields of each
        if (className == "LexEntryRef" && element.Element("RefType")?.Attribute("val")?.Value == "0") className = VariantClass;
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
            // These also list the hidden writing systems. Only the order of the current ones can be seen, and those have a list of their own.
            if (className == "LangProject" && name is "AnalysisWss" or "VernWss" && property.Element("Uni") is { } codes)
                codes.Value = string.Join(' ', codes.Value.Split(' ').Order(StringComparer.Ordinal));
            if (PropertyValue.IsUnordered(className, name))
                property.ReplaceNodes(property.Elements().OrderBy(e => e.Attribute("guid")?.Value).ToArray());
            parts.Add(new(name), property);
        }
        return new RawObject(element.Attribute("guid")!.Value, className, element.Attribute("ownerguid")?.Value, parts, ownedObjects);
    }

    /// <summary>Adds what only another object says. That needs all objects to have been read.</summary>
    public RawObject Complete(IReadOnlyDictionary<string, RawObject> objects)
    {
        // Scripture has translations too
        if (Class == "CmTranslation" && OwnerId is not null && objects.GetValueOrDefault(OwnerId)?.Class != "LexExampleSentence") return this with { Class = OtherTranslationClass };
        // FwLite syncs the publications, but no other list that has this class of items
        if (Class == "CmPossibility" && OwnerId is not null && objects.GetValueOrDefault(OwnerId)?.OwnerId is { } listOwner
            && objects.GetValueOrDefault(listOwner)?.OwnedObjects.GetValueOrDefault("PublicationTypes", []).Contains(OwnerId) == true) return this with { Class = PublicationClass };
        // An entry has the same class of object for its lexeme form, which FwLite syncs, and for its other allomorphs
        if (Class is "MoStemAllomorph" or "MoAffixAllomorph" && OwnerId is not null
            && objects.GetValueOrDefault(OwnerId)?.OwnedObjects.GetValueOrDefault("AlternateForms", []).Contains(Id) == true) return this with { Class = OtherAllomorphClass };
        if (Class != "LexSense" || !Parts.TryGetValue(new("MorphoSyntaxAnalysis"), out var reference)) return this;
        if (!objects.TryGetValue(reference.Element("objsur")!.Attribute("guid")!.Value, out var grammaticalInfo)) return this;
        // A derivational affix has two, and FwLite uses the one it attaches to
        var partOfSpeech = grammaticalInfo.Parts.GetValueOrDefault(new("PartOfSpeech")) ?? grammaticalInfo.Parts.GetValueOrDefault(new("FromPartOfSpeech"));
        if (partOfSpeech is null) return this;
        var value = new XElement("PartOfSpeech", partOfSpeech.Elements());
        return this with { Parts = new Dictionary<PropertyPart, XElement>(Parts) { [PartOfSpeech] = value } };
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
