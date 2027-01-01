using System.Xml.Linq;
using FwDataMiniLcmBridge;
using SIL.IO;

namespace SyncChecks.Replay;

/// <summary>What one side gets as a whole. The smaller, the closer the two work to each other.</summary>
public enum SplitBy
{
    /// <summary>An entry with everything in it, or an item of a list</summary>
    Entry,
    /// <summary>A single object, so that the sides share entries</summary>
    Object,
    /// <summary>A single field, or the text in one writing system, so that the sides share objects</summary>
    Value,
}

/// <summary>
/// Shares out at random what users made between two commits, as if two people had done it. Nobody touches what the other one does, so together they have to make the later commit.
/// What makes no sense without each other stays together: a new or deleted object and whatever refers to it, and homographs.
/// </summary>
public class SplitWork
{
    private const string Files = "(files)";
    private const string Owner = "(owner)";
    private static readonly string[] WritingSystemLists = ["VernWss", "CurVernWss", "AnalysisWss", "CurAnalysisWss", "CurPronunWss"];

    private readonly SplitBy _by;
    private readonly FwDataProject _before;
    private readonly FwDataProject _after;
    private readonly XElement _old;
    private readonly XElement _new;
    private readonly Dictionary<string, XElement> _oldObjects;
    private readonly Dictionary<string, XElement> _newObjects;
    private readonly Dictionary<string, string> _joined = [];
    private readonly HashSet<string> _first = [];

    /// <summary>How many pieces there were to share out, and how many the first side got</summary>
    public (int All, int First) Pieces { get; }

    /// <param name="before">The project at the earlier commit, and <paramref name="after"/> at the later one, both closed</param>
    public SplitWork(FwDataProject before, FwDataProject after, SplitBy by, int seed)
    {
        (_before, _after, _by) = (before, after, by);
        (_old, _new) = (XElement.Load(before.FilePath, LoadOptions.PreserveWhitespace), XElement.Load(after.FilePath, LoadOptions.PreserveWhitespace));
        _oldObjects = _old.Elements("rt").ToDictionary(Id);
        _newObjects = _new.Elements("rt").ToDictionary(Id);
        StayTogether();
        var random = new Random(seed);
        var pieces = _joined.Keys.Select(Root).Distinct().Order(StringComparer.Ordinal).ToArray();
        foreach (var piece in pieces) if (random.Next(2) == 0) _first.Add(piece);
        Pieces = (pieces.Length, _first.Count);
    }

    private static string Id(XElement obj) => obj.Attribute("guid")!.Value;
    private static string? OwnerOf(XElement? obj) => obj?.Attribute("ownerguid")?.Value;
    private bool IsNewOrDeleted(string id) => _oldObjects.ContainsKey(id) != _newObjects.ContainsKey(id);
    private bool IsMoved(string id) => _oldObjects.TryGetValue(id, out var x) && _newObjects.TryGetValue(id, out var y) && OwnerOf(x) != OwnerOf(y);

    private string Root(string piece)
    {
        var root = piece;
        while (_joined[root] != root) root = _joined[root];
        // Shortens the way for next time
        while (_joined[piece] != root) (_joined[piece], piece) = (root, _joined[piece]);
        return root;
    }

    private void Join(string x, string y)
    {
        _joined.TryAdd(x, x);
        _joined.TryAdd(y, y);
        var (a, b) = (Root(x), Root(y));
        // The same one whatever the order, so that a seed always means the same
        if (a != b) _joined[string.CompareOrdinal(a, b) < 0 ? b : a] = string.CompareOrdinal(a, b) < 0 ? a : b;
    }

    /// <summary>The piece that a field of an object belongs to</summary>
    private string PieceOf(string id, string part)
    {
        if (_by == SplitBy.Entry) return EntryOf(id);
        return _by == SplitBy.Object || IsNewOrDeleted(id) ? id : $"{id} {part}";
    }

    private string EntryOf(string id)
    {
        for (var at = id; at is not null; at = OwnerOf(_newObjects.GetValueOrDefault(at) ?? _oldObjects.GetValueOrDefault(at)))
        {
            if ((_newObjects.GetValueOrDefault(at) ?? _oldObjects.GetValueOrDefault(at))?.Attribute("class")!.Value == "LexEntry") return at;
        }
        return id;
    }

    /// <summary>The fields of an object, and each writing system of a text by itself</summary>
    private static Dictionary<string, XElement> Parts(XElement? obj)
    {
        var parts = new Dictionary<string, XElement>();
        foreach (var field in obj?.Elements() ?? [])
        {
            var name = field.Name == "Custom" ? $"Custom {field.Attribute("name")!.Value}" : field.Name.LocalName;
            if (field.HasElements && field.Elements().All(e => e.Name.LocalName is "AUni" or "AStr")) foreach (var text in field.Elements()) parts[$"{name}|{text.Attribute("ws")!.Value}"] = text;
            else parts[name] = field;
        }
        return parts;
    }

