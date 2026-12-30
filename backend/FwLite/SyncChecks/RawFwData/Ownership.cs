using SyncChecks.Checks;

namespace SyncChecks.RawFwData;

/// <summary>
/// A .fwdata file states ownership twice: each object names its owner, and the owner lists what it owns.
/// FLEx treats an object as broken data when the two don't agree.
/// It also expects the grammatical info of a sense in the entry of that sense. Its repair tool deletes info that no sense of its own entry uses.
/// </summary>
public static class Ownership
{
    public const string InfoOfAnotherEntry = "LexSense.MorphoSyntaxAnalysis (of another entry)";

    /// <summary>What is wrong in <paramref name="result"/> and wasn't yet in <paramref name="before"/>, with one finding for each object.</summary>
    public static IEnumerable<Finding> FindNewBreaks(RawProject before, RawProject result) =>
    [
        .. FindBreaks(result).Except(FindBreaks(before)).Select(id => Broken(result.Objects.GetValueOrDefault(id)?.Class ?? "(missing object)")),
        .. FindSensesWithInfoOfAnotherEntry(result).Except(FindSensesWithInfoOfAnotherEntry(before)).Select(_ => Broken(InfoOfAnotherEntry)),
    ];

    private static Finding Broken(string subject) => new(FindingKind.BrokenOwnership, subject);

    private static IEnumerable<string> FindBreaks(RawProject project)
    {
        var owners = project.Objects.Values
            .SelectMany(owner => owner.OwnedObjects.Values.SelectMany(ids => ids), (owner, id) => (owner.Id, OwnedId: id))
            .ToLookup(o => o.OwnedId, o => o.Id);
        var unlisted = project.Objects.Values.Where(o => o.OwnerId is not null && !owners.Contains(o.Id)).Select(o => o.Id);
        var listedWrong = owners.Where(o => o.Count() > 1 || project.Objects.GetValueOrDefault(o.Key)?.OwnerId != o.Single()).Select(o => o.Key);
        return unlisted.Concat(listedWrong);
    }

    private static IEnumerable<string> FindSensesWithInfoOfAnotherEntry(RawProject project) =>
        from sense in project.Objects.Values
        where sense.Class == "LexSense"
        let info = sense.Parts.GetValueOrDefault(new("MorphoSyntaxAnalysis"))?.Element("objsur")?.Attribute("guid")!.Value
        where info is not null && project.Objects.GetValueOrDefault(info)?.OwnerId != EntryOf(sense, project)
        select sense.Id;

    // A subsense belongs to a sense
    private static string? EntryOf(RawObject sense, RawProject project)
    {
        var owner = sense.OwnerId;
        while (owner is not null && project.Objects.GetValueOrDefault(owner) is { Class: "LexSense" } parent) owner = parent.OwnerId;
        return owner;
    }
}
