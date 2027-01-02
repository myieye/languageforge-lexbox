using FluentValidation;
using MiniLcm.Exceptions;

namespace MiniLcm.Tests;

public abstract class MergeEntriesTestsBase : MiniLcmTestBase
{
    protected Entry Source = null!;
    protected Entry Target = null!;
    protected PartOfSpeech Noun = null!;
    protected PartOfSpeech Verb = null!;
    protected SemanticDomain[] Domains = null!;

    public override async Task InitializeAsync()
    {
        await base.InitializeAsync();
        Noun = await Api.CreatePartOfSpeech(new() { Id = Guid.NewGuid(), Name = { { "en", "test noun" } } });
        Verb = await Api.CreatePartOfSpeech(new() { Id = Guid.NewGuid(), Name = { { "en", "test verb" } } });
        Domains =
        [
            await Api.CreateSemanticDomain(new() { Id = Guid.NewGuid(), Code = "91", Abbreviation = { { "en", "91" } }, Name = { { "en", "first" } } }),
            await Api.CreateSemanticDomain(new() { Id = Guid.NewGuid(), Code = "92", Abbreviation = { { "en", "92" } }, Name = { { "en", "second" } } }),
        ];
        Source = await CreateEntry("source", Sense("s1", Noun, Domains[0]), Sense("s2", Verb));
        Target = await CreateEntry("target", Sense("t1", Noun, Domains[1]), Sense("t2", Noun));
    }

    protected static Sense Sense(string gloss, PartOfSpeech? partOfSpeech = null, params SemanticDomain[] domains) => new()
    {
        Id = Guid.NewGuid(),
        Gloss = { { "en", gloss } },
        PartOfSpeechId = partOfSpeech?.Id,
        SemanticDomains = [.. domains],
        ExampleSentences = [new() { Id = Guid.NewGuid(), Sentence = { { "en", new RichString("example of " + gloss) } } }]
    };

    protected Task<Entry> CreateEntry(string lexemeForm, params Sense[] senses) =>
        Api.CreateEntry(new() { Id = Guid.NewGuid(), LexemeForm = { { "en", lexemeForm } }, Senses = [.. senses] });

    protected async Task Reload() => (Source, Target) = ((await Api.GetEntry(Source.Id))!, (await Api.GetEntry(Target.Id))!);

    /// <param name="choose">sets what the user chose on a copy of the target</param>
    protected async Task<Entry> Merge(Action<Entry>? choose = null, params (Sense Sense, Sense Into)[] combine)
    {
        var result = Target.Copy();
        choose?.Invoke(result);
        return await Api.MergeEntries(Source, Target, result, combine.ToDictionary(c => c.Sense.Id, c => c.Into.Id));
    }

    protected static string Text(RichMultiString text) => string.Join(" | ", text.Select(t => $"{t.Key.Code}: {t.Value.GetPlainText()}"));

    private static string[] Glosses(Entry entry) => [.. entry.Senses.Select(s => s.Gloss["en"])];

    [Fact]
    public async Task TheSourceIsGone_AndItsSensesComeAfterThoseOfTheTarget()
    {
        var merged = await Merge();

        (await Api.GetEntry(Source.Id)).Should().BeNull();
        merged.Should().BeEquivalentTo(await Api.GetEntry(Target.Id));
        Glosses(merged).Should().Equal("t1", "t2", "s1", "s2");
        merged.Senses[2].Should().BeEquivalentTo(Source.Senses[0], options => options.Excluding(s => s.EntryId).Excluding(s => s.Order));
        merged.Headword().Should().Be("target");
    }

    [Fact]
    public async Task ACombinedSense_BecomesPartOfTheOther()
    {
        var merged = await Merge(null, (Source.Senses[0], Target.Senses[0]));

        (await Api.GetSense(Source.Senses[0].Id)).Should().BeNull();
        Glosses(merged).Should().Equal("t1", "t2", "s2");
        merged.Senses[0].ExampleSentences.Select(e => e.Id).Should().Equal(Target.Senses[0].ExampleSentences[0].Id, Source.Senses[0].ExampleSentences[0].Id);
        merged.Senses[0].SemanticDomains.Select(d => d.Id).Should().BeEquivalentTo(Domains.Select(d => d.Id));
    }

    [Fact]
    public async Task SeveralSenses_CanBecomePartOfOne_AlsoOfTheTarget()
    {
        var merged = await Merge(null, (Source.Senses[0], Target.Senses[1]), (Source.Senses[1], Target.Senses[1]), (Target.Senses[0], Target.Senses[1]));

        var sense = merged.Senses.Should().ContainSingle().Subject;
        sense.Id.Should().Be(Target.Senses[1].Id);
        sense.ExampleSentences.Should().HaveCount(4);
    }

