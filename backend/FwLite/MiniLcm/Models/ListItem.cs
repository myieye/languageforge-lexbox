namespace MiniLcm.Models;

/// <summary>
/// An item of a FieldWorks list that a custom field takes its values from. FieldWorks owns these: only the sync writes them.
/// Items of lists that FW Lite has as objects of their own (parts of speech, semantic domains, publications...) are those objects, not these
/// </summary>
public record ListItem : IPossibility, IObjectWithId<ListItem>
{
    /// <summary>FieldWorks's own</summary>
    public virtual Guid Id { get; set; }
    public Guid ListId { get; set; }
    /// <summary>Null at the top of the list</summary>
    public Guid? ParentId { get; set; }
    public virtual required MultiString Name { get; set; }
    public MultiString Abbreviation { get; set; } = [];
    public DateTimeOffset? DeletedAt { get; set; }

    public Guid[] GetReferences() => ParentId is { } parent ? [parent] : [];

    public void RemoveReference(Guid id, DateTimeOffset time)
    {
        if (ParentId == id) ParentId = null;
    }

    public ListItem Copy() => this with { Name = Name.Copy(), Abbreviation = Abbreviation.Copy() };
}
