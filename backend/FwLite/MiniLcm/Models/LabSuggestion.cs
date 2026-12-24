using System.Text.Json;
using System.Text.Json.Serialization;

namespace MiniLcm.Models;

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum LabSuggestionStatus
{
    Waiting,
    Approved,
    Declined
}

/// <summary>
/// Experiment, never to be merged. One contributor's waiting work on one entry: the entry as they saw it and
/// as they want it. Deliberately has no references, so deleting the entry doesn't delete the suggestion.
/// </summary>
public record LabSuggestion : IObjectWithId<LabSuggestion>
{
    public Guid Id { get; set; }
    public DateTimeOffset? DeletedAt { get; set; }
    public Guid EntryId { get; set; }
    /// <summary>Null for a new entry.</summary>
    public string? BeforeJson { get; set; }
    /// <summary>Null to suggest deleting the entry.</summary>
    public string? AfterJson { get; set; }
    public string? AuthorId { get; set; }
    public LabSuggestionStatus Status { get; set; }
    public string? DecidedBy { get; set; }

    [JsonIgnore]
    public Entry? Before => BeforeJson is null ? null : JsonSerializer.Deserialize<Entry>(BeforeJson);
    [JsonIgnore]
    public Entry? After => AfterJson is null ? null : JsonSerializer.Deserialize<Entry>(AfterJson);

    public Guid[] GetReferences() => [];
    public void RemoveReference(Guid id, DateTimeOffset time) { }
    public LabSuggestion Copy() => this with { };
}