    [Fact]
    public async Task TheChosenValues_AreWritten()
    {
        await SetTexts(Source, "source");
        await SetTexts(Target, "target");

        var merged = await Merge(result =>
        {
            result.CitationForm["en"] = "source citation";
            result.Note["en"] = new RichString("target note; source note", "en");
            result.LiteralMeaning.Remove("en");
            result.Senses[0].Gloss["en"] = "t1; s1";
            result.Senses[0].PartOfSpeechId = Verb.Id;
            result.Senses[0].PartOfSpeech = Verb;
        }, (Source.Senses[1], Target.Senses[0]));

        merged.CitationForm["en"].Should().Be("source citation");
        Text(merged.Note).Should().Be("en: target note; source note");
        merged.LiteralMeaning.Should().BeEmpty();
        merged.Senses[0].Gloss["en"].Should().Be("t1; s1");
        merged.Senses.Select(s => s.PartOfSpeechId).Should().Equal([Verb.Id, Noun.Id, Noun.Id], "the other senses keep theirs");
    }

    [Fact]
    public async Task TheValuesChosenForASenseOfTheSource_AreWritten()
    {
        var merged = await Merge(result =>
        {
            var chosen = Source.Senses[0].Copy();
            chosen.EntryId = Target.Id;
            chosen.Gloss["en"] = "s1; s2";
            chosen.Definition["en"] = new RichString("chosen", "en");
            result.Senses.Add(chosen);
        }, (Source.Senses[1], Source.Senses[0]));

        merged.Should().BeEquivalentTo(await Api.GetEntry(Target.Id));
        Glosses(merged).Should().Equal("t1", "t2", "s1; s2");
        Text(merged.Senses[2].Definition).Should().Be("en: chosen");
        merged.Senses[2].PartOfSpeechId.Should().Be(Noun.Id);
    }

    /// <summary>In FieldWorks, senses with the same part of speech share it after a merge</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AnotherPartOfSpeech_IsOnlyForItsOwnSense(bool none)
    {
        var chosen = none ? null : await Api.CreatePartOfSpeech(new() { Id = Guid.NewGuid(), Name = { { "en", "test adverb" } } });

        var merged = await Merge(result => (result.Senses[0].PartOfSpeechId, result.Senses[0].PartOfSpeech) = (chosen?.Id, chosen));

        merged.Senses.Select(s => s.PartOfSpeechId).Should().Equal(chosen?.Id, Noun.Id, Noun.Id, Verb.Id);
    }

    /// <summary>The sharing also counts for a later edit</summary>
    [Fact]
    public async Task ALaterPartOfSpeech_IsOnlyForItsOwnSense()
    {
        await Merge();

        await Api.SetSensePartOfSpeech(Target.Senses[0].Id, Verb.Id);
        await Api.SetSensePartOfSpeech(Source.Senses[0].Id, null);

        (await Api.GetEntry(Target.Id))!.Senses.Select(s => s.PartOfSpeechId).Should().Equal(Verb.Id, Noun.Id, null, Verb.Id);
    }

    [Fact]
    public async Task WhatWasntChosen_IsntFilledIn()
    {
        await SetTexts(Source, "source");

        var merged = await Merge(null, (Source.Senses[0], Target.Senses[0]));

        merged.LexemeForm.Values.Should().BeEquivalentTo(Target.LexemeForm.Values);
        merged.CitationForm.Values.Should().BeEmpty();
        merged.Note.Should().BeEmpty();
        merged.LiteralMeaning.Should().BeEmpty();
        merged.Senses[0].Gloss["en"].Should().Be("t1");
        merged.Senses[0].Definition.Should().BeEmpty();
    }

    /// <summary>The user chose from what they saw. Only what they changed there is written.</summary>
    [Fact]
    public async Task AnEditThatTheUserHadntSeen_Stays()
    {
        await Api.UpdateEntry(Target.Id, new UpdateObjectInput<Entry>().Set(e => e.Note["en"], new RichString("new", "en")));

        var merged = await Merge(result => result.CitationForm["en"] = "chosen");

        Text(merged.Note).Should().Be("en: new");
        merged.CitationForm["en"].Should().Be("chosen");
    }

    [Fact]
    public async Task TheOtherHeadword_CanBeChosen()
    {
        var merged = await Merge(result => result.LexemeForm["en"] = "source");

        merged.LexemeForm["en"].Should().Be("source");
    }

