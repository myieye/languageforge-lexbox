using System.Collections.Concurrent;
using System.Text;
using System.Xml.Linq;
using SIL.LCModel;

namespace SyncChecks.RawFwData;

/// <summary>In what way two values differ, from the most specific to <see cref="Value"/>.</summary>
public enum Difference
{
    None,
    /// <summary>One is an empty value and the other isn't there at all.</summary>
    EmptyVsMissing,
    /// <summary>The same characters, but composed differently (NFC and NFD).</summary>
    NormalFormOnly,
    WhitespaceOnly,
    /// <summary>The same text with the same formatting, but split into runs at different places, or with empty runs.</summary>
    RunSplitOnly,
    /// <summary>The same text with different formatting or a different writing system.</summary>
    StyleOnly,
    Value,
}

public static class PropertyValue
{
    private static readonly ConcurrentDictionary<(string Class, string Property), bool> Unordered = [];

    /// <summary>
    /// Whether the property is a collection, whose order in the file means nothing.
    /// liblcm's interfaces say so: it ends the names of owning collections in OC and of reference collections in RC.
    /// </summary>
    public static bool IsUnordered(string className, string property) =>
        Unordered.GetOrAdd((className, property), static key =>
        {
            var type = typeof(ILexEntry).Assembly.GetType($"SIL.LCModel.I{key.Class.Split('(')[0]}");
            return type is not null && type.GetInterfaces().Prepend(type)
                .Any(t => t.GetProperty(key.Property + "OC") is not null || t.GetProperty(key.Property + "RC") is not null);
        });

    public static Difference Compare(XElement? x, XElement? y)
    {
        if (ReferenceEquals(x, y)) return Difference.None;
        if (x is null || y is null) return IsEmpty(x) && IsEmpty(y) ? Difference.EmptyVsMissing : Difference.Value;
        if (AreEqual(x, y) || AreSameBoolean(x, y)) return Difference.None;

        var (xRuns, yRuns) = (Runs(x), Runs(y));
        if (xRuns is null || yRuns is null) return Difference.Value;
        if (MergeEqualNeighbours(xRuns).SequenceEqual(MergeEqualNeighbours(yRuns))) return Difference.RunSplitOnly;
        var (xText, yText) = (string.Concat(xRuns.Select(r => r.Text)), string.Concat(yRuns.Select(r => r.Text)));
        if (xText == yText) return Difference.StyleOnly;
        if (xText.Normalize() == yText.Normalize()) return Difference.NormalFormOnly;
        if (WithoutWhitespace(xText) == WithoutWhitespace(yText)) return Difference.WhitespaceOnly;
        return Difference.Value;
    }

    public static bool AreEqual(XElement x, XElement y) =>
        x.Name == y.Name
        && HaveSameAttributes(x, y)
        && (x.HasElements || y.HasElements
            ? x.Elements().Count() == y.Elements().Count() && x.Elements().Zip(y.Elements()).All(e => AreEqual(e.First, e.Second))
            : x.Value == y.Value);

    // liblcm writes True, but its data migrations wrote true
    private static bool AreSameBoolean(XElement x, XElement y) =>
        !x.HasElements && !y.HasElements && bool.TryParse(x.Attribute("val")?.Value, out var xValue) && bool.TryParse(y.Attribute("val")?.Value, out var yValue) && xValue == yValue;

    private static bool IsEmpty(XElement? value) =>
        value is null || (value.Value == "" && value.DescendantsAndSelf().SelectMany(MeaningfulAttributes).All(a => a.Name == "ws") && value.Descendants().All(d => d.Name.LocalName is "Run" or "Str" or "Uni"));

    // Sorting them takes long, and nearly all are in the same order already
    private static bool HaveSameAttributes(XElement x, XElement y) =>
        x.Attributes().Select(a => (a.Name, a.Value)).SequenceEqual(y.Attributes().Select(a => (a.Name, a.Value))) || Attributes(x) == Attributes(y);

    // xml:space only says how to read the file. Some old merges left it without its prefix.
    private static IEnumerable<XAttribute> MeaningfulAttributes(XElement element) =>
        element.Attributes().Where(a => !a.IsNamespaceDeclaration && a.Name.LocalName != "space");

    private static string Attributes(XElement element) =>
        string.Join('\n', MeaningfulAttributes(element).OrderBy(a => a.Name.ToString()).Select(a => $"{a.Name}={a.Value}"));

    // Null for anything that isn't text. Plain text counts as a single run.
    private static List<(string Format, string Text)>? Runs(XElement value) => value.Name.LocalName switch
    {
        "AUni" or "Uni" => [("", value.Value)],
        "AStr" or "Str" => [.. value.Elements("Run").Select(r => (Attributes(r), r.Value))],
        _ when value.Elements().Count() == 1 && !value.HasAttributes => Runs(value.Elements().Single()),
        _ => null,
    };

    // An embedded object or link is a run without text that has its id as an attribute, so only a run without other attributes is really empty
    private static bool IsEmptyRun((string Format, string Text) run) => run.Text == "" && (run.Format == "" || run.Format.StartsWith("ws=") && !run.Format.Contains('\n'));

    private static List<(string Format, string Text)> MergeEqualNeighbours(List<(string Format, string Text)> runs)
    {
        var merged = new List<(string Format, string Text)>();
        foreach (var run in runs.Where(r => !IsEmptyRun(r)))
        {
            if (merged.Count > 0 && merged[^1].Format == run.Format) merged[^1] = (run.Format, merged[^1].Text + run.Text);
            else merged.Add(run);
        }
        return merged;
    }

    private static string WithoutWhitespace(string text) => string.Concat(text.Normalize(NormalizationForm.FormC).Where(c => !char.IsWhiteSpace(c)));
}
