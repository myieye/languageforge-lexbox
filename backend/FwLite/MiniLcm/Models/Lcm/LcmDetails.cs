using System.Collections.Concurrent;
using System.Reflection;
using System.Text.Json.Serialization;

namespace MiniLcm.Models.Lcm;

/// <summary>The field of the LCM class that a property holds. The property's type says what kind of field it is.</summary>
[AttributeUsage(AttributeTargets.Property)]
public class LcmFieldAttribute(string name) : Attribute
{
    public string Name => name;
    /// <summary>For a Guid that isn't a reference to an object.</summary>
    public bool IsValue { get; init; }
}

/// <summary>A field that FW Lite has too. The property is only used when FW Lite's value isn't the same.</summary>
[AttributeUsage(AttributeTargets.Property)]
public class InFwLiteAttribute : Attribute;

/// <summary>The LCM class with the custom fields that the <see cref="CustomFields"/> property holds.</summary>
[AttributeUsage(AttributeTargets.Class)]
public class LcmCustomFieldsAttribute(string className, CustomFieldEntityType entityType) : Attribute
{
    public string ClassName => className;
    public CustomFieldEntityType EntityType => entityType;
}

/// <summary>
/// The fields of a FLEx object. Null means empty, so an empty text, an empty list, a zero and a false are never stored. For a
/// field that FW Lite has too (<see cref="InFwLiteAttribute"/>), null means that FW Lite's value is the one.
/// </summary>
public abstract record LcmDetails
{
    private static readonly ConcurrentDictionary<Type, PropertyInfo[]> ReferenceProperties = new();

    /// <summary>
    /// The properties of fields that are empty in FLEx, although FW Lite has a value. Everything FW Lite has goes to FLEx when
    /// liblcm opens the project, so this is only for what can't.
    /// </summary>
    public List<string>? EmptyFields { get; init; }

    /// <summary>For changing properties of the copy. The values must not be changed themselves.</summary>
    public LcmDetails ShallowCopy() => this with { };

    /// <summary>Also copies the values.</summary>
    public LcmDetails DeepCopy()
    {
        var copy = this with { };
        var properties = ReferenceProperties.GetOrAdd(GetType(), type =>
            [.. type.GetProperties().Where(p => p.CanWrite && !p.PropertyType.IsValueType && p.PropertyType != typeof(string))]);
        foreach (var property in properties)
        {
            if (property.GetValue(this) is { } value) property.SetValue(copy, CopyValue(value));
        }
        return copy;
    }

    private static object CopyValue(object value) => value switch
    {
        MultiString text => text.Copy(),
        RichMultiString text => text.Copy(),
        RichString text => text.Copy(),
        List<Guid> ids => new List<Guid>(ids),
        List<string> names => new List<string>(names),
        CustomFieldDate date => date with { },
        List<LcmReference> items => items.ConvertAll(item => item with { }),
        CustomFields fields => fields.Copy(),
        _ => throw new NotSupportedException($"{value.GetType().Name} can't be copied"),
    };
}

