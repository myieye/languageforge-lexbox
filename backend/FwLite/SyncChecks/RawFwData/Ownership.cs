namespace SyncChecks.RawFwData;

/// <summary>
/// A .fwdata file states ownership twice: each object names its owner, and the owner lists what it owns.
/// FLEx treats an object as broken data when the two don't agree.
/// </summary>
public static class Ownership
{
    /// <summary>The ids of objects that are wrong in <paramref name="result"/> and weren't yet in <paramref name="before"/>.</summary>
    public static IEnumerable<string> FindNewBreaks(RawProject before, RawProject result) => FindBreaks(result).Except(FindBreaks(before));

    private static IEnumerable<string> FindBreaks(RawProject project)
    {
        var owners = project.Objects.Values
            .SelectMany(owner => owner.OwnedObjects.Values.SelectMany(ids => ids), (owner, id) => (owner.Id, OwnedId: id))
            .ToLookup(o => o.OwnedId, o => o.Id);
        var unlisted = project.Objects.Values.Where(o => o.OwnerId is not null && !owners.Contains(o.Id)).Select(o => o.Id);
        var listedWrong = owners.Where(o => o.Count() > 1 || project.Objects.GetValueOrDefault(o.Key)?.OwnerId != o.Single()).Select(o => o.Key);
        return unlisted.Concat(listedWrong);
    }
}
