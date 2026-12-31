namespace MiniLcm.Models.Lcm;

/// <summary>
/// An object of a FLEx project that FW Lite has no entity for. FW Lite only passes it on. The fields are in
/// <see cref="Details"/>. Only used in a project that liblcm opens straight from CRDT, see backend/FwLite/LcmStore/README.md.
/// </summary>
public interface ILcmEntity : IObjectWithId
{
    new Guid Id { get; set; }
    /// <summary>The id of the FLEx object, which <see cref="IObjectWithId.Id"/> can't be if another entity can have it.</summary>
    Guid ObjectId { get; }
    /// <summary>The class in the LCM model. It never changes.</summary>
    string ClassName { get; set; }
    /// <summary>The FLEx object this one is in. Only a list can be in none.</summary>
    Guid? OwnerId { get; set; }
    string? OwnerField { get; set; }
    LcmFieldKind OwnerKind { get; set; }
    /// <summary>The place among the others in the same field, if that has an order.</summary>
    double OwnerOrder { get; set; }
    LcmDetails Details { get; set; }
}

public abstract class LcmEntity<TSelf, TDetails> : IObjectWithId<TSelf>, ILcmEntity
    where TSelf : LcmEntity<TSelf, TDetails>, new()
    where TDetails : LcmDetails, new()
{
    public Guid Id { get; set; }
    Guid ILcmEntity.ObjectId => Id;
    public string ClassName { get; set; } = "";
    public Guid? OwnerId { get; set; }
    public string? OwnerField { get; set; }
    public LcmFieldKind OwnerKind { get; set; }
    public double OwnerOrder { get; set; }
    public TDetails Details { get; set; } = new();
    LcmDetails ILcmEntity.Details { get => Details; set => Details = (TDetails)value; }
    public DateTimeOffset? DeletedAt { get; set; }

    /// <summary>
    /// None, on purpose. References to something that isn't there any more are left out when liblcm reads the project. When
    /// entries are merged in FLEx, this moves and its old entry is deleted, which must not delete this too.
    /// </summary>
    public Guid[] GetReferences() => [];

    public void RemoveReference(Guid id, DateTimeOffset time)
    {
    }

    public virtual TSelf Copy()
    {
        return new TSelf
        {
            Id = Id,
            ClassName = ClassName,
            OwnerId = OwnerId,
            OwnerField = OwnerField,
            OwnerKind = OwnerKind,
            OwnerOrder = OwnerOrder,
            Details = (TDetails)Details.DeepCopy(),
            DeletedAt = DeletedAt,
        };
    }
}

/// <summary>One of the forms of an entry, a class that FW Lite has no entity for</summary>
public class Allomorph : LcmEntity<Allomorph, AllomorphDetails>;

/// <summary>What an entry is a complex form or a variant of, beside the links</summary>
public class EntryReference : LcmEntity<EntryReference, EntryReferenceDetails>;

public class ReversalIndex : LcmEntity<ReversalIndex, ReversalIndexDetails>;