    [Fact]
    public async Task PublicationsAndComplexFormTypes_AreThoseOfBoth()
    {
        var publications = new List<Publication>();
        var types = new List<ComplexFormType>();
        foreach (var name in new[] { "source", "both", "target" })
        {
            publications.Add(await Api.CreatePublication(new() { Id = Guid.NewGuid(), Name = { { "en", name } } }));
            types.Add(await Api.CreateComplexFormType(new() { Id = Guid.NewGuid(), Name = new() { { "en", name } } }));
        }
        foreach (var (entry, items) in new[] { (Source, new[] { 0, 1 }), (Target, [1, 2]) })
        {
            foreach (var publication in entry.PublishIn) await Api.RemovePublication(entry.Id, publication.Id);
            foreach (var i in items)
            {
                await Api.AddPublication(entry.Id, publications[i].Id);
                await Api.AddComplexFormType(entry.Id, types[i].Id);
            }
        }
        await Reload();

        var merged = await Merge();

        merged.PublishIn.Select(p => p.Id).Should().BeEquivalentTo(publications.Select(p => p.Id));
        merged.ComplexFormTypes.Select(t => t.Id).Should().BeEquivalentTo(types.Select(t => t.Id)).And.OnlyHaveUniqueItems();
        merged.ComplexFormTypes[^1].Id.Should().Be(types[0].Id, "those of the word that stays come first");
    }

    [Fact]
    public async Task LinksOfTheSource_AreLinksOfTheTarget()
    {
        var (component, complexForm, main, variant) = (await CreateEntry("component"), await CreateEntry("complex form"), await CreateEntry("main"), await CreateEntry("variant"));
        var second = await CreateEntry("second");
        await Api.CreateComplexFormComponent(ComplexFormComponent.FromEntries(Target, main));
        await Api.CreateComplexFormComponent(ComplexFormComponent.FromEntries(Target, second));
        await Api.CreateComplexFormComponent(ComplexFormComponent.FromEntries(Source, component));
        await Api.CreateComplexFormComponent(ComplexFormComponent.FromEntries(complexForm, Source, Source.Senses[0].Id));
        await Api.CreateVariant(Variant.FromEntries(Source, main));
        await Api.CreateVariant(Variant.FromEntries(variant, Source, Source.Senses[0].Id));
        await Reload();

        var merged = await Merge(null, (Source.Senses[0], Target.Senses[0]));

        merged.Components.Select(c => c.ComponentEntryId).Should().Equal(main.Id, second.Id, component.Id);
        merged.ComplexForms.Should().ContainSingle().Which.Should().Match<ComplexFormComponent>(c =>
            c.ComplexFormEntryId == complexForm.Id && c.ComponentSenseId == Target.Senses[0].Id && c.ComponentHeadword == "target");
        merged.VariantOf.Should().ContainSingle().Which.Key().Should().Be((Target.Id, main.Id, null));
        merged.Variants.Should().ContainSingle().Which.Key().Should().Be((variant.Id, Target.Id, Target.Senses[0].Id));
        (await Api.GetEntry(component.Id))!.ComplexForms.Should().ContainSingle().Which.ComplexFormEntryId.Should().Be(Target.Id);
    }

