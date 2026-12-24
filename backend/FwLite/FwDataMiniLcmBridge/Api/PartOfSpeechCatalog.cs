using System.Collections.Frozen;
using System.Xml.Linq;

namespace FwDataMiniLcmBridge.Api;

/// <summary>The parts of speech FieldWorks offers to add, from liblcm's GOLDEtic.xml.</summary>
internal static class PartOfSpeechCatalog
{
    private static readonly Lazy<FrozenDictionary<Guid, string>> SourceIds = new(() =>
    {
        using var stream = typeof(PartOfSpeechCatalog).Assembly.GetManifestResourceStream("GOLDEtic.xml")
            ?? throw new InvalidOperationException("GOLDEtic.xml is not embedded");
        return XDocument.Load(stream).Descendants("item")
            .ToFrozenDictionary(item => (Guid)item.Attribute("guid")!, item => (string)item.Attribute("id")!);
    });

    /// <summary>What FieldWorks stores as CatalogSourceId, or null for an item that isn't in the catalog.</summary>
    public static string? GetSourceId(Guid partOfSpeechId) => SourceIds.Value.GetValueOrDefault(partOfSpeechId);
}
