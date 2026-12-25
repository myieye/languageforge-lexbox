namespace MiniLcm.Models;

/// <summary>An object that can be merged into another one of its kind, which deletes it.</summary>
public interface IMergeable : IObjectWithId
{
    /// <summary>Where a deleted object was merged. What is still added to it later goes there. Null as long as the object exists.</summary>
    Guid? MergedIntoId { get; set; }
}
