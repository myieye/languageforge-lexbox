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

    public static string Reason(Exception? e) => e switch
    {
        null => "did it",
        ValidationException => "invalid",
        NotFoundException => "not found",
        _ => e.GetType().Name,
    };

    /// <summary>What both may refuse, from what the exception says. Anything else that both refuse is a fault of a step or of both.</summary>
    public static bool IsMeant(Exception refusal) => refusal is ValidationException or NotFoundException;

    /// <summary>The start of the message, which says what kind of reason it is</summary>
    public static string Message(Exception refusal)
    {
        var text = refusal.Message.ReplaceLineEndings(" ").Replace("Validation failed:", "").Replace(" -- ", "");
        text = Changing().Replace(text, "#").Trim();
        return text.Length > 50 ? text[..50] : text;
    }

    [GeneratedRegex(@"\d+|\[\w+\]|[0-9a-f-]{30,}|[A-Z]\w+ (?=must not contain)")]
    private static partial Regex Changing();

    /// <summary>Writes what may differ in the same way, but only where it is as it has to be.</summary>
    public static ProjectSnapshot Comparable(ProjectSnapshot snapshot, bool isFlex)
    {
        var withoutText = snapshot.Entries.Where(e => e.LexemeForm.Values.Concat(e.CitationForm.Values).All(t => string.IsNullOrWhiteSpace(t.Value))).Select(e => e.Id).ToHashSet();
        return snapshot with { Entries = [.. snapshot.Entries.Select(Comparable)] };

        Entry Comparable(Entry entry)
        {
            entry = entry.Copy();
            // A link to an entry without any text has no headword in FwLite, and "(Unknown)" in FieldWorks. The app shows the same for both.
            foreach (var link in entry.Components.Concat(entry.ComplexForms))
            {
                link.ComponentHeadword = Headword(link.ComponentHeadword, link.ComponentEntryId);
                link.ComplexFormHeadword = Headword(link.ComplexFormHeadword, link.ComplexFormEntryId);
            }
            foreach (var link in entry.VariantOf.Concat(entry.Variants))
            {
                link.VariantHeadword = Headword(link.VariantHeadword, link.VariantEntryId);
                link.MainHeadword = Headword(link.MainHeadword, link.MainEntryId);
            }
            // FieldWorks keeps the semantic domains of a sense as a collection without an order, and lists them differently after one was taken away. FwLite's order is the one they came in, see TwinRun.
            foreach (var sense in entry.Senses) sense.SemanticDomains = [.. sense.SemanticDomains.OrderBy(d => d.Id)];
            // Proposed: the same for the translations of an example (TranslationsOC)
            foreach (var example in entry.Senses.SelectMany(s => s.ExampleSentences)) example.Translations = [.. example.Translations.OrderBy(t => t.Id)];
            return entry;
        }

        string? Headword(string? text, Guid entry) => withoutText.Contains(entry) && text == (isFlex ? Entry.UnknownHeadword : null) ? "no headword" : text;
    }

    /// <summary>What plans made in one part of the project, without what is empty, and with the names that the plan uses</summary>
    public static string Print(ProjectSnapshot snapshot, string part)
    {
        var json = SnapshotComparison.ToJson(typeof(ProjectSnapshot).GetProperty(part)!.GetValue(snapshot));
        var lines = json is JsonArray array ? array.Where(item => TwinObjects.Name(item!["Id"]!.GetValue<Guid>()) is not null).OrderBy(item => item!["Id"]!.ToString()) : Enumerable.Repeat(json, 1);
        return AnyId().Replace(string.Join("\n  ", lines.Select(item => WithoutEmpty(item)?.ToJsonString(PrintOptions))), id => TwinObjects.Name(Guid.Parse(id.Value)) ?? id.Value);
    }

    private static JsonNode? WithoutEmpty(JsonNode? node)
    {
        switch (node)
        {
            // Nearly every entry is in it
            case JsonObject item when item["IsMain"]?.GetValue<bool>() == true:
                return "main";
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
