using MiniLcm.Models;

namespace MiniLcm;

/// <param name="CustomFieldDefinitions">Null in a snapshot from before custom fields were synced</param>
public record ProjectSnapshot(
    Entry[] Entries,
    PartOfSpeech[] PartsOfSpeech,
    Publication[] Publications,
    SemanticDomain[] SemanticDomains,
    ComplexFormType[] ComplexFormTypes,
    MorphType[] MorphTypes,
    WritingSystems WritingSystems,
    VariantType[] VariantTypes)
    CustomFieldDefinition[]? CustomFieldDefinitions = null)
{
    // Snapshots from before variants have none
    public VariantType[] VariantTypes { get; init; } = VariantTypes ?? [];

    public static ProjectSnapshot Empty { get; } = new([], [], [], [], [], [], new WritingSystems(), []);
}
