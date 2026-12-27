namespace MiniLcm.Models;

/// <summary>An object that can be merged into another one of its kind, which deletes it.</summary>
public interface IMergeable : IObjectWithId
{
    /// <summary>Where a deleted object was merged. What is still added to it later goes there. Null as long as the object exists.</summary>
    Guid? MergedIntoId { get; set; }
    /// <summary>
    /// The commit that merged it: only that one also hands over what is stored inside. Its time wouldn't do, two devices can have the same.
    /// </summary>
    Guid? MergedInCommitId { get; set; }
    /// <summary>
    /// Semantic domains, publications and complex form types that this object only has because another one was merged into it.
    /// An undo takes back no others: somebody else can have added the same one meanwhile.
    /// </summary>
    HashSet<Guid>? IdsFromMerges { get; set; }
}
