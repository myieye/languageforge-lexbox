using System.Text.Json.Serialization;

namespace MiniLcm.Models;

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum MorphTypeKind
{
    Unknown,
    BoundRoot,
    BoundStem,
    Circumfix,
    Clitic,
    Enclitic,
    Infix,
    Particle,
    Prefix,
    Proclitic,
    Root,
    Simulfix,
    Stem,
    Suffix,
    Suprafix,
    InfixingInterfix,
    PrefixingInterfix,
    SuffixingInterfix,
    Phrase,
    DiscontiguousPhrase,
}

public static class MorphTypeKindExtensions
{
    /// <summary>
    /// FieldWorks stores affixes and everything else (stems) as different kinds of object
    /// </summary>
    public static bool IsAffix(this MorphTypeKind kind)
    {
        return kind switch
        {
            MorphTypeKind.Circumfix => true,
            MorphTypeKind.Infix => true,
            MorphTypeKind.Prefix => true,
            MorphTypeKind.Simulfix => true,
            MorphTypeKind.Suffix => true,
            MorphTypeKind.Suprafix => true,
            MorphTypeKind.InfixingInterfix => true,
            MorphTypeKind.PrefixingInterfix => true,
            MorphTypeKind.SuffixingInterfix => true,
            _ => false,
        };
    }

    /// <summary>
    /// Whether an existing entry's morph type can change without FieldWorks losing data.
    /// Between stems and affixes FieldWorks replaces the form and its grammatical info,
    /// a circumfix has extra parts, and Unknown can stand for a project's own morph type.
    /// Mirrored in the viewer: morph-type-change.ts
    /// </summary>
    public static bool CanChangeTo(this MorphTypeKind from, MorphTypeKind to)
    {
        if (from == to) return true;
        if (from is MorphTypeKind.Unknown or MorphTypeKind.Circumfix) return false;
        if (to is MorphTypeKind.Unknown or MorphTypeKind.Circumfix) return false;
        return from.IsAffix() == to.IsAffix();
    }

    /// <summary>
    /// The morph types an allomorph can be added with to an entry of this type. Only what needs no more than a text:
    /// infixes need a position, and FieldWorks refuses a circumfix that isn't a lexeme form.
    /// Mirrored in the viewer: allomorph-types.ts
    /// </summary>
    public static MorphTypeKind[] AllomorphTypes(this MorphTypeKind entryType, bool hasComponents)
    {
        MorphTypeKind[] stems = [MorphTypeKind.Stem, MorphTypeKind.BoundStem];
        return entryType switch
        {
            // FieldWorks turns the roots of a complex form into stems
            MorphTypeKind.Root or MorphTypeKind.BoundRoot or MorphTypeKind.Stem or MorphTypeKind.BoundStem =>
                hasComponents ? stems : [.. stems, MorphTypeKind.Root, MorphTypeKind.BoundRoot],
            MorphTypeKind.Circumfix => [MorphTypeKind.Prefix, MorphTypeKind.Suffix],
            MorphTypeKind.Prefix or MorphTypeKind.Suffix
                or MorphTypeKind.Particle or MorphTypeKind.Phrase
                or MorphTypeKind.Clitic or MorphTypeKind.Enclitic or MorphTypeKind.Proclitic => [entryType],
            _ => [],
        };
    }

    public static bool IsRoot(this MorphTypeKind kind) => kind is MorphTypeKind.Root or MorphTypeKind.BoundRoot;
}

public class MorphType : IPossibility, IObjectWithId<MorphType>
{
    public virtual Guid Id { get; set; }
    public virtual required MorphTypeKind Kind { get; set; }
    public virtual MultiString Name { get; set; } = [];
    public virtual MultiString Abbreviation { get; set; } = [];
    public virtual RichMultiString Description { get; set; } = [];
    public virtual string? Prefix { get; set; }
    public virtual string? Postfix { get; set; }
    public virtual int SecondaryOrder { get; set; }

    public DateTimeOffset? DeletedAt { get; set; }

    public Guid[] GetReferences()
    {
        return [];
    }

    public void RemoveReference(Guid id, DateTimeOffset time)
    {
    }

    public MorphType Copy()
    {
        return new MorphType
        {
            Id = Id,
            Kind = Kind,
            Name = Name.Copy(),
            Abbreviation = Abbreviation.Copy(),
            Description = Description.Copy(),
            Prefix = Prefix,
            Postfix = Postfix,
            SecondaryOrder = SecondaryOrder,
            DeletedAt = DeletedAt,
        };
    }
}

/// <summary>
/// A morph type and how many entries in the project are of that type.
/// </summary>
public record MorphTypeWithEntryCount(MorphType MorphType, int EntryCount);
