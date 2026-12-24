namespace MiniLcm.Models;

/// <summary>
/// Experiment, never to be merged. One generic record of extra information that points at an entry, sense or example:
/// a review state, a note on the source, an attachment. Its id is made from subject, kind and key, so two devices
/// that write the same slot write the same record.
/// </summary>
public record Annotation : IObjectWithId<Annotation>
{
    public Guid Id { get; set; }
    public DateTimeOffset? DeletedAt { get; set; }
    public Guid SubjectId { get; set; }
    public SubjectType SubjectType { get; set; }
    /// <summary>Free text, so that a newer app can add a kind without a new change type</summary>
    public required string Kind { get; set; }
    /// <summary>The slot within the kind, such as an attachment's id. Null when a subject has one of this kind</summary>
    public string? Key { get; set; }
    public RichMultiString Text { get; set; } = new();
    public string? Value { get; set; }
    public string? MediaUri { get; set; }
    public string? AuthorId { get; set; }
    /// <summary>Set when it is created. True: deleting the subject deletes this too. False: it stays, and a query hides it</summary>
    public bool DeleteWithSubject { get; set; }

    public static Guid MakeId(Guid subjectId, string kind, string? key = null)
    {
        var bytes = System.Text.Encoding.UTF8.GetBytes($"annotation/{subjectId:N}/{kind}/{key}");
        return new Guid(System.Security.Cryptography.SHA256.HashData(bytes).AsSpan(0, 16));
    }

    public Guid[] GetReferences() => DeleteWithSubject ? [SubjectId] : [];

    public void RemoveReference(Guid id, DateTimeOffset time)
    {
        if (id == SubjectId) DeletedAt = time;
    }

    public Annotation Copy() => this with { Text = Text.Copy() };
}
