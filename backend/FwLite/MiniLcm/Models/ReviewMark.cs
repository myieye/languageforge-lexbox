namespace MiniLcm.Models;

/// <summary>
/// Lab prototype. Says that somebody checked a word, and which changes to it they had seen. A record of its own beside the entry,
/// because FieldWorks doesn't have it. Never deleted: without <see cref="Seen"/> the word isn't marked.
/// </summary>
public record ReviewMark : IObjectWithId<ReviewMark>
{
    public Guid Id { get; set; }
    public DateTimeOffset? DeletedAt { get; set; }
    public Guid EntryId { get; set; }
    /// <summary>The commits that had changed the word when it was checked. Null when the mark was taken away</summary>
    public Guid[]? Seen { get; set; }
    public DateTimeOffset ReviewedAt { get; set; }
    public string? AuthorId { get; set; }
    public string? AuthorName { get; set; }

    /// <summary>The same on every device, so that two people who mark one word offline write one record. Never change this</summary>
    public static Guid IdFor(Guid entryId)
    {
        var bytes = System.Text.Encoding.UTF8.GetBytes($"reviewed/{entryId:D}");
        return new Guid(System.Security.Cryptography.SHA256.HashData(bytes).AsSpan(0, 16), bigEndian: true);
    }

    public Guid[] GetReferences() => [];

    public void RemoveReference(Guid id, DateTimeOffset time)
    {
    }

    public ReviewMark Copy() => this with { Seen = Seen?.ToArray() };
}
