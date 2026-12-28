using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using SIL.Harmony.Changes;
using SIL.Harmony.Core;

namespace LcmCrdt.Changes.Merging;

/// <summary>
/// Reads changes inside a change. Harmony needs their type first, but Postgres sorts the properties, the shortest name first.
/// The server puts the type of a change itself back in front, and knows nothing of the ones inside.
/// </summary>
internal class EditsJsonConverter : JsonConverter<IChange[]>
{
    public override IChange[] Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
        [.. (JsonNode.Parse(ref reader) as JsonArray ?? throw new JsonException("Expected an array")).Select(edit => ReadEdit(edit, options))];

    private static IChange ReadEdit(JsonNode? node, JsonSerializerOptions options)
    {
        if (node is not JsonObject edit || !edit.Remove(CrdtConstants.ChangeDiscriminatorProperty, out var type)) throw new JsonException("Expected a change with a type");
        edit.Insert(0, CrdtConstants.ChangeDiscriminatorProperty, type);
        return edit.Deserialize<IChange>(options)!;
    }

    public override void Write(Utf8JsonWriter writer, IChange[] value, JsonSerializerOptions options)
    {
        writer.WriteStartArray();
        foreach (var edit in value) JsonSerializer.Serialize(writer, edit, options);
        writer.WriteEndArray();
    }
}
