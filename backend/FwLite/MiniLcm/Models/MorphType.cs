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
    /// and a circumfix has extra parts. An entry without a morph type (Unknown) has a stem form, so it can become any stem.
    /// Mirrored in the viewer: morph-type-change.ts
    /// </summary>
    public static bool CanChangeTo(this MorphTypeKind from, MorphTypeKind to)
    {
        if (from == to) return true;
        if (from is MorphTypeKind.Circumfix) return false;
        if (to is MorphTypeKind.Unknown or MorphTypeKind.Circumfix) return false;
        return from.IsAffix() == to.IsAffix();
    }

    public static bool IsRoot(this MorphTypeKind kind) => kind is MorphTypeKind.Root or MorphTypeKind.BoundRoot;

    /// <summary>What a root becomes when it gets components</summary>
    public static MorphTypeKind WithoutRoot(this MorphTypeKind kind) => kind switch
    {
        MorphTypeKind.Root => MorphTypeKind.Stem,
        MorphTypeKind.BoundRoot => MorphTypeKind.BoundStem,
        _ => kind,
    };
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
