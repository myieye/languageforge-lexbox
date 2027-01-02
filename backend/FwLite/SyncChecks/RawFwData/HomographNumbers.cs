namespace SyncChecks.RawFwData;

/// <summary>
/// The numbers of the homographs in a project, by liblcm's rule: 1, 2, 3 and so on for words with the same headword in the writing system that FLEx numbers by
/// and a morph type of the same order. A word without a homograph or without a headword has 0.
/// </summary>
public class HomographNumbers
{
    private readonly IReadOnlyDictionary<string, RawObject> _objects;
    private readonly string _writingSystem;
    private readonly ILookup<(string Headword, string Order), RawObject> _groups;

    public HomographNumbers(IReadOnlyDictionary<string, RawObject> objects)
    {
        _objects = objects;
        var project = objects.Values.FirstOrDefault(o => o.Class == "LangProject");
        _writingSystem = project?.Value("HomographWs") is { Length: > 0 } ws ? ws : project?.Value("CurVernWss").Split(' ')[0] ?? "";
        _groups = objects.Values.Where(o => o.Class == "LexEntry").ToLookup(KeyOf);
    }

    /// <summary>Whether the entry had a wrong number and has the right one now, with the homographs still in the same order.</summary>
    public static bool IsCorrected(HomographNumbers before, HomographNumbers after, string entryId)
    {
        var group = after.GroupOf(entryId);
        if (before.AreRight(before.GroupOf(entryId)) || !after.AreRight(group)) return false;
        var earlier = group.Where(e => before._objects.ContainsKey(e.Id)).OrderBy(NumberOf).Select(e => NumberOf(before._objects[e.Id])).ToArray();
        return earlier.SequenceEqual(earlier.Order());
    }

    /// <summary>Whether the entry and its homographs have the numbers that they should have</summary>
    public bool IsRight(string entryId) => AreRight(GroupOf(entryId));

    private RawObject[] GroupOf(string entryId) =>
        _objects[entryId] is var entry && KeyOf(entry) is { Headword: not "" } key ? [.. _groups[key]] : [entry];

    private bool AreRight(RawObject[] group) =>
        group.Length == 1 ? NumberOf(group[0]) == 0 : group.Select(NumberOf).Order().SequenceEqual(Enumerable.Range(1, group.Length));

    private static int NumberOf(RawObject entry) => int.TryParse(entry.Value("HomographNumber"), out var number) ? number : 0;

    private (string Headword, string Order) KeyOf(RawObject entry)
    {
        var form = entry.OwnedObjects.GetValueOrDefault("LexemeForm") is [var id] ? _objects.GetValueOrDefault(id) : null;
        var headword = entry.Text("CitationForm", _writingSystem) is { Length: > 0 } citation ? citation : form?.Text("Form", _writingSystem) ?? "";
        var morphType = form?.References("MorphType") is [var type] ? _objects.GetValueOrDefault(type) : null;
        return (headword, morphType?.Value("SecondaryOrder") is { Length: > 0 } order ? order : "0");
    }
}
