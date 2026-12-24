using MiniLcm.Models;

namespace MiniLcm;

public record ProjectSnapshot(
    Entry[] Entries,
    PartOfSpeech[] PartsOfSpeech,
    Publication[] Publications,
    SemanticDomain[] SemanticDomains,
    ComplexFormType[] ComplexFormTypes,
    MorphType[] MorphTypes,
    WritingSystems WritingSystems,
    VariantType[] VariantTypes)
{
    // Snapshots from before variants have none
    public VariantType[] VariantTypes { get; init; } = VariantTypes ?? [];

    public static ProjectSnapshot Empty { get; } = new([], [], [], [], [], [], new WritingSystems(), []);
}
