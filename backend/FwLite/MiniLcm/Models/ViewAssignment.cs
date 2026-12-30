namespace MiniLcm.Models;

/// <summary>
/// Which view people get who haven't chosen one themselves. It is never deleted: without <see cref="ViewId"/> nothing is assigned.
/// A record is found by its id, never by listing them: one with another id is for somebody that this version doesn't know.
/// </summary>
public record ViewAssignment : IObjectWithId<ViewAssignment>
{
    /// <summary>The record for everyone in the project. The same on every device, so that two managers who set it offline write one record. Never change this</summary>
    public static readonly Guid EveryoneId = new("7a82333b-75cd-41cc-ace5-1a9652551cb8");

    public Guid Id { get; set; }
    public DateTimeOffset? DeletedAt { get; set; }
    /// <summary>
    /// The id of a <see cref="CustomView"/> or the name of a <see cref="ViewBase"/> for the view that comes with the app.
    /// It can name a view that was deleted or that this version doesn't have. Then it counts as null.
    /// </summary>
    public string? ViewId { get; set; }

    // Not a reference: the rule above covers deleted views, so replaying needs no rule of its own
    public Guid[] GetReferences() => [];

    public void RemoveReference(Guid id, DateTimeOffset time)
    {
    }

    public ViewAssignment Copy() => this with { };
}
