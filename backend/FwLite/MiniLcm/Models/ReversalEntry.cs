namespace MiniLcm.Models;

/// <summary>
/// An entry of a reversal index: a form in another language that leads to the senses it stands for.
/// The link is stored only here. A sense or an entry never holds the text of its reversal entries.
/// </summary>
/// <remarks>
/// Not an <see cref="IObjectWithId"/> yet: those are stored and synced by CRDT projects, and reversal entries are only
/// read from FieldWorks so far.
/// </remarks>
public record ReversalEntry
{
    public Guid Id { get; set; }

    /// <summary>
    /// The writing system of the index this entry is in, which is what identifies the index.
    /// </summary>
    public required WritingSystemId WritingSystem { get; set; }

    /// <summary>
    /// The reversal entry this one is a subentry of.
    /// </summary>
    public Guid? ParentId { get; set; }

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
    /// </summary>
    public List<Guid> SenseIds { get; set; } = [];
}