    [Fact]
    public async Task LinksBetweenTheTwo_AreGone()
    {
        await Api.CreateComplexFormComponent(ComplexFormComponent.FromEntries(Target, Source));
        await Api.CreateVariant(Variant.FromEntries(Target, Source, Source.Senses[0].Id));
        await Reload();

        var merged = await Merge();

        merged.Components.Should().BeEmpty();
        merged.ComplexForms.Should().BeEmpty();
        merged.VariantOf.Should().BeEmpty();
        merged.Variants.Should().BeEmpty();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ALinkThatBothHave_IsThereOnce_WithTheTypesAndCommentsOfBoth(bool toSenses)
    {
        var (main, variant, complexForm) = (await CreateEntry("main"), await CreateEntry("variant"), await CreateEntry("complex form"));
        var types = new List<VariantType>();
        foreach (var name in new[] { "source", "both", "target" })
            types.Add(await Api.CreateVariantType(new() { Id = Guid.NewGuid(), Name = new() { { "en", name } } }));
        foreach (var (entry, name, items) in new[] { (Source, "of source", new[] { 0, 1 }), (Target, "of target", [1, 2]) })
        {
            Guid? senseId = toSenses ? entry.Senses[0].Id : null;
            List<VariantTypeRef> typeRefs = [.. items.Select(i => types[i].ToRef())];
            RichMultiString comment = new() { { "en", new RichString(name) } };
            await Api.CreateVariant(Variant.FromEntries(entry, main) with { Types = [.. typeRefs], Comment = comment.Copy() });
            await Api.CreateVariant(Variant.FromEntries(variant, entry, senseId) with { Types = [.. typeRefs], Comment = comment.Copy() });
            await Api.CreateComplexFormComponent(ComplexFormComponent.FromEntries(complexForm, entry, senseId));
        }
        await Reload();

        var merged = await Merge(null, (Source.Senses[0], Target.Senses[0]));

        foreach (var link in new[] { merged.VariantOf.Should().ContainSingle().Subject, merged.Variants.Should().ContainSingle().Subject })
        {
            link.Types.Select(t => t.Id).Should().BeEquivalentTo(types.Select(t => t.Id));
            Text(link.Comment).Should().Be("en: of target; of source");
        }
        (await Api.GetEntry(variant.Id))!.VariantOf.Should().ContainSingle();
        (await Api.GetEntry(complexForm.Id))!.Components.Should().ContainSingle().Which.ComponentSenseId.Should().Be(toSenses ? Target.Senses[0].Id : null);
    }

    /// <summary>"cat" isn't in "cats and dogs", although its letters are</summary>
    [Fact]
    public async Task ACommentWhoseLettersAreInTheOther_IsKept()
    {
        var variant = await CreateEntry("variant");
        foreach (var (entry, comment) in new[] { (Source, "cat"), (Target, "cats and dogs") })
            await Api.CreateVariant(Variant.FromEntries(variant, entry) with { Comment = new() { { "en", new RichString(comment, "en") } } });
        await Reload();

        var merged = await Merge();

        Text(merged.Variants.Should().ContainSingle().Subject.Comment).Should().Be("en: cats and dogs; cat");
    }

    [Fact]
    public async Task AnEntryWithItself_IsRefused()
    {
        var act = () => Api.MergeEntries(Target, Target, Target);
        await act.Should().ThrowAsync<ValidationException>();
        (await Api.GetEntry(Target.Id)).Should().BeEquivalentTo(Target);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AMissingEntry_IsRefused(bool sourceIsMissing)
    {
        await Api.DeleteEntry(sourceIsMissing ? Source.Id : Target.Id);

        await FluentActions.Awaiting(() => Merge()).Should().ThrowAsync<NotFoundException>();
        await FluentActions.Awaiting(() => BaseApi.MergeEntries(Source, Target, Target)).Should().ThrowAsync<NotFoundException>();

        (await Api.GetEntry(sourceIsMissing ? Target.Id : Source.Id)).Should().NotBeNull();
    }

    [Fact]
    public async Task ASenseOfAnotherEntry_CantBeCombined()
    {
        var other = await CreateEntry("other", Sense("o1"));

        await FluentActions.Awaiting(() => Merge(null, (other.Senses[0], Target.Senses[0]))).Should().ThrowAsync<NotFoundException>();
        await FluentActions.Awaiting(() => BaseApi.MergeEntries(Source, Target, Target, new Dictionary<Guid, Guid> { [Source.Senses[0].Id] = other.Senses[0].Id }))
            .Should().ThrowAsync<NotFoundException>();

        (await Api.GetEntry(Source.Id)).Should().BeEquivalentTo(Source);
    }

    [Fact]
    public async Task ASenseThatBecomesPartOfAnother_CantGetOne()
    {
        await FluentActions.Awaiting(() => Merge(null, (Source.Senses[0], Source.Senses[1]), (Source.Senses[1], Target.Senses[0])))
            .Should().ThrowAsync<ValidationException>();
    }

    [Fact]
    public async Task AnAffixAndAStem_AreRefused()
    {
        Source = await Api.CreateEntry(new() { Id = Guid.NewGuid(), LexemeForm = { { "en", "affix" } }, MorphType = MorphTypeKind.Suffix });

        await FluentActions.Awaiting(() => Merge()).Should().ThrowAsync<ValidationException>().WithMessage("*affix*");

        (await Api.GetEntry(Source.Id)).Should().NotBeNull();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task LinksThatWouldMakeALoop_AreRefused(bool fromSource)
    {
        var (from, to) = fromSource ? (Source, Target) : (Target, Source);
        var between = await CreateEntry("between");
        await Api.CreateComplexFormComponent(ComplexFormComponent.FromEntries(from, between));
        await Api.CreateVariant(Variant.FromEntries(between, to, to.Senses[0].Id));

        await FluentActions.Awaiting(() => Merge()).Should().ThrowAsync<ValidationException>().WithMessage("*loop*");

        (await Api.GetEntry(Source.Id)).Should().NotBeNull();
    }

    protected async Task SetTexts(Entry entry, string name)
    {
        await Api.UpdateEntry(entry.Id, new UpdateObjectInput<Entry>()
            .Set(e => e.CitationForm["en"], name + " citation")
            .Set(e => e.Note["en"], new RichString(name + " note", "en"))
            .Set(e => e.LiteralMeaning["en"], new RichString(name + " meaning", "en")));
        await Api.UpdateSense(entry.Id, entry.Senses[0].Id, new UpdateObjectInput<Sense>().Set(s => s.Definition["en"], new RichString(name + " definition", "en")));
        await Reload();
    }
}