    private void StayTogether()
    {
        var newCodes = Codes(_newObjects).Except(Codes(_oldObjects)).ToHashSet();
        var newCustomFields = CustomFields(_new).Except(CustomFields(_old)).ToHashSet();
        var homographs = new Dictionary<string, string>();
        Join(Files, Files);
        foreach (var id in _oldObjects.Keys.Union(_newObjects.Keys))
        {
            var (x, y) = (_oldObjects.GetValueOrDefault(id), _newObjects.GetValueOrDefault(id));
            if (x is not null && y is not null && XNode.DeepEquals(x, y)) continue;
            if (IsMoved(id)) Join(PieceOf(id, Owner), PieceOf(id, Owner));
            if (IsNewOrDeleted(id)) Join(PieceOf(id, Owner), PieceOf(OwnerOf(x ?? y) is { } owner && IsNewOrDeleted(owner) ? owner : id, Owner));
            var className = (x ?? y)!.Attribute("class")!.Value;
            var (was, now) = (Parts(x), Parts(y));
            foreach (var part in was.Keys.Union(now.Keys))
            {
                var (from, to) = (was.GetValueOrDefault(part), now.GetValueOrDefault(part));
                if (XNode.DeepEquals(from, to)) continue;
                var piece = PieceOf(id, part);
                Join(piece, piece);
                foreach (var reference in new[] { from, to }.OfType<XElement>().SelectMany(e => e.DescendantsAndSelf("objsur")).Select(Id))
                {
                    if (IsNewOrDeleted(reference) || IsMoved(reference)) Join(piece, PieceOf(reference, Owner));
                }
                if (to is not null && to.DescendantsAndSelf().Any(e => e.Attribute("ws") is { } ws && newCodes.Contains(ws.Value))) Join(piece, Files);
                if (part.StartsWith("Custom ") && newCustomFields.Contains($"{className} {part.Split('|')[0]["Custom ".Length..]}")) Join(piece, Files);
                if (className == "LangProject" && WritingSystemLists.Contains(part)) Join(piece, Files);
                // Who gets which number depends on all who have the form
                var text = part.Split('|')[0];
                if (text is "Form" or "CitationForm")
                {
                    foreach (var form in new[] { from, to }.OfType<XElement>()) Join(piece, homographs.TryGetValue(form.Value, out var other) ? other : homographs[form.Value] = piece);
                }
                if (text == "HomographNumber")
                {
                    foreach (var form in FormsOf(x).Concat(FormsOf(y)).Distinct()) Join(piece, homographs.TryGetValue(form, out var other) ? other : homographs[form] = piece);
                }
            }
        }

        static IEnumerable<string> Codes(Dictionary<string, XElement> objects) => objects.Values.Where(o => o.Attribute("class")!.Value == "LangProject")
            .SelectMany(o => WritingSystemLists.Select(list => o.Element(list)?.Value ?? "")).SelectMany(codes => codes.Split(' ', StringSplitOptions.RemoveEmptyEntries)).Select(c => c.Trim());
        static IEnumerable<string> CustomFields(XElement project) => project.Elements("AdditionalFields").Elements().Select(f => $"{f.Attribute("class")!.Value} {f.Attribute("name")!.Value}");
    }

    private IEnumerable<string> FormsOf(XElement? entry)
    {
        if (entry is null) yield break;
        foreach (var text in entry.Elements("CitationForm").Elements()) yield return text.Value;
        foreach (var form in entry.Elements("LexemeForm").Elements("objsur").Select(Id))
        {
            foreach (var version in new[] { _oldObjects.GetValueOrDefault(form), _newObjects.GetValueOrDefault(form) })
                foreach (var text in version?.Elements("Form").Elements() ?? []) yield return text.Value;
        }
    }

    /// <summary>Writes the earlier project with what one side did</summary>
    public void Write(FwDataProject side, bool isFirst)
    {
        var hasFiles = Gets(Files);
        DirectoryHelper.Copy((hasFiles ? _after : _before).ProjectFolder, side.ProjectFolder);
        foreach (var file in Directory.EnumerateFiles(side.ProjectFolder, "*.fwdata*").ToArray()) File.Delete(file);
        var project = new XElement(_old.Name, _old.Attributes(), (hasFiles ? _new : _old).Elements("AdditionalFields"));
        foreach (var id in _oldObjects.Keys.Union(_newObjects.Keys))
        {
            var (x, y) = (_oldObjects.GetValueOrDefault(id), _newObjects.GetValueOrDefault(id));
            if (x is null || y is null)
            {
                if ((Gets(PieceOf(id, Owner)) ? y : x) is { } whole) project.Add(whole);
            }
            else project.Add(XNode.DeepEquals(x, y) ? x : Mix(id, x, y));
        }
        project.Save(side.FilePath);

        bool Gets(string piece) => _joined.ContainsKey(piece) && _first.Contains(Root(piece)) == isFirst;

        XElement Mix(string id, XElement x, XElement y)
        {
            var mixed = new XElement("rt", x.Attributes());
            if (IsMoved(id) && Gets(PieceOf(id, Owner))) mixed.SetAttributeValue("ownerguid", OwnerOf(y));
            var (was, now) = (Parts(x), Parts(y));
            foreach (var part in now.Keys.Union(was.Keys))
            {
                if ((Gets(PieceOf(id, part)) ? now : was).GetValueOrDefault(part) is not { } value) continue;
                if (!part.Contains('|'))
                {
                    mixed.Add(value);
                    continue;
                }
                // The other texts of the field are beside it
                var field = value.Parent!;
                var target = mixed.Elements(field.Name).FirstOrDefault(f => f.Attribute("name")?.Value == field.Attribute("name")?.Value);
                if (target is null) mixed.Add(target = new XElement(field.Name, field.Attributes()));
                target.Add(value);
            }
            return mixed;
        }
    }
}
