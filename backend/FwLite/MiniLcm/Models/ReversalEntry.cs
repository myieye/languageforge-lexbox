using MiniLcm.Attributes;

namespace MiniLcm.Models;

/// <summary>
/// An entry of a reversal index: a form in another language that leads to the senses it stands for.
/// The link is stored only here. A sense or an entry never holds the text of its reversal entries.
/// </summary>
public record ReversalEntry : IObjectWithId<ReversalEntry>, IOrderable
{
    public Guid Id { get; set; }
    public DateTimeOffset? DeletedAt { get; set; }

    /// <summary>
    /// The writing system of the index this entry is in, which is what identifies the index.
    /// </summary>
    public required WritingSystemId WritingSystem { get; set; }

    /// <summary>
    /// The reversal entry this one is a subentry of. Only counts while that entry is alive and in the same index:
    /// a CRDT project keeps the stored id anyway, but readers get null and so see a top-level entry.
    /// </summary>
    public Guid? ParentId { get; set; }

    /// <summary>
    /// The place among the subentries of one parent. Top-level entries have no stored order.
    /// </summary>
    [MiniLcmInternal]
    public double Order { get; set; }

    /// <summary>
    /// Can be empty, and isn't unique within an index.
    /// </summary>
    public MultiString Form { get; set; } = [];

    /// <summary>
    /// Normally from the index's own list, which <see cref="IMiniLcmReadApi.GetPartsOfSpeech"/> doesn't return.
    /// </summary>
    public Guid? PartOfSpeechId { get; set; }

    /// <summary>
    /// Each sense once, in order. Can be empty: an entry outlives the senses it was made for.
    /// A CRDT project also keeps the ids of deleted senses, so that a restored sense has its links again. Readers don't get those.
    /// </summary>
    public List<Guid> SenseIds { get; set; } = [];

    /// <summary>
    /// Empty on purpose: Harmony would clear the parent and the senses when those are deleted.
    /// </summary>
    public Guid[] GetReferences()
    {
        return [];
    }

    public void RemoveReference(Guid id, DateTimeOffset time)
    {
    }

    public ReversalEntry Copy()
    {
        return this with
        {
            Form = Form.Copy(),
            SenseIds = [.. SenseIds],
        };
    }
}
