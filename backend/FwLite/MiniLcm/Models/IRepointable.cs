namespace MiniLcm.Models;

/// <summary>An object that points at an entry or a sense, and has to point at another one when that is merged.</summary>
public interface IRepointable : IObjectWithId
{
    /// <summary>Replaces an id wherever this object has it</summary>
    /// <returns>whether it had the id</returns>
    bool Repoint(Guid fromId, Guid intoId);
}
