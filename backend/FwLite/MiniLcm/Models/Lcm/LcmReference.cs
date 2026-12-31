using System.Text.Json.Serialization;
using UUIDNext;

namespace MiniLcm.Models.Lcm;

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum LcmFieldKind
{
    Atomic,
    Sequence,
    Collection,
}

/// <summary>Where an object is owned. The owner doesn't list the objects it owns, so moving one is a single change.</summary>
public record LcmOwner(Guid ObjectId, string Field, LcmFieldKind Kind, double Order);

/// <param name="Target">The id of the FLEx object.</param>
/// <param name="Order">Only means something in a sequence.</param>
/// <param name="Occurrence">Tells the items apart when a sequence has the same target more than once.</param>
public record LcmReference(
    Guid Target,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] double Order = 0,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] int Occurrence = 0);

public record LcmReferences(LcmFieldKind Kind, List<LcmReference> Items);
