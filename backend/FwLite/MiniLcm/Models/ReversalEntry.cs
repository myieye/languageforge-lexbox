namespace MiniLcm.Models;

/// <summary>Lab prototype, never ships. A reversal entry that holds the ids of its senses (model A).</summary>
public record ReversalEntry : IObjectWithId<ReversalEntry>
{
    public Guid Id { get; set; }
    public DateTimeOffset? DeletedAt { get; set; }
    public string WritingSystem { get; set; } = "";
    public Guid? ParentId { get; set; }
    public double Order { get; set; }
    public MultiString Form { get; set; } = new();
    public Guid? PartOfSpeechId { get; set; }
    public List<Guid> SenseIds { get; set; } = [];

    /// <summary>
    /// Lab switch: the sense ids aren't references, so Harmony leaves the id of a deleted sense in the list and
    /// every reader has to skip it.
    /// </summary>
    public bool KeepsDeletedSenses { get; set; }

    public Guid[] GetReferences() =>
        [..ParentId is { } parent ? [parent] : Array.Empty<Guid>(), ..KeepsDeletedSenses ? [] : SenseIds];

    public void RemoveReference(Guid id, DateTimeOffset time)
    {
        // as in FieldWorks: subentries go with their parent, but an entry without senses stays
        if (ParentId == id) DeletedAt = time;
        else SenseIds = [..SenseIds.Where(s => s != id)];
    }

    public ReversalEntry Copy() => this with { Form = Form.Copy(), SenseIds = [..SenseIds] };
}
