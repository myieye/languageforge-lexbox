using System.Text.Json.Serialization;

namespace MiniLcm.Models;

/// <summary>
/// One of the forms of an entry: its lexeme form, or an alternate form.
/// FieldWorks gives a form a new id when it changes between a stem and an affix, so don't store the id.
/// </summary>
/// <remarks>Not an <see cref="IObjectWithId"/>, because it is only read from FieldWorks and never stored or synced.</remarks>
public record Allomorph
{
    public Guid Id { get; set; }
    public Guid EntryId { get; set; }
    public bool IsLexemeForm { get; set; }

    /// <summary>
    /// Can be empty, also for a form that isn't an affix process.
    /// </summary>
    public MultiString Form { get; set; } = [];

    /// <summary>
    /// Can differ from the entry's. <see cref="MorphTypeKind.Unknown"/> if the form has none.
    /// </summary>
    public MorphTypeKind MorphType { get; set; }
    public AllomorphKind Kind { get; set; }
    public bool IsAbstract { get; set; }

    /// <summary>
    /// In no particular order, with the positions of an infix. An affix process never has any.
    /// </summary>
    public List<AllomorphEnvironment> Environments { get; set; } = [];
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum AllomorphKind
{
    Stem,
    Affix,
    /// <summary>
    /// A rule that makes the form, so it often has no text.
    /// </summary>
    AffixProcess,
}

public record AllomorphEnvironment
{
    public Guid Id { get; set; }
    /// <summary>Where the form is used, such as "/ _ [V]".</summary>
    public string Text { get; set; } = string.Empty;
    /// <summary>The same in words, if someone gave it a name in FieldWorks.</summary>
    public MultiString Name { get; set; } = [];
}

/// <summary>The only morph type an allomorph can be added with to an entry, or why none can be added.</summary>
public record NewAllomorphType(MorphTypeKind? MorphType, NewAllomorphProblem? Problem);

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum NewAllomorphProblem
{
    NoLexemeForm,
    /// <summary>
    /// A form of the lexeme form's type needs more than a text, or the type isn't known.
    /// </summary>
    MorphType,
    /// <summary>
    /// The lexeme form is only used in certain places, and FieldWorks' parser would prefer the new form there.
    /// </summary>
    LexemeFormHasConditions,
}
