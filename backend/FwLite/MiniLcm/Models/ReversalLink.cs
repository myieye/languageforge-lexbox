namespace MiniLcm.Models;

/// <summary>Lab prototype, never ships. The link from a reversal entry to a sense as an object of its own (model C).</summary>
public record ReversalLink : IObjectWithId<ReversalLink>
{
    public Guid Id { get; set; }
    public DateTimeOffset? DeletedAt { get; set; }
    public Guid ReversalEntryId { get; set; }
    public Guid SenseId { get; set; }
    public double Order { get; set; }

    public Guid[] GetReferences() => [ReversalEntryId, SenseId];
    public void RemoveReference(Guid id, DateTimeOffset time) => DeletedAt = time;
    public ReversalLink Copy() => this with { };
}
