using System.Text.Json;
using System.Text.Json.Serialization;
using MiniLcm.Attributes;

namespace MiniLcm.Models;

public class Sense : IObjectWithId<Sense>, IOrderable, IHasCustomFields, IMergeable, IRepointable
{
    public virtual Guid Id { get; set; }
    [MiniLcmInternal]
    public double Order { get; set; }
    /// <summary>Whatever brings the object back also ends the merge, so that a later delete is an ordinary one again</summary>
    public DateTimeOffset? DeletedAt
    {
        get;
        set
        {
            field = value;
            if (value is null) MergedIntoId = MergedInCommitId = null;
        }
    }
    [MiniLcmInternal, JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Guid? MergedIntoId { get; set; }
    [MiniLcmInternal, JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Guid? MergedInCommitId { get; set; }
    public Guid EntryId { get; set; }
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

    public bool Repoint(Guid fromId, Guid intoId)
    {
        if (EntryId != fromId) return false;
        EntryId = intoId;
        return true;
    }

    public Sense Copy()
    {
        return new Sense
        {
            Id = Id,
            EntryId = EntryId,
            Order = Order,
            DeletedAt = DeletedAt,
            MergedIntoId = MergedIntoId,
            MergedInCommitId = MergedInCommitId,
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
