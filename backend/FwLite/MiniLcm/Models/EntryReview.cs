using System.Text.Json.Serialization;

namespace MiniLcm.Models;

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum ReviewState
{
    NotReviewed,
    Reviewed,
    /// <summary>It was reviewed, but the reviewer hadn't seen every change to the word, or that somebody took a mark away</summary>
    ChangedSince,
}

/// <param name="ReviewedAt">Null when it isn't marked, like the author</param>
/// <param name="Seen">What this device had when it loaded the word. Keep it with the word and hand it back unread to <see cref="IMiniLcmWriteApi.MarkReviewed"/></param>
public record EntryReview(
    Guid EntryId,
    ReviewState State,
    DateTimeOffset? ReviewedAt,
    string? AuthorId,
    string? AuthorName,
    Guid[] Seen);

public record EntryWithReview(Entry Entry, EntryReview Review);

/// <param name="Seen"><see cref="EntryReview.Seen"/> from when the word was loaded</param>
public record CheckedEntry(Guid EntryId, Guid[] Seen);
