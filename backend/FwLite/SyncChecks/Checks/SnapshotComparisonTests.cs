using System.Collections;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;
using MiniLcm;
using MiniLcm.Models;

namespace SyncChecks.Checks;

public class SnapshotComparisonTests
{
    private static ProjectSnapshot WithEntry(Entry entry) => ProjectSnapshot.Empty with { Entries = [entry] };

    private static readonly Entry Entry = new()
    {
        Id = Guid.NewGuid(),
        Senses = [new() { Id = Guid.NewGuid(), Gloss = { ["en"] = "a" } }, new() { Id = Guid.NewGuid() }],
    };

    [Fact]
    public void Copies_AreEqual() => Compare(WithEntry(Entry), WithEntry(Entry.Copy())).Should().BeEmpty();

    [Fact]
    public void ChangedText_IsFoundByPath()
    {
        var changed = Entry.Copy();
        changed.Senses[0].Gloss["en"] = "b";
        Compare(WithEntry(Entry), WithEntry(changed)).Should().Equal(new Finding(FindingKind.DiffersFromImport, "Entries.Senses.Gloss"));
    }

    [Fact]
    public void MissingAndReorderedObjects_AreFound()
    {
        Compare(WithEntry(Entry), ProjectSnapshot.Empty).Should().Equal(new Finding(FindingKind.DiffersFromImport, "Entries (missing)"));
        Compare(ProjectSnapshot.Empty, WithEntry(Entry)).Should().Equal(new Finding(FindingKind.DiffersFromImport, "Entries (extra)"));
        var reordered = Entry.Copy();
        reordered.Senses.Reverse();
        Compare(WithEntry(Entry), WithEntry(reordered)).Should().Equal(new Finding(FindingKind.DiffersFromImport, "Entries.Senses (order)"));
    }

    [Fact]
    public void CustomTexts_AreCompared()
    {
        var field = Guid.NewGuid();
        var (known, changed, unknown, none) = (Entry.Copy(), Entry.Copy(), Entry.Copy(), Entry.Copy());
        none.CustomFields = new();
        known.CustomFields = new() { Texts = { [field] = new() { ["en"] = new RichString("a", "en") } } };
        changed.CustomFields = new() { Texts = { [field] = new() { ["en"] = new RichString("b", "en") } } };

        Compare(WithEntry(known), WithEntry(changed)).Should().NotBeEmpty();
        Compare(WithEntry(known), WithEntry(unknown)).Should().NotBeEmpty();
        Compare(WithEntry(unknown), WithEntry(known)).Should().NotBeEmpty();
        Compare(WithEntry(none), WithEntry(unknown)).Should().NotBeEmpty();
        Compare(WithEntry(unknown), WithEntry(none)).Should().BeEmpty("an edit that says nothing about custom texts sets none");
        SnapshotComparison.CompareWithEarlier(FindingKind.DiffersFromImport, SnapshotComparison.ToFullJson(WithEntry(unknown)), WithEntry(known))
            .Should().BeEmpty("an older release didn't know them");
        SnapshotComparison.CompareWithEarlier(FindingKind.DiffersFromImport, SnapshotComparison.ToFullJson(WithEntry(known)), WithEntry(unknown))
            .Should().NotBeEmpty("a FwLite project that no longer has its custom texts lost them");
    }

    [Fact]
    public void Publications_MayBeInAnyOrder()
    {
        var entry = Entry.Copy();
        entry.PublishIn = [new() { Id = Guid.NewGuid() }, new() { Id = Guid.NewGuid() }];
        var reordered = entry.Copy();
        reordered.PublishIn.Reverse();
        Compare(WithEntry(entry), WithEntry(reordered)).Should().BeEmpty();
        reordered.PublishIn.RemoveAt(0);
        Compare(WithEntry(entry), WithEntry(reordered)).Should().Equal(new Finding(FindingKind.DiffersFromImport, "Entries.PublishIn (missing)"));
    }

    private static ProjectSnapshot WithDomain(SemanticDomain domain, SemanticDomain heldBySense)
    {
        var entry = Entry.Copy();
        entry.Senses[0].SemanticDomains = [heldBySense];
        return WithEntry(entry) with { SemanticDomains = [domain] };
    }

    private static readonly SemanticDomain Domain = new()
    {
        Id = Guid.NewGuid(), Name = { ["en"] = "Sky" }, Abbreviation = { ["en"] = "1.1" }, Code = "1.1", Description = { ["en"] = new RichString("described", "en") },
    };

    private static SemanticDomain Changed(SemanticDomain domain, Action<SemanticDomain> change)
    {
        var changed = domain.Copy();
        change(changed);
        return changed;
    }

