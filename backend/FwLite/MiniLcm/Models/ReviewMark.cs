using System.Security.Cryptography;
using System.Text;

namespace MiniLcm.Models;

/// <summary>
/// Says that somebody checked a word, and which changes to it their device had. It is a record of its own beside the entry,
/// because FieldWorks has nothing like it. It is never deleted: without <see cref="Seen"/> the word isn't marked.
/// Read <see cref="EntryReview"/> to know whether a word still counts as reviewed.
/// </summary>
public record ReviewMark : IObjectWithId<ReviewMark>
{
    public Guid Id { get; set; }
    public DateTimeOffset? DeletedAt { get; set; }
    public Guid EntryId { get; set; }
    /// <summary>The commits that had touched the word when it was checked. Null when the mark was taken away,
    /// empty when this app can't read what was seen</summary>
    public Guid[]? Seen { get; set; }
    /// <summary>The commit that set the mark. It counts as seen, because a mark can be in one commit with an edit</summary>
    public Guid CommitId { get; set; }
    public DateTimeOffset ReviewedAt { get; set; }
    public string? AuthorId { get; set; }
    public string? AuthorName { get; set; }

    /// <summary>The same on every device, so that two people who mark one word offline write one record. Never change this</summary>
    public static Guid IdFor(Guid entryId)
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes($"reviewed/{entryId:D}"));
        return new Guid(hash.AsSpan(0, 16), bigEndian: true);
    }

    public Guid[] GetReferences() => [];

    public void RemoveReference(Guid id, DateTimeOffset time)
    {
    }

    public ReviewMark Copy() => this with { Seen = Seen?.ToArray() };
}
