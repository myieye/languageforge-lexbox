namespace MiniLcm.Models;

/// <summary>One of the variant types on a <see cref="Variant"/>.</summary>
public class VariantTypeRef
{
    /// <summary>"Unspecified Variant": what FLEx gives a variant without a type</summary>
    public static readonly Guid UnspecifiedId = new("3942addb-99fd-43e9-ab7d-99025ceb0d4e");

    /// <summary>The id of the <see cref="VariantType"/>, which holds the name</summary>
    public virtual required Guid Id { get; set; }

    public VariantTypeRef Copy()
    {
        return new VariantTypeRef { Id = Id };
    }

    /// <summary>
    /// The types of two links that become one. "Unspecified" alone stands for no type, so it says nothing beside a real one.
    /// It stays if somebody chose it together with another type.
    /// </summary>
    public static IEnumerable<Guid> Join(Guid[] own, Guid[] other) =>
        own.Length == 0 || (own is [var only] && only == UnspecifiedId && other.Length > 0) ? other
        : other is [var otherOnly] && otherOnly == UnspecifiedId ? own
        : own.Union(other);

    public static List<VariantTypeRef> Join(IEnumerable<VariantTypeRef> own, IEnumerable<VariantTypeRef> other) =>
        [.. Join([.. own.Select(t => t.Id)], [.. other.Select(t => t.Id)]).Select(id => new VariantTypeRef { Id = id })];
}
