using System.Reflection;
using MiniLcm.Exceptions;
using MiniLcm.SyncHelpers;

namespace MiniLcm.Tests;

public class ReplacedValuesTests
{
    private static readonly Entry Base = new()
    {
        Id = Guid.NewGuid(),
        CustomFields = new(),
        Senses =
        [
            new()
            {
                Id = Guid.NewGuid(),
                CustomFields = new(),
                Pictures = [new() { Id = Guid.NewGuid(), MediaUri = new(Guid.NewGuid(), "test") }],
                ExampleSentences = [new() { Id = Guid.NewGuid(), CustomFields = new(), Translations = [new() { Id = Guid.NewGuid() }] }],
            },
        ],
    };

    private static readonly Dictionary<Type, Func<Entry, object>> Objects = new()
    {
        [typeof(Entry)] = e => e,
        [typeof(Sense)] = e => e.Senses[0],
        [typeof(Picture)] = e => e.Senses[0].Pictures[0],
        [typeof(ExampleSentence)] = e => e.Senses[0].ExampleSentences[0],
        [typeof(Translation)] = e => e.Senses[0].ExampleSentences[0].Translations[0],
    };

    /// <summary>By reflection, so that a new field can't be forgotten</summary>
    public static TheoryData<Type, string> Fields()
    {
        var data = new TheoryData<Type, string>();
        foreach (var type in Objects.Keys)
        foreach (var property in type.GetProperties().Where(p => p.CanWrite && IsValue(p.PropertyType)))
            data.Add(type, property.Name);
        return data;
    }

    private static readonly Guid FieldId = Guid.NewGuid();
    private static bool IsValue(Type type) => type == typeof(MultiString) || type == typeof(RichMultiString)
        || type == typeof(RichString) || type == typeof(CustomFieldValues) || type == typeof(MorphTypeKind);

    [Theory]
    [MemberData(nameof(Fields))]
    public void NoticesEveryField(Type type, string field)
    {
        var (own, theirs) = (With(type, field, 1), With(type, field, 2));
        FluentActions.Invoking(() => ReplacedValues.ThrowIfAny(Base, own, theirs)).Should().Throw<ChangedMeanwhileException>();
        ReplacedValues.ThrowIfAny(Base, own, Base);
        ReplacedValues.ThrowIfAny(Base, own, own);
        ReplacedValues.ThrowIfAny(Base, Base, theirs);
        FluentActions.Invoking(() => ReplacedValues.ThrowIfNotStill(own, theirs)).Should().Throw<ChangedMeanwhileException>();
        ReplacedValues.ThrowIfNotStill(own, own.Copy());
    }

    [Fact]
    public void NoticesThePartOfSpeech()
    {
        var (own, theirs) = (Base.Copy(), Base.Copy());
        own.Senses[0].PartOfSpeechId = Guid.NewGuid();
        theirs.Senses[0].PartOfSpeechId = Guid.NewGuid();
        FluentActions.Invoking(() => ReplacedValues.ThrowIfAny(Base, own, theirs)).Should().Throw<ChangedMeanwhileException>();
    }

    [Fact]
    public void LeavesWhatIsGone()
    {
        var before = With(typeof(Sense), nameof(Sense.Gloss), 1);
        var own = With(typeof(Sense), nameof(Sense.Gloss), 2);
        ReplacedValues.ThrowIfAny(before, own, before with { Senses = [] });
        ReplacedValues.ThrowIfAny(before, own, null);
    }

    [Fact]
    public void ADeletionNoticesWhatWasAdded()
    {
        Action<Entry>[] additions =
        [
            e => e.Senses.Add(new() { Id = Guid.NewGuid() }),
            e => e.Senses[0].ExampleSentences.Add(new() { Id = Guid.NewGuid() }),
            e => e.Senses[0].Pictures.Add(new() { Id = Guid.NewGuid(), MediaUri = new(Guid.NewGuid(), "test") }),
            e => e.Senses[0].SemanticDomains.Add(new() { Id = Guid.NewGuid(), Code = "1", Name = [] }),
            e => e.Components.Add(new() { ComplexFormEntryId = e.Id, ComponentEntryId = Guid.NewGuid() }),
            e => e.Variants.Add(new() { MainEntryId = e.Id, VariantEntryId = Guid.NewGuid() }),
        ];
        additions.Should().AllSatisfy(add =>
        {
            var current = Base.Copy();
            add(current);
            FluentActions.Invoking(() => ReplacedValues.ThrowIfNotStill(Base, current)).Should().Throw<ChangedMeanwhileException>();
            ReplacedValues.ThrowIfAny(Base, Base.Copy(), current);
        });
    }

    private static Entry With(Type type, string field, int value)
    {
        var entry = Base.Copy();
        PropertyInfo property = type.GetProperty(field)!;
        var text = $"text {value}";
        property.SetValue(Objects[type](entry), property.PropertyType switch
        {
            var t when t == typeof(MultiString) => new MultiString { { "en", text } },
            var t when t == typeof(RichMultiString) => new RichMultiString { { "en", new RichString(text) } },
            var t when t == typeof(RichString) => new RichString(text, "en"),
            var t when t == typeof(CustomFieldValues) => new CustomFieldValues { Texts = { [FieldId] = new() { { "en", new RichString(text) } } } },
            _ => value == 1 ? MorphTypeKind.Suffix : MorphTypeKind.Prefix,
        });
        return entry;
    }
}
