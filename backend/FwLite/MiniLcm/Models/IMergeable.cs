using System.Text.Json.Serialization;

namespace MiniLcm.Models;

/// <summary>
/// An object that can be merged into another one of its kind, which deletes it. These properties are only in the snapshots of
/// CRDT projects, for replaying history. They aren't part of the API.
/// </summary>
public interface IMergeable : IObjectWithId
{
    /// <summary>Null as long as the object exists</summary>
    MergedInto? Merged { get; set; }

    /// <summary>
    /// The items of its lists (semantic domains, publications, complex form types) that this object only has because others that
    /// have them were merged into it, by item id. Undoing the last of those merges takes the item away again.
    /// </summary>
    Dictionary<Guid, Guid[]>? FromMerged { get; set; }

    /// <summary>What was merged into this object and is still merged</summary>
    Guid[]? MergedHere { get; set; }
}

/// <param name="IntoId">What is still added to the merged object later goes there</param>
/// <param name="CommitId">of the merge. Undoing it also undoes what else the commit did</param>
/// <param name="Moved">What pointed at the merged object, and points at the other one since. Undoing the merge brings it back</param>
/// <param name="IsDeletedToo">Somebody who still saw it has deleted it since</param>
public record MergedInto(Guid IntoId, Guid CommitId, MovedByMerge[] Moved, [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool IsDeletedToo = false);

/// <param name="Order">where it was in the merged object, for what has an order there</param>
/// <param name="IsTarget">of a link: the merged object was the component or main entry, not the complex form or variant</param>
public record MovedByMerge(Guid Id, double? Order = null, bool IsTarget = false)
{
    /// <summary>A link can have both of its ends in one merged object, after another merge</summary>
    public bool IsSameAs(MovedByMerge other) => (Id, IsTarget) == (other.Id, other.IsTarget);
}