/// <summary>
/// What FLEx has of a sense (LexSense). Null in a project that liblcm doesn't open straight from CRDT, and for a sense that liblcm doesn't have
/// yet. See backend/FwLite/LcmStore/README.md.
/// </summary>
[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
[LcmCustomFields("LexSense", CustomFieldEntityType.Sense)]
public record SenseDetails : LcmDetails
{
    /// <summary>
    /// The sense this one is a subsense of. Null for a sense of the entry itself. <see cref="Sense.Order"/> is the place among
    /// all the senses of the entry.
    /// </summary>
    public Guid? ParentSenseId { get; init; }
    [InFwLite, LcmField("Gloss")]
    public MultiString? Gloss { get; init; }
    [InFwLite, LcmField("Definition")]
    public RichMultiString? Definition { get; init; }
    [InFwLite, LcmField("SemanticDomains")]
    public List<Guid>? SemanticDomainIds { get; init; }
    /// <summary>The <see cref="GrammaticalInfo"/>, which other senses of the entry can have too.</summary>
    [LcmField("MorphoSyntaxAnalysis")]
    public Guid? GrammaticalInfoId { get; init; }
    [LcmField("Exemplar")]
    public RichMultiString? Exemplar { get; init; }
    [LcmField("ScientificName")]
    public RichString? ScientificName { get; init; }
    [LcmField("Restrictions")]
    public RichMultiString? Restrictions { get; init; }
    [LcmField("EncyclopedicInfo")]
    public RichMultiString? EncyclopedicInfo { get; init; }
    [LcmField("UsageNote")]
    public RichMultiString? UsageNote { get; init; }
    [LcmField("GeneralNote")]
    public RichMultiString? GeneralNote { get; init; }
    [LcmField("AnthroNote")]
    public RichMultiString? AnthropologyNote { get; init; }
    [LcmField("DiscourseNote")]
    public RichMultiString? DiscourseNote { get; init; }
    [LcmField("GrammarNote")]
    public RichMultiString? GrammarNote { get; init; }
    [LcmField("PhonologyNote")]
    public RichMultiString? PhonologyNote { get; init; }
    [LcmField("SemanticsNote")]
    public RichMultiString? SemanticsNote { get; init; }
    [LcmField("SocioLinguisticsNote")]
    public RichMultiString? SociolinguisticsNote { get; init; }
    [LcmField("Bibliography")]
    public RichMultiString? Bibliography { get; init; }
    [LcmField("Source")]
    public RichString? Source { get; init; }
    [LcmField("UsageTypes")]
    public List<Guid>? UsageTypeIds { get; init; }
    [LcmField("DialectLabels")]
    public List<LcmReference>? DialectLabels { get; init; }
    [LcmField("DomainTypes")]
    public List<Guid>? DomainTypeIds { get; init; }
    [LcmField("SenseType")]
    public Guid? SenseTypeId { get; init; }
    [LcmField("Status")]
    public Guid? StatusId { get; init; }
    [LcmField("AnthroCodes")]
    public List<Guid>? AnthropologyCodeIds { get; init; }
    [LcmField("ThesaurusItems")]
    public List<Guid>? ThesaurusItemIds { get; init; }
    [LcmField("Appendixes")]
    public List<Guid>? AppendixIds { get; init; }
    /// <summary>The publications that leave this sense out.</summary>
    [LcmField("DoNotPublishIn")]
    public List<Guid>? DoNotPublishInIds { get; init; }
    [LcmField("ImportResidue")]
    public RichString? ImportResidue { get; init; }
    [LcmField("LiftResidue")]
    public string? LiftResidue { get; init; }
    public CustomFields? CustomFields { get; init; }
}

/// <summary>
/// What FLEx has of an entry (LexEntry). Null in a project that liblcm doesn't open straight from CRDT, and for an entry that
/// liblcm doesn't have yet. Its forms, etymologies and so on are entities of their own.
/// </summary>
[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
[LcmCustomFields("LexEntry", CustomFieldEntityType.Entry)]
public record EntryDetails : LcmDetails
{
    [InFwLite, LcmField("CitationForm")]
    public MultiString? CitationForm { get; init; }
    [InFwLite, LcmField("LiteralMeaning")]
    public RichMultiString? LiteralMeaning { get; init; }
    [InFwLite, LcmField("Comment")]
    public RichMultiString? Note { get; init; }
    [InFwLite, LcmField("HomographNumber")]
    public int? HomographNumber { get; init; }
    /// <summary>In UTC.</summary>
    [LcmField("DateCreated")]
    public DateTime? DateCreated { get; init; }
    /// <summary>In UTC.</summary>
    [LcmField("DateModified")]
    public DateTime? DateModified { get; init; }
    [LcmField("SummaryDefinition")]
    public RichMultiString? SummaryDefinition { get; init; }
    [LcmField("Restrictions")]
    public RichMultiString? Restrictions { get; init; }
    [LcmField("Bibliography")]
    public RichMultiString? Bibliography { get; init; }
    [LcmField("MainEntriesOrSenses")]
    public List<LcmReference>? MainEntriesOrSenses { get; init; }
    [LcmField("DialectLabels")]
    public List<LcmReference>? DialectLabels { get; init; }
    [LcmField("DoNotUseForParsing")]
    public bool? DoNotUseForParsing { get; init; }
    [LcmField("DoNotShowMainEntryIn")]
    public List<Guid>? DoNotShowMainEntryInIds { get; init; }
    /// <summary>The publications that leave this entry out, so all but the ones in <see cref="Entry.PublishIn"/>.</summary>
    [LcmField("DoNotPublishIn")]
    public List<Guid>? DoNotPublishInIds { get; init; }
    [LcmField("ImportResidue")]
    public RichString? ImportResidue { get; init; }
    [LcmField("LiftResidue")]
    public string? LiftResidue { get; init; }
    public CustomFields? CustomFields { get; init; }
}

/// <summary>The fields of an <see cref="Allomorph"/>. Which ones it can have depends on its class.</summary>
[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
[LcmCustomFields("MoForm", CustomFieldEntityType.Allomorph)]
public record AllomorphDetails : LcmDetails
{
    [InFwLite, LcmField("Form")]
    public MultiString? Form { get; init; }
    [LcmField("MorphType")]
    public Guid? MorphTypeId { get; init; }
    [LcmField("IsAbstract")]
    public bool? IsAbstract { get; init; }
    [LcmField("PhoneEnv")]
    public List<Guid>? EnvironmentIds { get; init; }
    [LcmField("StemName")]
    public Guid? StemNameId { get; init; }
    [LcmField("InflectionClasses")]
    public List<Guid>? InflectionClassIds { get; init; }
    [LcmField("MsEnvPartOfSpeech")]
    public Guid? EnvironmentPartOfSpeechId { get; init; }
    [LcmField("Position")]
    public List<LcmReference>? Position { get; init; }
    [LcmField("LiftResidue")]
    public string? LiftResidue { get; init; }
    public CustomFields? CustomFields { get; init; }
}

/// <summary>The fields of an <see cref="EntryReference"/>.</summary>
[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
public record EntryReferenceDetails : LcmDetails
{
    /// <summary>What it is: 0 for a variant, 1 for a complex form.</summary>
    [LcmField("RefType")]
    public int? RefType { get; init; }
    /// <summary>Entries and senses.</summary>
    [LcmField("ComponentLexemes")]
    public List<LcmReference>? Components { get; init; }
    /// <summary>Those the complex form is shown under.</summary>
    [LcmField("PrimaryLexemes")]
    public List<LcmReference>? PrimaryComponents { get; init; }
    [LcmField("ShowComplexFormsIn")]
    public List<LcmReference>? ShowComplexFormsIn { get; init; }
    [LcmField("ComplexEntryTypes")]
    public List<LcmReference>? ComplexFormTypes { get; init; }
    [LcmField("VariantEntryTypes")]
    public List<LcmReference>? VariantTypes { get; init; }
    [LcmField("HideMinorEntry")]
    public int? HideMinorEntry { get; init; }
    [LcmField("Summary")]
    public RichMultiString? Summary { get; init; }
    [LcmField("LiftResidue")]
    public string? LiftResidue { get; init; }
}

/// <summary>The fields of a <see cref="ReversalIndex"/>.</summary>
[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
public record ReversalIndexDetails : LcmDetails
{
    [LcmField("WritingSystem")]
    public string? WritingSystem { get; init; }
    [LcmField("Name")]
    public MultiString? Name { get; init; }
    [LcmField("Description")]
    public RichMultiString? Description { get; init; }
    /// <summary>In UTC.</summary>
    [LcmField("DateCreated")]
    public DateTime? DateCreated { get; init; }
    /// <summary>In UTC.</summary>
    [LcmField("DateModified")]
    public DateTime? DateModified { get; init; }
}
