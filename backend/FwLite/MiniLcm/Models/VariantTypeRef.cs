namespace MiniLcm.Models;

/// <summary>One of the ordered variant types on a <see cref="Variant"/>.</summary>
public class VariantTypeRef : IOrderable
{
    /// <summary>The id of the <see cref="VariantType"/>, which holds the name</summary>
    public virtual required Guid Id { get; set; }
    public double Order { get; set; }

    public VariantTypeRef Copy()
    {
        return new VariantTypeRef { Id = Id, Order = Order };
    }

    /// <summary>Order first, then id, so every client sorts equal orders alike</summary>
    public static readonly Comparer<VariantTypeRef> ByOrder = Comparer<VariantTypeRef>.Create((a, b) =>
        a.Order.CompareTo(b.Order) is var order and not 0 ? order : a.Id.CompareTo(b.Id));
}
