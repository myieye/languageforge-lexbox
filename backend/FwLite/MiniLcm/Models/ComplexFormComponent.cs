using System.Diagnostics;
using System.Text.Json.Serialization;
using MiniLcm.Attributes;

namespace MiniLcm.Models;

public record ComplexFormComponent : IObjectWithId<ComplexFormComponent>, IOrderable
{
    public static ComplexFormComponent FromEntries(Entry complexFormEntry,
        Entry componentEntry,
        Guid? componentSenseId = null)
    {
        if (componentEntry.Id == default) throw new ArgumentException("componentEntry.Id is empty");
        if (complexFormEntry.Id == default) throw new ArgumentException("complexFormEntry.Id is empty");
        return new ComplexFormComponent
        {
            Id = Guid.NewGuid(),
            ComplexFormEntryId = complexFormEntry.Id,
            ComplexFormHeadword = complexFormEntry.Headword(),
            ComponentEntryId = componentEntry.Id,
            ComponentHeadword = componentEntry.Headword(),
            ComponentSenseId = componentSenseId,
        };
    }

    private Guid _id;
    [MiniLcmInternal]
    public Guid Id
    {
        get
        {
            Debug.Assert(_id != Guid.Empty, "Id is not set and should not be used");
            return _id;
        }
        set
        {
            _id = value;
        }
    }

    [MiniLcmInternal]
    public Guid? MaybeId => _id == Guid.Empty ? null : _id;

    // The order property applies to the component NOT the complex form. Complex forms are sorted alphabetically in FieldWorks.
    [MiniLcmInternal]
    public double Order { get; set; }
    /// <summary>Another delete keeps the time of the first one, see <see cref="Entry.DeletedAt"/></summary>
    public DateTimeOffset? DeletedAt { get; set => field = value is null ? null : field ?? value; }
    public virtual required Guid ComplexFormEntryId { get; set; }
    public string? ComplexFormHeadword { get; set; }
    public virtual required Guid ComponentEntryId { get; set; }
    public virtual Guid? ComponentSenseId { get; set; } = null;
    public string? ComponentHeadword { get; set; }

    /// <summary>
    /// CRDT projects only: the <see cref="ComponentEntryId"/> the link had before it was changed because the sense moved,
    /// null when that never happened. Only kept in snapshots, for replaying history. It isn't part of the API.
    /// </summary>
    [JsonInclude, JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    internal Guid? FollowedSenseFrom { get; set; }

    /// <summary>
    /// CRDT projects only: a merge deleted this link, because it would have linked an entry to itself or repeated another link.
    /// It still has the ends it had, so that undoing the merge can bring it back. Also set on a link that repeated another one
    /// when it was added, because that one may only be there through a merge.
    /// </summary>
    [JsonInclude, JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    internal bool DroppedByMerge { get; set; }

    /// <summary>
    /// LAB PROTOTYPE (lab-notes/stored-formats/03-attack.md), not for release: the FieldWorks entry reference this link is in.
    /// Null means "not said": the link is in the reference that every device works out for itself.
    /// </summary>
    [JsonInclude, JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    internal Guid? RefId { get; set; }

    /// <summary>LAB PROTOTYPE: whether FieldWorks shows the complex form under this component. Null means "not said"</summary>
    [JsonInclude, JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    internal bool? ShowUnder { get; set; }

    public Guid[] GetReferences()
    {
        Span<Guid> senseId = (ComponentSenseId.HasValue ? [ComponentSenseId.Value] : []);
        return
        [
            ComplexFormEntryId,
            ComponentEntryId,
            ..senseId
        ];
    }

    public void RemoveReference(Guid id, DateTimeOffset time)
    {
        if (ComponentEntryId == id || ComplexFormEntryId == id || ComponentSenseId == id)
            DeletedAt = time;
    }

    public ComplexFormComponent Copy()
    {
        return new ComplexFormComponent
        {
            Id = _id,
            Order = Order,
            ComplexFormEntryId = ComplexFormEntryId,
            ComplexFormHeadword = ComplexFormHeadword,
            ComponentEntryId = ComponentEntryId,
            ComponentHeadword = ComponentHeadword,
            ComponentSenseId = ComponentSenseId,
            DeletedAt = DeletedAt,
            FollowedSenseFrom = FollowedSenseFrom,
            DroppedByMerge = DroppedByMerge,
            RefId = RefId,
            ShowUnder = ShowUnder,
        };
    }

    public override string ToString()
    {
        return
            $"{nameof(Order)}: {Order}, {nameof(DeletedAt)}: {DeletedAt}, {nameof(ComplexFormEntryId)}: {ComplexFormEntryId}, {nameof(ComplexFormHeadword)}: {ComplexFormHeadword}, {nameof(ComponentEntryId)}: {ComponentEntryId}, {nameof(ComponentSenseId)}: {ComponentSenseId}, {nameof(ComponentHeadword)}: {ComponentHeadword}";
    }
}
