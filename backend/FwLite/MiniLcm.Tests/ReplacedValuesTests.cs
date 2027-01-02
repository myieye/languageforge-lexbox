using System.Reflection;
using System.Text;
using MiniLcm.Exceptions;
using MiniLcm.RichText;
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
        FluentActions.Invoking(() => ThrowIfAny(Base, own, theirs)).Should().Throw<ChangedMeanwhileException>();
        ThrowIfAny(Base, own, Base);
        ThrowIfAny(Base, own, own);
        ThrowIfAny(Base, Base, theirs);
        FluentActions.Invoking(() => ReplacedValues.ThrowIfNotStill(own, theirs)).Should().Throw<ChangedMeanwhileException>();
        ReplacedValues.ThrowIfNotStill(own, own.Copy());
    }

    /// <summary>FieldWorks keeps one in a custom field, but what the app sends back is without it. Otherwise nobody could edit or delete that</summary>
    [Theory]
    [InlineData(typeof(Entry))]
    [InlineData(typeof(Sense))]
    [InlineData(typeof(ExampleSentence))]
    public void ACustomTextOfOnlySpace_IsNoChange(Type type)
    {
        var (seen, stored) = (With(type, nameof(IHasCustomFields.CustomFields), 1), With(type, nameof(IHasCustomFields.CustomFields), 1));
        var withSpace = Guid.NewGuid();
        ((IHasCustomFields)Objects[type](stored)).CustomFields!.Texts[withSpace] = new() { ["en"] = new(" ", "en") };
        var (typed, without) = (seen.Copy(), seen.Copy());
        ((IHasCustomFields)Objects[type](typed)).CustomFields!.Texts[withSpace] = new() { ["en"] = new("typed", "en") };
        without.Senses.Clear();

        ThrowIfAny(seen, typed, stored);
        ThrowIfAny(seen, without, stored);
        ReplacedValues.ThrowIfNotStill(seen, stored);
    }

    [Fact]
    public void NoticesThePartOfSpeech()
    {
        var (own, theirs) = (Base.Copy(), Base.Copy());
        own.Senses[0].PartOfSpeechId = Guid.NewGuid();
        theirs.Senses[0].PartOfSpeechId = Guid.NewGuid();
        FluentActions.Invoking(() => ThrowIfAny(Base, own, theirs)).Should().Throw<ChangedMeanwhileException>();
    }

    [Fact]
    public void LeavesWhatIsGone()
    {
        var before = With(typeof(Sense), nameof(Sense.Gloss), 1);
        var own = With(typeof(Sense), nameof(Sense.Gloss), 2);
        ThrowIfAny(before, own, before with { Senses = [] });
        ThrowIfAny(before, own, null);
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
            ThrowIfAny(Base, Base.Copy(), current);
        });
    }

    [Fact]
    public void AnEditOfTheFormattingOnly_NoticesANewerText()
    {
        var bold = Base.Copy();
        bold.Senses[0].Definition["en"] = new RichString([new RichSpan { Text = "text 1", Ws = "en", Bold = RichTextToggle.On }]);
        var before = Base.Copy();
        before.Senses[0].Definition["en"] = new RichString("text 1", "en");
        var theirs = Base.Copy();
        theirs.Senses[0].Definition["en"] = new RichString("text 2", "en");
        FluentActions.Invoking(() => ThrowIfAny(before, bold, theirs)).Should().Throw<ChangedMeanwhileException>();
        ThrowIfAny(before, bold, before);
    }

    [Fact]
    public void ComparesEachWritingSystem()
    {
        var before = Base.Copy();
        before.Senses[0].Gloss = new() { { "en", "text" }, { "fr", "texte" } };
        var own = before.Copy();
        own.Senses[0].Gloss["en"] = "mine";
        var beside = before.Copy();
        beside.Senses[0].Gloss["fr"] = "theirs";
        ThrowIfAny(before, own, beside);
        var same = before.Copy();
        same.Senses[0].Gloss["en"] = "theirs";
        FluentActions.Invoking(() => ThrowIfAny(before, own, same)).Should().Throw<ChangedMeanwhileException>();
    }

    [Fact]
    public void TextsThatAreStoredComposed_AreTheSame()
    {
        // An edit arrives decomposed, but a text can have been stored before that was done
        Entry WithGloss(string gloss, NormalizationForm form)
        {
            var entry = Base.Copy();
            entry.Senses[0].Gloss["en"] = gloss.Normalize(form);
            entry.Senses[0].Definition["en"] = new RichString(gloss.Normalize(form), "en");
            return entry;
        }
        var seen = WithGloss("\u00e9t\u00e9", NormalizationForm.FormD);
        var stored = WithGloss("\u00e9t\u00e9", NormalizationForm.FormC);
        ThrowIfAny(seen, WithGloss("mine", NormalizationForm.FormD), stored);
        ReplacedValues.ThrowIfNotStill(seen, stored);
    }

    [Fact]
    public void TakingAPartAway_NoticesWhatItGotMeanwhile()
    {
        var withoutSense = Base with { Senses = [] };
        var withoutExample = Base.Copy();
        withoutExample.Senses[0].ExampleSentences.Clear();
        Action<Entry>[] changes =
        [
            e => e.Senses[0].ExampleSentences.Add(new() { Id = Guid.NewGuid() }),
            e => e.Senses[0].Pictures.Add(new() { Id = Guid.NewGuid(), MediaUri = new(Guid.NewGuid(), "test") }),
            e => e.Senses[0].Gloss["fr"] = "theirs",
            e => e.Senses[0].ExampleSentences[0].Sentence["en"] = new RichString("theirs", "en"),
        ];
        foreach (var change in changes)
        {
            var current = Base.Copy();
            change(current);
            FluentActions.Invoking(() => ThrowIfAny(Base, withoutSense, current)).Should().Throw<ChangedMeanwhileException>();
        }

        var translated = Base.Copy();
        translated.Senses[0].ExampleSentences[0].Translations.Add(new() { Id = Guid.NewGuid() });
        FluentActions.Invoking(() => ThrowIfAny(Base, withoutExample, translated)).Should().Throw<ChangedMeanwhileException>();

        var besideIt = Base.Copy();
        besideIt.Senses[0].Gloss["en"] = "theirs";
        besideIt.Senses.Add(new() { Id = Guid.NewGuid() });
        ThrowIfAny(Base, withoutExample, besideIt);
        ThrowIfAny(Base, withoutSense, Base.Copy());
        ThrowIfAny(Base, withoutSense, withoutSense);
    }

    [Fact]
    public void NoticesTheCommentOfAVariantLink()
    {
        Entry WithComment(string? comment)
        {
            var entry = Base.Copy();
            entry.VariantOf = [new() { VariantEntryId = entry.Id, MainEntryId = Base.Senses[0].Id }];
            if (comment is not null) entry.VariantOf[0].Comment["en"] = new RichString(comment, "en");
            return entry;
        }
        FluentActions.Invoking(() => ThrowIfAny(WithComment(null), WithComment("mine"), WithComment("theirs"))).Should().Throw<ChangedMeanwhileException>();
        ThrowIfAny(WithComment(null), WithComment("mine"), WithComment(null));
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

    [Fact]
    public void WhatWasSeenMayBeReplaced_ButNothingNewer()
    {
        var (own, theirs, newer) = (With(typeof(Sense), nameof(Sense.Gloss), 1), With(typeof(Sense), nameof(Sense.Gloss), 2), With(typeof(Sense), nameof(Sense.Gloss), 3));
        ReplacedValues.ThrowIfAny(Base, own, theirs, theirs);
        FluentActions.Invoking(() => ReplacedValues.ThrowIfAny(Base, own, theirs, newer)).Should().Throw<ChangedMeanwhileException>()
            .Which.Current.Should().BeSameAs(newer);

        var withoutSense = Base.Copy();
        withoutSense.Senses.Clear();
        ReplacedValues.ThrowIfAny(Base, withoutSense, theirs, theirs);
        FluentActions.Invoking(() => ReplacedValues.ThrowIfAny(Base, withoutSense, theirs, newer)).Should().Throw<ChangedMeanwhileException>();
        newer = theirs.Copy();
        newer.Senses[0].ExampleSentences.Add(new() { Id = Guid.NewGuid() });
        FluentActions.Invoking(() => ReplacedValues.ThrowIfAny(Base, withoutSense, theirs, newer)).Should().Throw<ChangedMeanwhileException>();
        ReplacedValues.ThrowIfAny(Base, withoutSense, newer, newer);
    }

    private static void ThrowIfAny(Entry before, Entry after, Entry? current) => ReplacedValues.ThrowIfAny(before, after, seen: before, current);
}