    [Fact]
    public void ADescriptionThatAnOlderVersionCopiedOntoASense_IsNoDifference()
    {
        Compare(WithDomain(Domain, Domain), WithDomain(Domain, Domain.ToReference())).Should().BeEmpty();
        Compare(WithDomain(Domain, Domain.ToReference()), WithDomain(Domain, Domain)).Should().BeEmpty();
    }

    [Fact]
    public void AnyOtherDifferenceInASemanticDomainOfASense_IsFound()
    {
        var expected = WithDomain(Domain, Domain.ToReference());
        Finds(d => d.Description["en"] = new RichString("something else", "en"), "Description");
        Finds(d => d.Description["en"] = new RichString("described", "fr"), "Description");
        Finds(d => d.Name["en"] = "Sea", "Name");
        Finds(d => d.Abbreviation["en"] = "1.2", "Abbreviation");
        Finds(d => d.Code = "1.2", "Code");
        Compare(expected, WithDomain(Domain, Changed(Domain, d => d.Id = Guid.NewGuid()))).Select(f => f.Subject)
            .Should().Equal("Entries.Senses.SemanticDomains (missing)", "Entries.Senses.SemanticDomains (extra)");

        void Finds(Action<SemanticDomain> change, string property) =>
            Compare(expected, WithDomain(Domain, Changed(Domain, change))).Should().Equal(new Finding(FindingKind.DiffersFromImport, $"Entries.Senses.SemanticDomains.{property}"));
    }

    [Fact]
    public void ALostOrChangedDescriptionOfTheSemanticDomainItself_IsFound()
    {
        foreach (var other in new[] { Domain.ToReference(), Changed(Domain, d => d.Description["en"] = new RichString("changed", "en")) })
            Compare(WithDomain(Domain, Domain.ToReference()), WithDomain(other, other.ToReference()))
                .Should().Equal(new Finding(FindingKind.DiffersFromImport, "SemanticDomains.Description"));
    }

    public static TheoryData<string> SnapshotMembers => [.. typeof(ProjectSnapshot).GetProperties(BindingFlags.Public | BindingFlags.Instance).Select(p => p.Name)];

    [Theory]
    [MemberData(nameof(SnapshotMembers))]
    public void EveryMemberOfASnapshot_IsCompared(string member)
    {
        var property = typeof(ProjectSnapshot).GetProperty(member)!;
        var changed = ProjectSnapshot.Empty with { };
        property.SetValue(changed, property.PropertyType.IsArray ? Array.CreateInstance(property.PropertyType.GetElementType()!, 1)
            : property.PropertyType == typeof(LexemeFormRecord) ? new LexemeFormRecord([], [], [])
            : null);
        Compare(ProjectSnapshot.Empty, changed).Should().ContainSingle().Which.Subject.Should().StartWith(member);
    }

    [Fact]
    public void EveryPropertyOfTheModel_IsComparedOrIgnoredWithAReason()
    {
        var notCompared = new List<string>();
        var types = new Queue<Type>([typeof(ProjectSnapshot)]);
        var seen = new HashSet<Type>();
        while (types.TryDequeue(out var type))
        {
            if (type.IsArray) type = type.GetElementType()!;
            foreach (var argument in type.GetGenericArguments()) types.Enqueue(argument);
            // A type with a converter of its own, like the text types, is written as a whole
            if (!seen.Add(type) || type.Assembly != typeof(Entry).Assembly || type.IsEnum || type.IsAssignableTo(typeof(IEnumerable))
                || type.GetCustomAttribute<JsonConverterAttribute>() is not null) continue;

            var written = JsonSerializerOptions.Default.GetTypeInfo(type).Properties.Where(p => p.Get is not null).Select(p => p.Name).ToHashSet();
            foreach (var property in type.GetProperties(BindingFlags.Public | BindingFlags.Instance))
            {
                types.Enqueue(property.PropertyType);
                if (!written.Contains(property.Name)) notCompared.Add($"{type.Name}.{property.Name}");
            }
        }
        seen.Should().Contain([typeof(Entry), typeof(Sense), typeof(ExampleSentence), typeof(Picture), typeof(WritingSystem)]);
        // Worked out from the id of the example sentence, and from the type of the field
        notCompared.Should().BeEquivalentTo("ExampleSentence.DefaultFirstTranslationId", "CustomFieldDefinition.IsText");
    }

    private static IReadOnlyList<Finding> Compare(ProjectSnapshot x, ProjectSnapshot y) => SnapshotComparison.Compare(FindingKind.DiffersFromImport, x, y);
}
