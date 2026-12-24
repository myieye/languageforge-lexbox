namespace MiniLcm.Models;

public record VariantType : IPossibility, IObjectWithId<VariantType>
{
    public virtual Guid Id { get; set; }
    public virtual required MultiString Name { get; set; }

    public DateTimeOffset? DeletedAt { get; set; }

    public Guid[] GetReferences()
    {
        return [];
    }

    public void RemoveReference(Guid id, DateTimeOffset time)
    {
    }

    public VariantType Copy()
    {
        return new VariantType { Id = Id, Name = Name.Copy(), DeletedAt = DeletedAt };
    }

    public VariantTypeRef ToRef(double order = 0)
    {
        return new VariantTypeRef { Id = Id, Order = order };
    }
}
