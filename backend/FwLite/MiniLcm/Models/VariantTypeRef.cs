namespace MiniLcm.Models;

/// <summary>One of the variant types on a <see cref="Variant"/>.</summary>
public class VariantTypeRef
{
    /// <summary>The id of the <see cref="VariantType"/>, which holds the name</summary>
    public virtual required Guid Id { get; set; }

    public VariantTypeRef Copy()
    {
        return new VariantTypeRef { Id = Id };
    }
}
