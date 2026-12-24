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

    public static TheoryData<string> SnapshotMembers => [.. typeof(ProjectSnapshot).GetProperties(BindingFlags.Public | BindingFlags.Instance).Select(p => p.Name)];

    [Theory]
    [MemberData(nameof(SnapshotMembers))]
    public void EveryMemberOfASnapshot_IsCompared(string member)
    {
        var property = typeof(ProjectSnapshot).GetProperty(member)!;
        var changed = ProjectSnapshot.Empty with { };
        property.SetValue(changed, property.PropertyType.IsArray ? Array.CreateInstance(property.PropertyType.GetElementType()!, 1) : null);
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
        // Worked out from the id of the example sentence
        notCompared.Should().Equal("ExampleSentence.DefaultFirstTranslationId");
    }

    private static IReadOnlyList<Finding> Compare(ProjectSnapshot x, ProjectSnapshot y) => SnapshotComparison.Compare(FindingKind.DiffersFromImport, x, y);
}
