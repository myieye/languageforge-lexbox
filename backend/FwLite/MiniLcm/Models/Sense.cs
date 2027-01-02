using System.Text.Json;
using System.Text.Json.Serialization;
using MiniLcm.Attributes;

namespace MiniLcm.Models;

public class Sense : IObjectWithId<Sense>, IOrderable, IHasCustomFields, IMergeable
{
    public virtual Guid Id { get; set; }
    [MiniLcmInternal]
    public double Order { get; set; }
    /// <summary>
    /// Another delete keeps the time of the first one: what was deleted together with something has the same time, and an undo of a merge brings that back.
    /// Whatever brings the object back also ends its merge, so that a later delete is an ordinary one again.
    /// </summary>
    public DateTimeOffset? DeletedAt
    {
        get;
        set
        {
            field = value is null ? null : field ?? value;
            if (value is null) Merged = null;
        }
    }
    [MiniLcmInternal, JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public MergedInto? Merged { get; set; }
    [MiniLcmInternal, JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Dictionary<Guid, Guid[]>? FromMerged { get; set; }
    [MiniLcmInternal, JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Guid[]? MergedHere { get; set; }
    public Guid EntryId { get; set; }
    /// <summary>
    /// The sense this one is a subsense of in FieldWorks, which owns the tree: read-only here.
    /// In LcmCrdt it's a copy from the last sync with FieldWorks, so the parent can be deleted or moved by now.
    /// Use <see cref="SenseNumbers"/> to read the tree. Not in <see cref="GetReferences"/>, because Harmony would clear it when
    /// the parent is deleted, and it couldn't come back with a restored parent.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Guid? ParentSenseId { get; set; }
    public virtual RichMultiString Definition { get; set; } = new();
    public virtual MultiString Gloss { get; set; } = new();

    [JsonConverter(typeof(SensePoSConverter))]
    public virtual PartOfSpeech? PartOfSpeech { get; set; } = null;
    public virtual Guid? PartOfSpeechId { get; set; }
    /// <summary>
    /// References (see <see cref="SemanticDomain.ToReference"/>): read a description from the domain itself.
    /// Senses written by older versions still have it here.
    /// </summary>
    public virtual IList<SemanticDomain> SemanticDomains { get; set; } = [];
    public virtual List<ExampleSentence> ExampleSentences { get; set; } = [];
    public virtual List<Picture> Pictures { get; set; } = [];
    public virtual CustomFieldValues? CustomFields { get; set; }

    public Guid[] GetReferences()
    {
        ReadOnlySpan<Guid> pos = PartOfSpeechId.HasValue ? [PartOfSpeechId.Value] : [];
        return [EntryId, ..pos, ..SemanticDomains.Select(sd => sd.Id), ..CustomFields?.GetReferences() ?? []];
    }

    public void RemoveReference(Guid id, DateTimeOffset time)
    {
        if (id == EntryId)
            DeletedAt = time;
        if (id == PartOfSpeechId)
        {
            PartOfSpeechId = null;
            PartOfSpeech = null;
        }
        SemanticDomains = [..SemanticDomains.Where(sd => sd.Id != id)];
        CustomFields?.RemoveReference(id);
    }

    public Sense Copy()
    {
        return new Sense
        {
            Id = Id,
            EntryId = EntryId,
            ParentSenseId = ParentSenseId,
            Order = Order,
            DeletedAt = DeletedAt,
            Merged = Merged,
            FromMerged = FromMerged?.ToDictionary(item => item.Key, Guid[] (item) => [.. item.Value]),
            MergedHere = MergedHere,
            Definition = Definition.Copy(),
            Gloss = Gloss.Copy(),
            PartOfSpeech = PartOfSpeech?.Copy(),
            PartOfSpeechId = PartOfSpeechId,
            SemanticDomains = [..SemanticDomains.Select(s => s.Copy())],
            ExampleSentences = [..ExampleSentences.Select(s => s.Copy())],
            Pictures = [..Pictures.Select(s => s.Copy())],
            CustomFields = CustomFields?.Copy(),
        };
    }
}

internal class SensePoSConverter : JsonConverter<PartOfSpeech?>
{
    public override PartOfSpeech? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        //PartOfSpeech used to be a string, we can just leave it as null if it's a string since the PartOfSpeechId is what we really care about
        if (reader.TokenType == JsonTokenType.String) return null;
        return JsonSerializer.Deserialize<PartOfSpeech>(ref reader, options);
    }

    public override void Write(Utf8JsonWriter writer, PartOfSpeech? value, JsonSerializerOptions options)
    {
        JsonSerializer.Serialize(writer, value, options);
    }
}
