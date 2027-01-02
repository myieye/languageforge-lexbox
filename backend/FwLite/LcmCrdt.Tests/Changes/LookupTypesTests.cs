using System.Collections;
using LcmCrdt.Changes.Entries;
using LcmCrdt.Objects;
using MiniLcm.Tests.AutoFakerHelpers;
using SIL.Harmony.Config;
using Soenneker.Utils.AutoBogus;

namespace LcmCrdt.Tests.Changes;

/// <summary>
/// Looking for what links a word names the types of the links. These fail when a type or a reference comes that nobody decided about:
/// one that is forgotten keeps an old headword or the wrong entry, and nothing else tells.
/// </summary>
public class LookupTypesTests
{
    private static readonly AutoFaker Faker = new(AutoFakerDefault.Config);

    /// <summary>These refer to an entry or a sense as a link. Their types have to be in <see cref="EntryLinks.LinkTypes"/></summary>
    private static readonly string[] Links =
    [
        "ComplexFormComponent.ComplexFormEntryId", "ComplexFormComponent.ComponentEntryId", "ComplexFormComponent.ComponentSenseId",
        "Variant.VariantEntryId", "Variant.MainEntryId", "Variant.MainSenseId"
    ];

    /// <summary>These refer to what they are in, or to something other than an entry or a sense</summary>
    private static readonly string[] NoLinks =
    [
        "Sense.EntryId", "ExampleSentence.SenseId", "UserComment.CommentThreadId",
        "Entry.PublishIn", "Entry.ComplexFormTypes", "Sense.PartOfSpeechId", "Sense.SemanticDomains", "Variant.Types",
        "Entry.CustomFields", "Sense.CustomFields", "ExampleSentence.CustomFields"
    ];

    private static Type[] ObjectTypes()
    {
        var config = new HarmonyConfig();
        LcmCrdtKernel.ConfigureCrdt(config);
        return [.. config.ObjectTypes.Where(t => t.IsAssignableTo(typeof(IObjectWithId)))];
    }

    [Fact]
    public void EveryReferenceIsKnown()
    {
        ObjectTypes().SelectMany(References).Should().BeEquivalentTo([.. Links, .. NoLinks],
            "a new reference to an entry or a sense may need its type in EntryLinks.LinkTypes, and a test in LookupControl's histories");
    }

    [Fact]
    public void EveryLinkIsLookedFor() =>
        EntryLinks.LinkTypes.Should().BeEquivalentTo(Links.Select(l => l.Split('.')[0]).Distinct());

    /// <summary>A name stands for exactly one type, so naming it finds what checking the type of every object does</summary>
    [Fact]
    public void NoTypeIsAlsoAnotherOne()
    {
        var types = ObjectTypes();
        types.Select(MiniLcmCrdtAdapter.GetObjectTypeName).Should().OnlyHaveUniqueItems();
        types.Where(t => types.Any(other => other != t && t.IsAssignableTo(other))).Should().BeEmpty();
    }

    private static IEnumerable<string> References(Type type)
    {
        var o = (IObjectWithId)Faker.Generate(type)!;
        if (o is IHasCustomFields withFields) withFields.CustomFields = new() { Texts = { [Guid.NewGuid()] = new() } };
        var properties = type.GetProperties().Where(p => p.Name != nameof(IObjectWithId.Id) && p.GetIndexParameters().Length == 0)
            .Select(p => (p.Name, Type: p.PropertyType, Value: p.GetValue(o))).ToArray();
        properties.Where(p => p.Value is null && (p.Type == typeof(Guid?) || p.Type.GetMethod(nameof(IObjectWithId.GetReferences)) is not null)).Select(p => p.Name)
            .Should().BeEmpty($"what {type.Name} refers to by these can only be seen when they are set");
        return o.GetReferences().Select(id => $"{type.Name}.{properties.FirstOrDefault(p => Ids(p.Value).Contains(id)).Name ?? "something else"}").Distinct();
    }

    private static Guid[] Ids(object? value) => value switch
    {
        Guid id => [id],
        string => [],
        IEnumerable items => [.. items.Cast<object?>().SelectMany(item => item is Guid ? Ids(item) : Ids(item?.GetType().GetProperty("Id")?.GetValue(item)))],
        not null when value.GetType().GetMethod(nameof(IObjectWithId.GetReferences)) is { } inside => (Guid[])inside.Invoke(value, null)!,
        _ => []
    };
}
