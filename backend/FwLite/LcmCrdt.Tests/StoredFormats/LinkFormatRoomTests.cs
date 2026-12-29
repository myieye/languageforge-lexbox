using System.Text.Json;
using LcmCrdt.Changes.Entries;

namespace LcmCrdt.Tests.StoredFormats;

/// <summary>
/// Lab tests for the choice of stored formats (lab-notes/stored-formats): can a link between two words later say which
/// FieldWorks entry reference it belongs to, where it stands in it, and where the entry is shown, without converting stored links?
/// The Future* records are prototypes that exist only here.
/// </summary>
public class LinkFormatRoomTests
{
    private static readonly JsonSerializerOptions Options = TestJsonOptions.Harmony();

    private record FutureVariant(Guid Id, Guid VariantEntryId, Guid MainEntryId, Guid? MainSenseId, Guid? RefId, double? Order);
    private record FutureComponent(Guid Id, Guid ComplexFormEntryId, Guid ComponentEntryId, Guid? ComponentSenseId, double Order, Guid? RefId, bool? ShowUnder, bool? ListedIn);

    [Fact]
    public void Prototype_LinksStoredToday_AreReadByLinksThatAlsoNameTheirReference()
    {
        var variant = new Variant { Id = Guid.NewGuid(), VariantEntryId = Guid.NewGuid(), MainEntryId = Guid.NewGuid() };
        var component = new ComplexFormComponent { Id = Guid.NewGuid(), ComplexFormEntryId = Guid.NewGuid(), ComponentEntryId = Guid.NewGuid(), Order = 2 };

        var laterVariant = JsonSerializer.Deserialize<FutureVariant>(JsonSerializer.Serialize(variant, Options), Options)!;
        var laterComponent = JsonSerializer.Deserialize<FutureComponent>(JsonSerializer.Serialize(component, Options), Options)!;

        laterVariant.Should().Be(new FutureVariant(variant.Id, variant.VariantEntryId, variant.MainEntryId, null, null, null),
            "a link without a reference is a reference of its own, which is what it is in FieldWorks when FW Lite made it");
        laterComponent.Should().Be(new FutureComponent(component.Id, component.ComplexFormEntryId, component.ComponentEntryId, null, 2, null, null, null));
    }

    /// <summary>With the reference named on each link, the two FieldWorks shapes of EntryRefShapeTests are told apart again</summary>
    [Fact]
    public void Prototype_WithTheReferenceOnEachLink_OneReferenceWithTwoTargetsDiffersFromTwoReferences()
    {
        var (entry, a, b, sharedRef) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        FutureVariant[] together = [new(Guid.NewGuid(), entry, a, null, sharedRef, 1), new(Guid.NewGuid(), entry, b, null, sharedRef, 2)];
        FutureVariant[] apart = [new(Guid.NewGuid(), entry, a, null, Guid.NewGuid(), 1), new(Guid.NewGuid(), entry, b, null, Guid.NewGuid(), 1)];

        static int[] Shape(FutureVariant[] links) => [.. links.GroupBy(l => l.RefId ?? l.Id).Select(g => g.Count())];

        Shape(together).Should().Equal(2);
        Shape(apart).Should().Equal(1, 1);
    }

    [Fact]
    public void TheChangeThatAddsAVariant_HasNoReferenceToday()
    {
        var change = new AddVariantChange(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());

        JsonSerializer.SerializeToNode(change, Options)!.AsObject().Select(p => p.Key).Should().BeEquivalentTo(
            "$type", "EntityId", "VariantEntryId", "MainEntryId", "MainSenseId", "Types", "HideMinorEntry", "Comment");
    }
}
