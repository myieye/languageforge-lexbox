using System.Security.Cryptography;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using FwDataMiniLcmBridge;

namespace SyncChecks.RawFwData;

/// <summary>
/// Everything in a FLEx project's folder, read straight from the files so that no code under test decides what is in it.
/// What isn't an object of the .fwdata file is given a class of its own and compared the same way.
/// </summary>
public class RawProject(IReadOnlyDictionary<string, RawObject> objects)
{
    public const string ProjectClass = "(project)";
    public const string CustomFieldClass = "(custom field definition)";
    public const string WritingSystemClass = "(writing system file)";
    public const string SharedSettingsClass = "(shared settings)";
    public const string OtherFileClass = "(other file)";

    public IReadOnlyDictionary<string, RawObject> Objects { get; } = objects;

    private readonly Lazy<HashSet<string>> _currentWritingSystems = new(() =>
        [.. objects.Values.Where(o => o.Class == "LangProject")
            .SelectMany(o => new[] { "CurVernWss", "CurAnalysisWss" }.Select(list => o.Parts.GetValueOrDefault(new(list))?.Value ?? ""))
            .SelectMany(codes => codes.Split(' '))]);

    /// <summary>Whether it holds the shared settings of a writing system that is hidden in FLEx, which FwLite doesn't have.</summary>
    public bool IsOfHiddenWritingSystem(RawObject obj) =>
        obj.Class == SharedSettingsClass && !_currentWritingSystems.Value.Contains(obj.Id.Split(' ')[^1]);

    public static RawProject Load(FwDataProject project)
    {
        var objects = new Dictionary<string, RawObject>();
        foreach (var path in Directory.EnumerateFiles(project.ProjectFolder, "*", SearchOption.AllDirectories))
        {
            var name = Path.GetRelativePath(project.ProjectFolder, path);
            if (path == project.FilePath || IgnoredDifferences.IsIgnoredFile(name)) continue;
            // FLEx Bridge keeps copies in CachedSettings that nothing else reads
            var kind = name.StartsWith("CachedSettings") ? "" : Path.GetExtension(name);
            RawObject[] contents = kind switch
            {
                ".ldml" => [ReadWritingSystem(name, path)],
                ".plsx" => ReadSharedSettings(name, path),
                _ => [ReadOtherFile(name, path)],
            };
            foreach (var content in contents) objects.Add(content.Id, content);
        }
        using var stream = File.OpenRead(project.FilePath);
        ReadFwData(stream, objects);
        return new RawProject(objects);
    }

    /// <summary>Reads the text of a .fwdata file.</summary>
    public static RawProject Parse(string fwData)
    {
        var objects = new Dictionary<string, RawObject>();
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(fwData));
        ReadFwData(stream, objects);
        return new RawProject(objects);
    }

    private static void ReadFwData(Stream stream, Dictionary<string, RawObject> objects)
    {
        using var reader = XmlReader.Create(stream);
        reader.MoveToContent();
        Expect(reader.Name == "languageproject", reader.Name);
        objects.Add(ProjectClass, SimpleObject(ProjectClass, ProjectClass, [("ModelVersion", reader.GetAttribute("version")!)]));
        reader.Read();
        while (reader.NodeType != XmlNodeType.EndElement)
        {
            if (reader.NodeType != XmlNodeType.Element)
            {
                Expect(reader.NodeType is XmlNodeType.Whitespace or XmlNodeType.SignificantWhitespace && !reader.EOF, reader.NodeType.ToString());
                reader.Read();
                continue;
            }
            // Leaves the reader on the node after the element
            var element = (XElement)XNode.ReadFrom(reader);
            if (element.Name == "rt")
            {
                var obj = RawObject.Read(element);
                objects.Add(obj.Id, obj);
            }
            else
            {
                Expect(element.Name == "AdditionalFields", element.Name.LocalName);
                foreach (var field in element.Elements())
                {
                    var id = $"{CustomFieldClass} {field.Attribute("class")!.Value} {field.Attribute("name")!.Value}";
                    objects.Add(id, SimpleObject(id, CustomFieldClass, field.Attributes().Select(a => (a.Name.LocalName, a.Value))));
                }
            }
        }
        foreach (var obj in objects.Values.Where(o => o.Class is "LexSense" or "CmTranslation" or "MoStemAllomorph" or "MoAffixAllomorph" or "CmPossibility").ToArray()) objects[obj.Id] = obj.Complete(objects);

        static void Expect(bool expected, string found)
        {
            if (!expected) throw new InvalidDataException($"The comparison doesn't know '{found}' in a .fwdata file");
        }
    }

    // One property for each element on the second level, such as identity/language
    private static RawObject ReadWritingSystem(string name, string path)
    {
        var parts = new Dictionary<PropertyPart, XElement>();
        var file = XElement.Load(path);
        // The only font is the default, marked or not. FieldWorks doesn't mark it when it converts an old file.
        if (file.Descendants().Where(e => e.Name.LocalName == "font").ToArray() is [var font] && font.Attribute("types") is null) font.SetAttributeValue("types", "default");
        foreach (var section in file.Elements().GroupBy(e => e.Name.LocalName))
        {
            foreach (var elements in section.SelectMany(e => e.Elements()).GroupBy(e => $"{section.Key}/{e.Name.LocalName}"))
                parts.Add(new(elements.Key), new XElement("Values", elements));
        }
        return new RawObject(name, WritingSystemClass, null, parts, new Dictionary<string, string[]>());
    }

    // liblcm writes the whole file again when one writing system changes, in another order, so compare each writing system by itself
    private static RawObject[] ReadSharedSettings(string name, string path)
    {
        var settings = XElement.Load(path);
        var writingSystems = settings.Elements("WritingSystems").Elements("WritingSystem")
            .Select(ws => SettingsObject($"{name} {ws.Attribute("id")!.Value}", ws.Elements()));
        return [SettingsObject(name, settings.Elements().Where(e => e.Name != "WritingSystems")), .. writingSystems];

        static RawObject SettingsObject(string id, IEnumerable<XElement> values) =>
            new(id, SharedSettingsClass, null, values.GroupBy(e => e.Name.LocalName)
                .ToDictionary(e => new PropertyPart(e.Key), e => new XElement("Values", e)), new Dictionary<string, string[]>());
    }

    private static RawObject ReadOtherFile(string name, string path)
    {
        using var stream = File.OpenRead(path);
        return SimpleObject(name, OtherFileClass, [("Content", Convert.ToHexString(SHA256.HashData(stream)))]);
    }

    private static RawObject SimpleObject(string id, string className, IEnumerable<(string Name, string Value)> properties) =>
        new(id, className, null, properties.ToDictionary(p => new PropertyPart(p.Name), p => new XElement("Uni", p.Value)), new Dictionary<string, string[]>());
}
