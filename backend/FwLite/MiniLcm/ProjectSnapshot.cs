using MiniLcm.Models;

namespace MiniLcm;

/// <param name="ReversalEntries">
/// Null means not known: the snapshot is from before reversal entries were synced. Nothing reads it from a stored snapshot yet,
/// because the sync goes one way. It is there so that a sync in both directions can tell on which side an entry changed.
/// </param>
public record ProjectSnapshot(
    Entry[] Entries,
    PartOfSpeech[] PartsOfSpeech,
    Publication[] Publications,
    SemanticDomain[] SemanticDomains,
    ComplexFormType[] ComplexFormTypes,
    MorphType[] MorphTypes,
    WritingSystems WritingSystems,
    ReversalEntry[]? ReversalEntries = null)
{
    public static ProjectSnapshot Empty { get; } = new([], [], [], [], [], [], new WritingSystems());
}
