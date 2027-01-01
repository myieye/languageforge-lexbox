using MiniLcm.Models;

namespace MiniLcm;

/// <param name="CustomFieldDefinitions">Null in a snapshot from before custom fields were synced</param>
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
    VariantType[] VariantTypes,
    CustomFieldDefinition[]? CustomFieldDefinitions = null,
    ReversalEntry[]? ReversalEntries = null)
{
    // Snapshots from before variants have none
    public VariantType[] VariantTypes { get; init; } = VariantTypes ?? [];

    public static ProjectSnapshot Empty { get; } = new([], [], [], [], [], [], new WritingSystems(), []);
}
