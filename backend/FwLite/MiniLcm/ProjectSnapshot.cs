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
    CustomFieldDefinition[]? CustomFieldDefinitions = null)
{
    public static ProjectSnapshot Empty { get; } = new([], [], [], [], [], [], new WritingSystems());
}
