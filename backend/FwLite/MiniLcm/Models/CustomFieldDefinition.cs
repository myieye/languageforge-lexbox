using System.Text;
using System.Text.Json.Serialization;
using UUIDNext;

namespace MiniLcm.Models;

/// <summary>
/// A custom field of the project. FieldWorks owns these: only the sync and the import write them.
/// Class, type and writing system choice are kept the way FieldWorks writes them, not as a closed list,
/// so that a value from a newer version doesn't stop an older one.
/// </summary>
public record CustomFieldDefinition : IObjectWithId<CustomFieldDefinition>
{
    /// <summary>Stored in every project through <see cref="MakeId"/>, so it can never change</summary>
    private static readonly Guid IdNamespace = new("01103c21-34e1-43c8-a8d4-11285c06f23a");

    /// <summary>See <see cref="MakeId"/></summary>
    public virtual Guid Id { get; set; }
    public DateTimeOffset? DeletedAt { get; set; }
    /// <summary>One of <see cref="CustomFieldClass"/></summary>
    public required string Class { get; set; }
    /// <summary>As in the .fwdata file, for example GenDate or RC. See <see cref="CustomFieldType"/> for the text types</summary>
    public required string Type { get; set; }
    /// <summary>FieldWorks's internal name. A rename there only changes the label</summary>
    public required string Name { get; set; }
    public required string Label { get; set; }
    public string? Help { get; set; }
    /// <summary>FieldWorks's number for the choice of writing systems, for example -1 for the first analysis one</summary>
    public int WsSelector { get; set; }
    /// <summary>
    /// FieldWorks's name of the class that the values are, for example CmPossibility for list items or StText for paragraphs.
    /// Null for values that aren't objects, or that can be objects of any class
    /// </summary>
    public string? DestinationClass { get; set; }
    /// <summary>
    /// FieldWorks's id of the list that the values are from. The list isn't stored here, and may be gone in FieldWorks.
    /// It can change: a field remade with another list is still the same field, see <see cref="MakeId"/>
    /// </summary>
    public Guid? ListId { get; set; }
    /// <summary>
    /// False: the values are only in FieldWorks. True only once a sync has brought them here,
    /// so an empty value is really empty.
    /// </summary>
    public bool ValuesAreSynced { get; set; }

    [JsonIgnore]
    public bool IsText => Type is CustomFieldType.SingleText or CustomFieldType.PlainMultiText or CustomFieldType.RichMultiText;

    [JsonIgnore]
    public bool IsNumber => Type is CustomFieldType.Integer or CustomFieldType.GenDate;

    /// <summary>Without a list the values could be any object</summary>
    [JsonIgnore]
    public bool HasItems => IsSingleItem || Type is CustomFieldType.Items && ListId is not null;

    [JsonIgnore]
    public bool IsSingleItem => Type is CustomFieldType.SingleItem && ListId is not null;

    /// <summary>
    /// The same on every device and in FieldWorks projects opened directly. A field deleted and remade with the same name
    /// and type has the same id, one of another type or class doesn't.
    /// The name is normalized to NFC. UUIDNext does that too, but the ids may not depend on what a library happens to do
    /// </summary>
    public static Guid MakeId(string @class, string type, string name) =>
        Uuid.NewNameBased(IdNamespace, $"{@class}/{type}/{name.Normalize(NormalizationForm.FormC)}");

    public Guid[] GetReferences() => [];

    public void RemoveReference(Guid id, DateTimeOffset time)
    {
    }

    public CustomFieldDefinition Copy() => this with { };
}

/// <summary>FieldWorks's names of the classes that FieldWorks Lite knows custom fields of</summary>
public static class CustomFieldClass
{
    public const string Entry = "LexEntry";
    public const string Sense = "LexSense";
    public const string ExampleSentence = "LexExampleSentence";

    public static string Of<T>() where T : IHasCustomFields => Of(typeof(T));

    public static string Of(IHasCustomFields obj) => Of(obj.GetType());

    private static string Of(Type type)
    {
        if (type == typeof(Entry)) return Entry;
        if (type == typeof(Sense)) return Sense;
        if (type == typeof(ExampleSentence)) return ExampleSentence;
        throw new NotSupportedException($"{type.Name} has no custom fields");
    }
}

/// <summary>The types FieldWorks shows as single-line text</summary>
public static class CustomFieldType
{
    /// <summary>One formatted text, in any writing system</summary>
    public const string SingleText = "String";
    /// <summary>Plain text per writing system</summary>
    public const string PlainMultiText = "MultiUnicode";
    /// <summary>Formatted text per writing system. FieldWorks's dialog can't create it</summary>
    public const string RichMultiText = "MultiString";
    /// <summary>A whole number</summary>
    public const string Integer = "Integer";
    /// <summary>A date that can be approximate or incomplete, see <see cref="GenDateNumber"/></summary>
    public const string GenDate = "GenDate";
    public const string SingleItem = "RA";
    /// <summary>In no order: FieldWorks keeps a set</summary>
    public const string Items = "RC";
}
