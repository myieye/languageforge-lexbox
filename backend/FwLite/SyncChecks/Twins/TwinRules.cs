using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using FluentValidation;
using MiniLcm.Exceptions;
using MiniLcm.Models;
using SyncChecks.Checks;

namespace SyncChecks.Twins;

/// <summary>All differences between the two projects that are allowed, each with its reason. What <see cref="SnapshotComparison"/> leaves out is listed there.</summary>
public static partial class TwinRules
{
    private static readonly JsonSerializerOptions PrintOptions = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    /// <summary>Null if both refused for the same kind of reason</summary>
    public static string? Refused(Exception? flex, Exception? fwLite)
    {
        var (x, y) = (Reason(flex), Reason(fwLite));
        return x == y ? null : $"FieldWorks {x}, FwLite {y}";
    }

    private static string Reason(Exception? e) => e switch
    {
        null => "did it",
        ValidationException => "invalid",
        NotFoundException => "not found",
        _ => e.GetType().Name,
    };

    public static ProjectSnapshot Comparable(ProjectSnapshot snapshot) => snapshot;

    /// <summary>The entries, without what is empty, and with the names that the plan uses</summary>
    public static string Print(ProjectSnapshot snapshot)
    {
        var json = (JsonArray)SnapshotComparison.ToJson(snapshot.Entries.OrderBy(e => e.Id))!;
        var lines = json.Select(entry => WithoutEmpty(entry)!.ToJsonString(PrintOptions));
        return AnyId().Replace(string.Join("\n  ", lines), id => TwinObjects.Name(Guid.Parse(id.Value)) ?? id.Value);
    }

    private static JsonNode? WithoutEmpty(JsonNode? node)
    {
        switch (node)
        {
            case JsonObject obj:
                var full = new JsonObject();
                foreach (var (name, value) in obj) if (WithoutEmpty(value) is { } kept) full[name] = kept;
                return full.Count == 0 ? null : full;
            case JsonArray array:
                return array.Count == 0 ? null : new JsonArray([.. array.Select(WithoutEmpty)]);
            case JsonValue value when value.ToString() is "" or "0" or "false" && value.GetValueKind() != JsonValueKind.String:
                return null;
            default:
                return node?.DeepClone();
        }
    }

    [GeneratedRegex("[0-9a-f]{8}(-[0-9a-f]{4}){3}-[0-9a-f]{12}")]
    private static partial Regex AnyId();
}
