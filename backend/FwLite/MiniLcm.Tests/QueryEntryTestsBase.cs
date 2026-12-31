using System.Text;
using MiniLcm.Media;
using MiniLcm.Tests.AutoFakerHelpers;
using Soenneker.Utils.AutoBogus;

namespace MiniLcm.Tests;

public abstract class QueryEntryTestsBase : MiniLcmTestBase
{
    protected readonly Guid appleId = Guid.NewGuid();
    protected readonly string Apple = "Apple";
    protected readonly Guid peachId = Guid.NewGuid();
    protected readonly string Peach = "Peach";
    private readonly string Banana = "Banana";
    private readonly string Kiwi = "Kiwi";
    private readonly string Null_LexemeForm = string.Empty; // nulls get normalized to empty strings
    private Publication mainDictionary = null!;

    private static readonly AutoFaker Faker = new(AutoFakerDefault.Config);

    public override async Task InitializeAsync()
    {
        await base.InitializeAsync();
        var nounPos = new PartOfSpeech() { Id = Guid.NewGuid(), Name = { { "en", "Noun" } } };
        await Api.CreatePartOfSpeech(nounPos);
        var semanticDomain = new SemanticDomain() { Id = Guid.NewGuid(), Name = { { "en", "Fruit" } }, Abbreviation = { { "en", "1. Fruit" } } };
        await Api.CreateSemanticDomain(semanticDomain);
        var complexFormType = new ComplexFormType() { Id = Guid.NewGuid(), Name = new() { { "en", "Very complex" } } };
        await Api.CreateComplexFormType(complexFormType);
        mainDictionary = new Publication() { Id = Guid.NewGuid(), Name = { { "en", "Main Dictionary" } } };
        await Api.CreatePublication(mainDictionary);
        // AsIs throughout: the publication-filter tests below assert on these exact PublishIn values.
        await Api.CreateEntry(new Entry()
        {
            Id = appleId,
            LexemeForm = { { "en", Apple } },
            MorphType = MorphTypeKind.Root,
        }, CreateEntryOptions.AsIs);
        await Api.CreateEntry(new Entry()
        {
            Id = peachId,
            LexemeForm = { { "en", Peach } },
            ComplexFormTypes = [complexFormType],
            Senses =
            [
                new()
                {
                    Definition = { { "en", new RichString("Fruit which tapers to a stem, grows from a tree") } }
                }
            ]
        }, CreateEntryOptions.AsIs);
        await Api.CreateEntry(new Entry()
        {
            LexemeForm = { { "en", Banana } },
            PublishIn = [mainDictionary],
            Senses =
            [
                new()
                {
                    Gloss = { { "en", "Fruit" } },
                    Definition = { { "en", new RichString("Fruit, phone shaped") } },
                    PartOfSpeechId = nounPos.Id,
                    SemanticDomains = [semanticDomain],
                    ExampleSentences =
                    [
                        new ExampleSentence()
                        {
                            Sentence = { { "en", new RichString("when a kid hands you a banana phone you answer it") } }
                        },
                        new ExampleSentence()
                        {
                            Sentence = { { "en", new RichString("a banana peel can be slippery") } }
                        },
                    ]
                },
                new()
                {
                    Gloss = { { "en", "boat" } },
                    PartOfSpeechId = nounPos.Id,
                    SemanticDomains = [semanticDomain],
                }
            ]
        }, CreateEntryOptions.AsIs);
        await Api.CreateEntry(new Entry()
        {
            LexemeForm = { { "en", Kiwi } },
            PublishIn = [mainDictionary],
            Senses =
            [
                new()
                {
                    Gloss = { { "en", "Fruit" } },
                    Definition = { { "en", new RichString("Fruit, fuzzy with green flesh") } },
                    PartOfSpeechId = nounPos.Id,
                    SemanticDomains = [semanticDomain],
                    ExampleSentences =
                    [
                        new ExampleSentence()
                        {
                            Sentence = { { "en", new RichString("I like eating Kiwis, they taste good") } },
                            Translations = [new Translation() { Text = { { "en", new RichString("Kiwi translation") } } }]
                        },
                    ]
                }
            ]
        }, CreateEntryOptions.AsIs);
        // null / missing key - exposes potential NPEs
        await Api.CreateEntry(new Entry(), CreateEntryOptions.AsIs);
    }

    [Fact]
    public async Task Get_MissingEntry_ReturnsNull()
    {
        var entry = await Api.GetEntry(Guid.NewGuid());
        entry.Should().BeNull();
    }

    [Fact]
    public async Task Get_ExistingEntry_ReturnsEntry()
    {
        var entry = await Api.GetEntry(appleId);
        entry.Should().NotBeNull();
        entry.LexemeForm["en"].Should().Be(Apple);
    }

    [Fact]
    public async Task Get_EntryWithComponents_ComponentHeadwordIncludesMorphToken()
    {
        var pluralEntry = await Api.CreateEntry(new Entry()
        {
            LexemeForm = { { "en", "s" } }, MorphType = MorphTypeKind.Suffix,
        });
        var appleEntry = await Api.GetEntry(appleId);
        appleEntry.Should().NotBeNull();
        var complexForm = await Api.CreateEntry(new Entry() { LexemeForm = { { "en", "apples" } }, });
        await Api.CreateComplexFormComponent(ComplexFormComponent.FromEntries(complexForm, appleEntry));
        await Api.CreateComplexFormComponent(ComplexFormComponent.FromEntries(complexForm, pluralEntry));
        var result = await Api.GetEntry(complexForm.Id);
        result.Should().NotBeNull();
        result.Components.Should().HaveCount(2);

        result.Components[0].ComponentHeadword.Should().Be("Apple");
        result.Components[0].ComplexFormHeadword.Should().Be("apples");
        result.Components[1].ComponentHeadword.Should().Be("-s");
        result.Components[1].ComplexFormHeadword.Should().Be("apples");
    }

    [Fact]
    public async Task CanFilterToMissingSenses()
    {
        var results = await Api.GetEntries(new(Filter: new() { GridifyFilter = "Senses=null" })).ToArrayAsync();
        //using distinct since there may be 2 null lexeme forms but only on FLEx due to the null lexeme form
        results.Select(e => e.LexemeForm["en"]).Distinct().Should().BeEquivalentTo(Apple, Null_LexemeForm);
    }

    [Fact]
    public async Task CanFilterToMissingSenses_AndSearch()
    {
        var results = await Api.SearchEntries(Apple, new(Filter: new() { GridifyFilter = "Senses=null" })).ToArrayAsync();
        results.Select(e => e.LexemeForm["en"]).Should().BeEquivalentTo(Apple);
    }

    [Fact]
    public async Task CanFilterToNotMissingSenses()
    {
        var results = await Api.GetEntries(new(Filter: new() { GridifyFilter = "Senses!=null" })).ToArrayAsync();
        results.Select(e => e.LexemeForm["en"]).Should().BeEquivalentTo(Kiwi, Peach, Banana);
    }

    [Fact]
    public async Task CanFilterToNotMissingSenses_AndSearch()
    {
        var results = await Api.SearchEntries(Banana, new(Filter: new() { GridifyFilter = "Senses!=null" })).ToArrayAsync();
        results.Select(e => e.LexemeForm["en"]).Should().BeEquivalentTo(Banana);
    }

    [Fact]
    public async Task CanFilterByPartOfSpeech()
    {
        var noun = await Api.GetPartsOfSpeech().SingleAsync(p => p.Name["en"] == "Noun");
        async Task<string[]> Filter(string filter) =>
            await Api.GetEntries(new(Filter: new() { GridifyFilter = filter })).Select(e => e.LexemeForm["en"]).ToArrayAsync();

        (await Filter($"Senses.PartOfSpeechId={noun.Id}")).Should().BeEquivalentTo(Banana, Kiwi);
        (await Filter($"Senses.PartOfSpeechId={noun.Id.ToString().ToUpperInvariant()}")).Should().BeEquivalentTo(Banana, Kiwi);
        (await Filter($"Senses.PartOfSpeechId!={noun.Id}")).Should().BeEquivalentTo(Peach);
        (await Filter($"Senses.PartOfSpeechId={Guid.NewGuid()}")).Should().BeEmpty();
        (await Filter("Senses.PartOfSpeechId=")).Should().BeEquivalentTo(Peach);
        (await Filter("Senses.PartOfSpeechId!=")).Should().BeEquivalentTo(Banana, Kiwi);
        (await Api.CountEntries(null, new(Filter: new() { GridifyFilter = $"Senses.PartOfSpeechId={noun.Id}" }))).Should().Be(2);
    }

    [Theory]
    [InlineData("Senses.PartOfSpeechId=Noun")]
    [InlineData("Senses.PartOfSpeechId!=Noun")]
    [InlineData("Senses.PartOfSpeechId!=null")]
    [InlineData("Senses.PartOfSpeechId=*4d2")]
    public async Task FilterByPartOfSpeech_RefusesWhatIsNotAnId(string filter)
    {
        var query = async () => await Api.GetEntries(new(Filter: new() { GridifyFilter = filter })).ToArrayAsync();

        await query.Should().ThrowAsync<Gridify.GridifyFilteringException>();
    }

    [Fact]
    public async Task CanFilterToMissingPartOfSpeech()
    {
        var results = await Api.GetEntries(new(Filter: new() { GridifyFilter = "Senses.PartOfSpeechId=" })).ToArrayAsync();
        //does not include entries with no senses
        results.Select(e => e.LexemeForm["en"]).Should().BeEquivalentTo(Peach);
    }

    [Fact]
    public async Task CanFilterToMissingPartOfSpeech_AndSearch()
    {
        var results = await Api.SearchEntries(Peach, new(Filter: new() { GridifyFilter = "Senses.PartOfSpeechId=" })).ToArrayAsync();
        //does not include entries with no senses
        results.Select(e => e.LexemeForm["en"]).Should().BeEquivalentTo(Peach);
    }

    [Fact]
    public async Task CanFilterToMissingExamples()
    {
        var results = await Api.GetEntries(new(Filter: new() { GridifyFilter = "Senses.ExampleSentences=null" })).ToArrayAsync();
        //Senses.ExampleSentences=null matches entries which have senses but no examples
        //it does not include Apple because it has no senses, to include it a filter Senses=null is needed
        results.Select(e => e.LexemeForm["en"]).Should().BeEquivalentTo(Peach, Banana);
    }

    [Fact]
    public async Task CanFilterToMissingExamples_AndSearch()
    {
        var results = await Api.SearchEntries(Banana, new(Filter: new() { GridifyFilter = "Senses.ExampleSentences=null" })).ToArrayAsync();
        //Senses.ExampleSentences=null matches entries which have senses but no examples
        //it does not include Apple because it has no senses, to include it a filter Senses=null is needed
        results.Select(e => e.LexemeForm["en"]).Should().BeEquivalentTo(Banana);
    }

    [Fact]
    public async Task CanFilterToMissingTranslations()
    {
        var results = await Api.GetEntries(new(Filter: new() { GridifyFilter = "Senses.ExampleSentences.Translations=null" })).ToArrayAsync();
        //matches entries which have an example sentence with no translations
        //Kiwi is excluded because its only example sentence has a translation
        results.Select(e => e.LexemeForm["en"]).Should().BeEquivalentTo(Banana);
    }

    [Fact]
    public async Task CanFilterToMissingTranslations_AndSearch()
    {
        var results = await Api.SearchEntries(Banana, new(Filter: new() { GridifyFilter = "Senses.ExampleSentences.Translations=null" })).ToArrayAsync();
        results.Select(e => e.LexemeForm["en"]).Should().BeEquivalentTo(Banana);
    }

    [Fact]
    public async Task CanFilterToMissingTranslationsWithEmptyArray()
    {
        var results = await Api.GetEntries(new(Filter: new() { GridifyFilter = "Senses.ExampleSentences.Translations=[]" })).ToArrayAsync();
        results.Select(e => e.LexemeForm["en"]).Should().BeEquivalentTo(Banana);
    }

    [Fact]
    public async Task CanFilterToNotMissingTranslations()
    {
        var results = await Api.GetEntries(new(Filter: new() { GridifyFilter = "Senses.ExampleSentences.Translations!=null" })).ToArrayAsync();
        //matches entries which have an example sentence with a translation; only Kiwi's example has one
        results.Select(e => e.LexemeForm["en"]).Should().BeEquivalentTo(Kiwi);
    }

    [Fact]
    public async Task CanFilterToMissingTranslationText()
    {
        var results = await Api.GetEntries(new(Filter: new() { GridifyFilter = "Senses.ExampleSentences.Translations.Text[en]=" })).ToArrayAsync();
        results.Select(e => e.LexemeForm["en"]).Should().BeEquivalentTo(Banana);
    }

    [Fact]
    public async Task CanFilterToMissingTranslationText_AndSearch()
    {
        var results = await Api.SearchEntries(Banana, new(Filter: new() { GridifyFilter = "Senses.ExampleSentences.Translations.Text[en]=" })).ToArrayAsync();
        results.Select(e => e.LexemeForm["en"]).Should().BeEquivalentTo(Banana);
    }

    [Fact]
    public async Task CanFilterToMissingTranslationTextInOtherWritingSystem()
    {
        var results = await Api.GetEntries(new(Filter: new() { GridifyFilter = "Senses.ExampleSentences.Translations.Text[fr]=" })).ToArrayAsync();
        //Kiwi's example is translated, just not into fr
        results.Select(e => e.LexemeForm["en"]).Should().BeEquivalentTo(Banana, Kiwi);
    }

    [Fact]
    public async Task CanFilterTranslationTextContains()
    {
        var results = await Api.GetEntries(new(Filter: new() { GridifyFilter = "Senses.ExampleSentences.Translations.Text[en]=*translation" })).ToArrayAsync();
        results.Select(e => e.LexemeForm["en"]).Should().BeEquivalentTo(Kiwi);
    }

    private Task CreateEntryWithExamples(string lexeme, params ExampleSentence[] examples) =>
        BaseApi.CreateEntry(new Entry()
        {
            LexemeForm = { { "en", lexeme } },
            Senses = [new() { ExampleSentences = [.. examples] }]
        }, CreateEntryOptions.AsIs);

    private static ExampleSentence ExampleWith(params string[] enTranslations) => new()
    {
        Sentence = { { "en", new RichString("a sentence") } },
        Translations = [.. enTranslations.Select(t => new Translation() { Text = { { "en", new RichString(t) } } })]
    };

    [Fact]
    public async Task CanFilterToMissingTranslationText_BlankTranslationMatches()
    {
        await CreateEntryWithExamples("BlankTranslation", ExampleWith(""));
        var results = await Api.GetEntries(new(Filter: new() { GridifyFilter = "Senses.ExampleSentences.Translations.Text[en]=" })).ToArrayAsync();
        results.Select(e => e.LexemeForm["en"]).Should().BeEquivalentTo(Banana, "BlankTranslation");
    }

    [Fact]
    public async Task CanFilterToMissingTranslationText_MatchesWhenAnyExampleIsUntranslated()
    {
        await CreateEntryWithExamples("MixedExamples", ExampleWith("translated"), ExampleWith());
        var results = await Api.GetEntries(new(Filter: new() { GridifyFilter = "Senses.ExampleSentences.Translations.Text[en]=" })).ToArrayAsync();
        results.Select(e => e.LexemeForm["en"]).Should().BeEquivalentTo(Banana, "MixedExamples");
    }

    [Fact]
    public async Task CanFilterToNonEmptyTranslationText()
    {
        await CreateEntryWithExamples("BlankTranslation", ExampleWith(""));
        await CreateEntryWithExamples("MixedExamples", ExampleWith("translated"), ExampleWith());
        var results = await Api.GetEntries(new(Filter: new() { GridifyFilter = "Senses.ExampleSentences.Translations.Text[en]!=" })).ToArrayAsync();
        results.Select(e => e.LexemeForm["en"]).Should().BeEquivalentTo(Kiwi, "MixedExamples");
    }

    [Fact]
    public async Task CanFilterToMissingTranslationText_TwoBlankTranslationsMatch()
    {
        await CreateEntryWithExamples("TwoBlankTranslations", ExampleWith("", ""));
        var results = await Api.GetEntries(new(Filter: new() { GridifyFilter = "Senses.ExampleSentences.Translations.Text[en]=" })).ToArrayAsync();
        results.Select(e => e.LexemeForm["en"]).Should().BeEquivalentTo(Banana, "TwoBlankTranslations");
    }

    [Fact]
    public async Task CanFilterToSentencesWithoutTranslation()
    {
        await BaseApi.CreateWritingSystem(new WritingSystem { Id = Guid.NewGuid(), WsId = "es", Name = "Spanish", Abbreviation = "Es", Font = "Arial", Type = WritingSystemType.Vernacular });
        ExampleSentence NoSentence() => new();
        var blankSentence = new ExampleSentence { Sentence = { { "en", new RichString("") } } };
        var onlyTranslation = new ExampleSentence { Translations = [new Translation { Text = { { "en", new RichString("no sentence yet") } } }] };
        var sentenceInAnotherWritingSystem = new ExampleSentence { Sentence = { { "es", new RichString("una frase") } } };
        // nothing to translate, though each has an example without a translation
        await CreateEntryWithExamples("DoneButOneHasNoSentence", ExampleWith("translated"), NoSentence(), blankSentence);
        await CreateEntryWithExamples("NoSentence", NoSentence());
        await CreateEntryWithExamples("OnlyTranslation", onlyTranslation);
        // something to translate
        await CreateEntryWithExamples("OneLeft", ExampleWith("translated"), NoSentence(), ExampleWith());
        await CreateEntryWithExamples("BlankTranslation", ExampleWith(""));
        await CreateEntryWithExamples("AnotherWritingSystem", sentenceInAnotherWritingSystem);

        QueryOptions options = new(Filter: new() { GridifyFilter = "Senses.ExampleSentences.SentenceTranslation[en]=" });
        var results = await Api.GetEntries(options).ToArrayAsync();
        results.Select(e => e.LexemeForm["en"]).Should().BeEquivalentTo(Banana, "OneLeft", "BlankTranslation", "AnotherWritingSystem");
        (await Api.CountEntries(null, options)).Should().Be(4);
    }

    private static readonly ExampleSentence[] ExamplesWithoutSentence =
    [
        new(),
        new() { Sentence = { { "en", new RichString("") } } },
        new() { Sentence = { { "en", new RichString(" \t\u00a0") } } },
        new() { Translations = [new Translation { Text = { { "en", new RichString("only a translation") } } }] },
    ];

    private async Task ShouldFind(string filter, params string[] lexemes)
    {
        QueryOptions options = new(Filter: new() { GridifyFilter = filter });
        var results = await Api.GetEntries(options).ToArrayAsync();
        results.Select(e => e.LexemeForm["en"]).Should().BeEquivalentTo(lexemes);
        (await Api.CountEntries(null, options)).Should().Be(lexemes.Length);
    }

    private static ExampleSentence[] WithoutSentence() => [.. ExamplesWithoutSentence.Select(e => { var copy = e.Copy(); copy.Id = Guid.NewGuid(); return copy; })];

    [Fact]
    public async Task ExamplesWithoutSentence_DoNotCountAsExamples()
    {
        await BaseApi.CreateWritingSystem(new WritingSystem { Id = Guid.NewGuid(), WsId = "es", Name = "Spanish", Abbreviation = "Es", Font = "Arial", Type = WritingSystemType.Vernacular });
        await CreateEntryWithExamples("OnlyEmpty", WithoutSentence());
        await CreateEntryWithExamples("OneWritten", [.. WithoutSentence(), ExampleWith("translated")]);
        await CreateEntryWithExamples("AnotherWritingSystem", new ExampleSentence { Sentence = { { "es", new RichString("una frase") } } });

        await ShouldFind("Senses.ExampleSentences=null", Peach, Banana, "OnlyEmpty");
        await ShouldFind("Senses.ExampleSentences=[]", Peach, Banana, "OnlyEmpty");
        await ShouldFind("Senses.ExampleSentences!=null", Banana, Kiwi, "OneWritten", "AnotherWritingSystem");
        await ShouldFind("Senses.ExampleSentences.ExistingSentence[en]=", "AnotherWritingSystem");
        await ShouldFind("Senses.ExampleSentences.ExistingSentence[en]!=", Banana, Kiwi, "OneWritten");
    }

    /// <summary>The text that stands for a recording</summary>
    protected virtual Task<string> Recording() => Task.FromResult("sil-media://localhost/00000000-0000-0000-0000-000000000001");

    [Fact]
    public async Task ARecordingCountsAsAnExample()
    {
        const string audio = "en-Zxxx-x-audio";
        await BaseApi.CreateWritingSystem(new WritingSystem { Id = Guid.NewGuid(), WsId = audio, Name = "English audio", Abbreviation = "EnA", Font = "Arial", Type = WritingSystemType.Vernacular });
        await CreateEntryWithExamples("Recorded", new ExampleSentence { Sentence = { { audio, new RichString(await Recording()) } } });

        await ShouldFind("Senses.ExampleSentences=null", Peach, Banana);
        await ShouldFind("Senses.ExampleSentences.ExistingSentence[en]=", "Recorded");
    }

    [Fact]
    public async Task OnlyASentenceCanMissATranslation()
    {
        await CreateEntryWithExamples("OnlyEmpty", WithoutSentence());
        await CreateEntryWithExamples("OneLeft", [.. WithoutSentence(), ExampleWith("translated"), ExampleWith()]);
        await CreateEntryWithExamples("EmptyTranslation", ExampleWith(""));
        await CreateEntryWithExamples("BlankTranslation", ExampleWith(" \t"));

        await ShouldFind("Senses.ExampleSentences.Translations=null", Banana, "OneLeft", "EmptyTranslation", "BlankTranslation");
        await ShouldFind("Senses.ExampleSentences.Translations=[]", Banana, "OneLeft", "EmptyTranslation", "BlankTranslation");
        await ShouldFind("Senses.ExampleSentences.Translations!=null", Kiwi, "OneLeft");
        await ShouldFind("Senses.ExampleSentences.SentenceTranslation[en]=", Banana, "OneLeft", "EmptyTranslation", "BlankTranslation");
    }

    [Fact]
    public async Task CanFilterTranslationText_ContainsDoesNotMatchAcrossTranslations()
    {
        await CreateEntryWithExamples("TwoTranslations", ExampleWith("first", "second"));
        var results = await Api.GetEntries(new(Filter: new() { GridifyFilter = "Senses.ExampleSentences.Translations.Text[en]=*tsec" })).ToArrayAsync();
        results.Should().BeEmpty();
    }

    [Theory]
    [InlineData("#*tsec", false)]
    [InlineData("#i*TSEC", false)]
    [InlineData("#di*tsec", false)]
    [InlineData("#$first", true)]
    [InlineData("#i^SECOND", true)]
    [InlineData("#di=second", true)]
    public async Task CanFilterTranslationText_TextOperatorsMatchOneTranslationAtATime(string opAndValue, bool matches)
    {
        await CreateEntryWithExamples("TwoTranslations", ExampleWith("first", "second"));
        var results = await Api.GetEntries(new(Filter: new() { GridifyFilter = "Senses.ExampleSentences.Translations.Text[en]" + opAndValue })).ToArrayAsync();
        results.Select(e => e.LexemeForm["en"]).Should().BeEquivalentTo(matches ? ["TwoTranslations"] : Array.Empty<string>());
    }

    [Fact]
    public async Task CanFilterTranslationText_WithTwoTranslationsOnOneExample()
    {
        await CreateEntryWithExamples("TwoTranslations", ExampleWith("first", "second"));
        var results = await Api.GetEntries(new(Filter: new() { GridifyFilter = "Senses.ExampleSentences.Translations.Text[en]=*second" })).ToArrayAsync();
        results.Select(e => e.LexemeForm["en"]).Should().BeEquivalentTo("TwoTranslations");
    }

    [Fact]
    public async Task CanFilterToMissingSemanticDomains()
    {
        var results = await Api.GetEntries(new(Filter: new() { GridifyFilter = "Senses.SemanticDomains=null" })).ToArrayAsync();
        results.Select(e => e.LexemeForm["en"]).Should().BeEquivalentTo(Peach);
    }

    [Fact]
    public async Task CanFilterSemanticDomainsById()
    {
        var domains = new[] { new SemanticDomain { Id = Guid.NewGuid() }, new SemanticDomain { Id = Guid.NewGuid() } };
        foreach (var domain in domains)
        {
            await Api.CreateSemanticDomain(domain);
            await Api.CreateEntry(new Entry { LexemeForm = { { "en", domain.Id.ToString() } }, Senses = [new() { SemanticDomains = [domain] }] });
        }

        var results = await Api.GetEntries(new(Filter: new() { GridifyFilter = $"Senses.SemanticDomains.Id={domains[0].Id}" })).ToArrayAsync();

        results.Select(e => e.LexemeForm["en"]).Should().Equal(domains[0].Id.ToString());
    }

    [Fact]
    public async Task CanFilterToMissingSemanticDomains_AndSearch()
    {
        var results = await Api.SearchEntries(Peach, new(Filter: new() { GridifyFilter = "Senses.SemanticDomains=null" })).ToArrayAsync();
        results.Select(e => e.LexemeForm["en"]).Should().BeEquivalentTo(Peach);
    }

    [Fact]
    public async Task CanFilterToMissingSemanticDomainsWithEmptyArray()
    {
        var results = await Api.GetEntries(new(Filter: new() { GridifyFilter = "Senses.SemanticDomains=[]" })).ToArrayAsync();
        results.Select(e => e.LexemeForm["en"]).Should().BeEquivalentTo(Peach);
    }

    [Fact]
    public async Task CanFilterByMissingPictures()
    {
        // like the other fields of a sense: an entry matches when any of its senses has none
        await Api.CreateEntry(new Entry
        {
            LexemeForm = { { "en", "Illustrated" } },
            Senses = [new Sense { Gloss = { { "en", "Fruit" } }, Pictures = [new Picture { Id = Guid.NewGuid(), MediaUri = new MediaUri(Guid.NewGuid(), "localhost") }] }],
        }, CreateEntryOptions.AsIs);

        (await Headwords(Api.GetEntries(new(Filter: new() { GridifyFilter = "Senses.Pictures=null" })))).Should().BeEquivalentTo(Peach, Banana, Kiwi);
        (await Headwords(Api.SearchEntries("Fruit", new(Filter: new() { GridifyFilter = "Senses.Pictures=null" })))).Should().NotContain("Illustrated");
        (await Headwords(Api.GetEntries(new(Filter: new() { GridifyFilter = "Senses.Pictures!=null" })))).Should().BeEquivalentTo("Illustrated");

        static async Task<string[]> Headwords(IAsyncEnumerable<Entry> entries) =>
            await entries.Select(e => e.LexemeForm["en"]).ToArrayAsync();
    }

    [Fact]
    public async Task CanFilterSemanticDomainCodeContains()
    {
        var results = await Api.GetEntries(new(Filter: new() { GridifyFilter = "Senses.SemanticDomains.Code=*Fruit" })).ToArrayAsync();
        results.Select(e => e.LexemeForm["en"]).Should().BeEquivalentTo(Banana, Kiwi);
    }

    [Fact]
    public async Task CanFilterToMissingComplexFormTypes()
    {
        var results = await Api.GetEntries(new(Filter: new() { GridifyFilter = "ComplexFormTypes=null" })).ToArrayAsync();
        //using distinct since there may be 2 null lexeme forms but only on FLEx due to the null lexeme form
        results.Select(e => e.LexemeForm["en"]).Distinct().Should().BeEquivalentTo(Apple, Banana, Kiwi, Null_LexemeForm);
    }

    [Fact]
    public async Task CanFilterToMissingComplexFormTypes_AndSearch()
    {
        var results = await Api.SearchEntries(Banana, new(Filter: new() { GridifyFilter = "ComplexFormTypes=null" })).ToArrayAsync();
        results.Select(e => e.LexemeForm["en"]).Should().BeEquivalentTo(Banana);
    }

    [Fact]
    public async Task CanFilterToMissingComplexFormTypesWithEmptyArray()
    {
        var results = await Api.GetEntries(new(Filter: new() { GridifyFilter = "ComplexFormTypes=[]" })).ToArrayAsync();
        //using distinct since there may be 2 null lexeme forms but only on FLEx due to the null lexeme form
        results.Select(e => e.LexemeForm["en"]).Distinct().Should().BeEquivalentTo(Apple, Banana, Kiwi, Null_LexemeForm);
    }

    [Fact]
    public async Task CanFilterToMissingPublishIn()
    {
        var results = await Api.GetEntries(new(Filter: new() { GridifyFilter = "PublishIn=null" })).ToArrayAsync();
        //Apple, Peach, and the null entry have no publications
        results.Select(e => e.LexemeForm["en"]).Distinct().Should().BeEquivalentTo(Apple, Peach, Null_LexemeForm);
    }

    [Fact]
    public async Task CanFilterToMissingPublishIn_AndSearch()
    {
        var results = await Api.SearchEntries(Apple, new(Filter: new() { GridifyFilter = "PublishIn=null" })).ToArrayAsync();
        results.Select(e => e.LexemeForm["en"]).Should().BeEquivalentTo(Apple);
    }

    [Fact]
    public async Task CanFilterToMissingPublishInWithEmptyArray()
    {
        var results = await Api.GetEntries(new(Filter: new() { GridifyFilter = "PublishIn=[]" })).ToArrayAsync();
        results.Select(e => e.LexemeForm["en"]).Distinct().Should().BeEquivalentTo(Apple, Peach, Null_LexemeForm);
    }

    [Fact]
    public async Task CanFilterByPublicationId()
    {
        var results = await Api.GetEntries(new(Filter: new() { GridifyFilter = $"PublishIn.Id={mainDictionary.Id}" })).ToArrayAsync();
        //Banana and Kiwi are in the main dictionary
        results.Select(e => e.LexemeForm["en"]).Should().BeEquivalentTo(Banana, Kiwi);
    }

    [Fact]
    public async Task CanFilterByPublicationId_AndSearch()
    {
        var results = await Api.SearchEntries(Banana, new(Filter: new() { GridifyFilter = $"PublishIn.Id={mainDictionary.Id}" })).ToArrayAsync();
        results.Select(e => e.LexemeForm["en"]).Should().BeEquivalentTo(Banana);
    }

    [Fact]
    public async Task CanFilterByMorphTypeSingleType()
    {
        var results = await Api.GetEntries(new(Filter: new() { GridifyFilter = "MorphType=Root" })).ToArrayAsync();
        results.Select(e => e.LexemeForm["en"]).Should().BeEquivalentTo(Apple);
    }

    [Fact]
    public async Task CanFilterByMorphTypeTwoTypes()
    {
        var results = await Api.GetEntries(new(Filter: new() { GridifyFilter = "MorphType=Root|MorphType=Stem" })).ToArrayAsync();
        results.Select(e => e.LexemeForm["en"]).Should().BeEquivalentTo(Apple, Peach, Banana, Kiwi, Null_LexemeForm);
    }

    [Fact]
    public async Task CanFilterLexemeForm()
    {
        var results = await Api.GetEntries(new(Filter: new() { GridifyFilter = "LexemeForm[en]=Apple" })).ToArrayAsync();
        results.Select(e => e.LexemeForm["en"]).Should().BeEquivalentTo(Apple);
    }

    [Theory]
    [InlineData("LexemeForm=Apple")]
    [InlineData("Senses.Gloss=Fruit")]
    [InlineData("(MorphType=Root|Note=x),LexemeForm[en]=Apple")]
    public async Task FilterOnWritingSystemFieldWithoutWritingSystem_IsRejected(string filter)
    {
        var act = async () => await Api.GetEntries(new(Filter: new() { GridifyFilter = filter })).ToArrayAsync();
        (await act.Should().ThrowAsync<FluentValidation.ValidationException>()).WithMessage("*writing system*");
    }

    [Fact]
    public async Task CanFilterLexemeFormStartsWith()
    {
        var results = await Api.GetEntries(new(Filter: new() { GridifyFilter = "LexemeForm[en]^Ap" })).ToArrayAsync();
        results.Select(e => e.LexemeForm["en"]).Should().BeEquivalentTo(Apple);
    }

    [Fact]
    public async Task CanFilterLexemeFormEndsWith()
    {
        var results = await Api.GetEntries(new(Filter: new() { GridifyFilter = "LexemeForm[en]$ple" })).ToArrayAsync();
        results.Select(e => e.LexemeForm["en"]).Should().BeEquivalentTo(Apple);
    }

    [Fact]
    public async Task CanFilterLexemeFormContains()
    {
        var results = await Api.GetEntries(new(Filter: new() { GridifyFilter = "LexemeForm[en]=*nan" })).ToArrayAsync();
        results.Select(e => e.LexemeForm["en"]).Should().BeEquivalentTo(Banana);
    }

    [Fact]
    public async Task CanFilterLexemeFormContains_AndSearch()
    {
        var results = await Api.SearchEntries(Banana, new(Filter: new() { GridifyFilter = "LexemeForm[en]=*nan" })).ToArrayAsync();
        results.Select(e => e.LexemeForm["en"]).Should().BeEquivalentTo(Banana);
    }

    [Fact]
    public async Task CanFilterGlossNull()
    {
        var results = await Api.GetEntries(new(Filter: new() { GridifyFilter = "Senses.Gloss[en]=null" })).ToArrayAsync();
        /// No entries have a gloss of "null"
        /// <see cref="Filtering.EntryFilter.NewMapper"/> and <see cref="NullAndEmptyQueryEntryTestsBase"/>
        results.Select(e => e.LexemeForm["en"]).Should().BeEmpty();
    }

    [Fact]
    public async Task CanFilterGlossEmptyOrNull()
    {
        var results = await Api.GetEntries(new(Filter: new() { GridifyFilter = "Senses.Gloss[en]=" })).ToArrayAsync();
        results.Select(e => e.LexemeForm["en"]).Should().BeEquivalentTo(Peach);
    }

    [Fact]
    public async Task CanFilterGlossEmptyOrNull_AndSearch()
    {
        var results = await Api.SearchEntries(Peach, new(Filter: new() { GridifyFilter = "Senses.Gloss[en]=" })).ToArrayAsync();
        results.Select(e => e.LexemeForm["en"]).Should().BeEquivalentTo(Peach);
    }

    [Fact]
    public async Task CanFilterGlossEqualsFruit()
    {
        var results = await Api.GetEntries(new(Filter: new() { GridifyFilter = "Senses.Gloss[en]=Fruit" })).ToArrayAsync();
        results.Select(e => e.LexemeForm["en"]).Should().BeEquivalentTo(Banana, Kiwi);
    }

    [Fact]
    public async Task CanFilterGlossEqualsFruit_AndSearch()
    {
        var results = await Api.SearchEntries(Banana, new(Filter: new() { GridifyFilter = "Senses.Gloss[en]=Fruit" })).ToArrayAsync();
        results.Select(e => e.LexemeForm["en"]).Should().BeEquivalentTo(Banana);
    }

    [Fact]
    public async Task CanFilterLexemeContainsAAndNoComplexFormTypes()
    {
        var results = await Api.GetEntries(new(Filter: new() { GridifyFilter = "LexemeForm[en]=*a/i, ComplexFormTypes=null" })).ToArrayAsync();
        results.Select(e => e.LexemeForm["en"]).Should().BeEquivalentTo(Apple, Banana);
    }

    public static TheoryData<string, string?> TextOperatorData()
    {
        return new()
        {
            // no flag: case and diacritics must match
            { "#*ango", "Mango" },
            { "#*ANGO", null },
            { "#^Man", "Mango" },
            { "#^man", null },
            { "#$ngo", "Mango" },
            { "#$NGO", null },
            { "#=Mango", "Mango" },
            { "#=mango", null },
            { "#*кола", "Школа" },
            { "#*школ", null },
            { "#=café", "café" },
            // each comparison is anchored where it says
            { "#^ango", null },
            { "#$Man", null },
            { "#=Mang", null },
            { "#=ango", null },
            { "#i$MAN", null },
            { "#di^ANGO", null },
            { "#di=caf", null },
            // An accent in decomposed text is part of its letter
            { "#^caf", "café" },
            { "#^cafe", null },
            { "#*cafe", null },
            // i: ignores case in any script
            { "#i=школа", "Школа" },
            { "#i*школ", "Школа" },
            { "#i=łódź", "ŁÓDŹ" },
            { "#i*łód", "ŁÓDŹ" },
            { "#i=lodz", null },
            { "#i*lod", null },
            { "#i*ANGO", "Mango" },
            { "#i^man", "Mango" },
            { "#i$NGO", "Mango" },
            { "#i^cafe", null },
            { "#i*cafe", null },
            { "#i^CAFÉ", "café" },
            // Final sigma: "Σ" is the capital of both "σ" and "ς"
            { "#i*Σ", "φως" },
            { "#i$Σ", "φως" },
            { "#i=ΦΩΣ", "φως" },
            // Capital sharp S
            { "#i*STRAẞE", "STRAẞE" },
            { "#i=straße", "STRAẞE" },
            { "#i*strasse", null },
            // A combining iota subscript is a diacritic
            { "#i^α", null },
            { "#i=αι", null },
            { "#i=ᾼ", "ᾳ" },
            // like search, i also ignores variants such as the IPA aspiration mark
            { "#i=PHA", "pha" },
            { "#i=pʰa", "pha" },
            { "#=pʰa", null },
            // d: ignores diacritics, not case
            { "#d=cafe", "café" },
            { "#d^caf", "café" },
            { "#d*CAFE", null },
            { "#d=LODZ", "ŁÓDŹ" },
            { "#d=lodz", null },
            { "#d$ODZ", "ŁÓDŹ" },
            { "#d*ango", "Mango" },
            { "#d*ANGO", null },
            { "#d*afe", "café" },
            { "#d^LOD", "ŁÓDŹ" },
            // di: ignores both
            { "#di=cafe", "café" },
            { "#di^CAFE", "café" },
            { "#di*AFÉ", "café" },
            { "#di=lodz", "ŁÓDŹ" },
            { "#di*lod", "ŁÓDŹ" },
            { "#di$odz", "ŁÓDŹ" },
            { "#di*школ", "Школа" },
            { "#di=mango", "Mango" },
            { "#di^α", "ᾳ" },
            { "#di*xyz", null },
            // a vowel sign is a letter of its own, so its consonant can be found without it
            { "#^क", "काम" },
            { "#*क", "काम" },
            { "#i*क", "काम" },
            { "#d^क", "काम" },
            { "#di^क", "काम" },
            { "#di*क", "काम" },
            { "#di=क", null },
            // Thai: ko kai + sara am, which is a letter by category
            { "#di*\u0E01", "\u0E01\u0E33\u0E25\u0E31\u0E07" },
            { "#i^\u0E01", "\u0E01\u0E33\u0E25\u0E31\u0E07" },
            { "#di^\u0E01\u0E25", null },
            // Chakma: ka + i, a vowel sign outside the BMP
            { "#di^\U00011107", "\U00011107\U00011128" },
            { "#i*\U00011107", "\U00011107\U00011128" },
            // Hangul is stored as separate jamo, but a syllable is not found inside a longer one
            { "#di^가", null },
            { "#di*가", null },
            { "#i^각", "각자" },
            // an accent is part of its letter, which can't be found without it unless diacritics are ignored
            { "#i*fe", null },
            { "#i^CAF", "caf\u00e9" },
            // an accent in the value is matched like any other part of it
            { "#*e\u0301", "caf\u00e9" },
            { "#i*FE\u0301", "caf\u00e9" },
        };
    }

    private async Task CreateEntriesWithTextInEveryField(params string[] words)
    {
        foreach (var word in words)
        {
            await Api.CreateEntry(new Entry()
            {
                LexemeForm = { { "en", word } },
                CitationForm = { { "en", word } },
                LiteralMeaning = { { "en", new RichString(word) } },
                Note = { { "en", new RichString(word) } },
                Senses =
                [
                    new()
                    {
                        Gloss = { { "en", word } },
                        Definition = { { "en", new RichString(word) } },
                        ExampleSentences = [new() { Sentence = { { "en", new RichString(word) } } }]
                    }
                ]
            });
        }
    }

    [Theory]
    [MemberData(nameof(TextOperatorData))]
    public async Task CanFilterWithTextOperators(string opAndValue, string? expected)
    {
        await CreateEntriesWithTextInEveryField("Школа", "ŁÓDŹ", "Mango", "φως", "STRAẞE", "café", "pha", "ᾳ", "काम", "각자", "\u0E01\u0E33\u0E25\u0E31\u0E07", "\U00011107\U00011128");

        var results = await Api.GetEntries(new(Filter: new() { GridifyFilter = "LexemeForm[en]" + opAndValue })).ToArrayAsync();
        results.Select(e => e.LexemeForm["en"]).Should().BeEquivalentTo(expected is null ? [] : new[] { expected.Normalize(NormalizationForm.FormD) });
    }

    [Theory]
    [InlineData("LexemeForm[en]")]
    [InlineData("CitationForm[en]")]
    [InlineData("LiteralMeaning[en]")]
    [InlineData("Note[en]")]
    [InlineData("Senses.Gloss[en]")]
    [InlineData("Senses.Definition[en]")]
    [InlineData("Senses.ExampleSentences.Sentence[en]")]
    public async Task CanUseTextOperatorsOnEveryTextField(string field)
    {
        await CreateEntriesWithTextInEveryField("Mango", "café");

        async Task<string[]> Filter(string opAndValue)
        {
            var results = await Api.GetEntries(new(Filter: new() { GridifyFilter = field + opAndValue })).ToArrayAsync();
            return [.. results.Select(e => e.LexemeForm["en"])];
        }

        (await Filter("#di^CAFE")).Should().BeEquivalentTo("café".Normalize(NormalizationForm.FormD));
        (await Filter("#i=mango")).Should().BeEquivalentTo("Mango");
        (await Filter("#=mango")).Should().BeEmpty();
    }

    [Theory]
    // Hebrew: shalom, without and with points
    [InlineData("\u05E9\u05DC\u05D5\u05DD", "\u05E9\u05B8\u05C1\u05DC\u05D5\u05B9\u05DD")]
    // Arabic: kitab, without and with vowel marks
    [InlineData("\u0643\u062A\u0627\u0628", "\u0643\u0650\u062A\u064E\u0627\u0628")]
    public async Task IgnoringDiacriticsCoversPointedScripts(string plain, string pointed)
    {
        await CreateEntriesWithTextInEveryField(plain, pointed);
        string[] both = [plain.Normalize(NormalizationForm.FormD), pointed.Normalize(NormalizationForm.FormD)];

        async Task<string[]> Filter(string opAndValue)
        {
            var results = await Api.GetEntries(new(Filter: new() { GridifyFilter = "LexemeForm[en]" + opAndValue })).ToArrayAsync();
            return [.. results.Select(e => e.LexemeForm["en"])];
        }

        (await Filter("#d*" + plain)).Should().BeEquivalentTo(both);
        (await Filter("#d*" + pointed)).Should().BeEquivalentTo(both);
        (await Filter("#di=" + plain)).Should().BeEquivalentTo(both);
        (await Filter("#*" + plain)).Should().BeEquivalentTo([both[0]]);
        (await Filter("#i=" + pointed)).Should().BeEquivalentTo([both[1]]);
    }

    [Theory]
    [InlineData("#di^\u0915", true)]
    [InlineData("#di^\u0915\u093C", true)]
    [InlineData("#di*\u0915", true)]
    [InlineData("#d^\u0915", true)]
    [InlineData("#i^\u0915\u093C", true)]
    [InlineData("#i^\u0915", false)]
    [InlineData("#*\u0915", false)]
    public async Task AnAccentBeforeAVowelSignFollowsTheDiacriticsFlag(string opAndValue, bool found)
    {
        // qanun: ka + nukta (an accent) + aa (a vowel sign)
        var word = "\u0915\u093C\u093E\u0928\u0942\u0928";
        await CreateEntriesWithTextInEveryField(word);

        var results = await Api.GetEntries(new(Filter: new() { GridifyFilter = "LexemeForm[en]" + opAndValue })).ToArrayAsync();
        results.Select(e => e.LexemeForm["en"]).Should().BeEquivalentTo(found ? new[] { word.Normalize(NormalizationForm.FormD) } : []);
    }

    [Fact]
    public async Task TextOperatorsMatchAnySense()
    {
        await Api.CreateEntry(new Entry()
        {
            LexemeForm = { { "en", "two senses" } },
            Senses = [new() { Gloss = { { "en", "first" } } }, new() { Gloss = { { "en", "second" } } }]
        });

        var results = await Api.GetEntries(new(Filter: new() { GridifyFilter = "Senses.Gloss[en]#i=SECOND" })).ToArrayAsync();
        results.Select(e => e.LexemeForm["en"]).Should().BeEquivalentTo("two senses");
    }

    [Theory]
    [InlineData("(LexemeForm[fr]#di*)")]
    [InlineData("(LexemeForm[fr]#=)")]
    [InlineData("(Senses.Gloss[fr]#i^)")]
    public async Task TextOperatorsNeverMatchAFieldWithNoValue(string filter)
    {
        var results = await Api.GetEntries(new(Filter: new() { GridifyFilter = filter })).ToArrayAsync();
        results.Should().BeEmpty();
    }

    [Theory]
    [InlineData("MorphType#=Root")]
    [InlineData("Senses.PartOfSpeechId#i*a")]
    [InlineData("PublishIn.Id#=a")]
    [InlineData("Senses.SemanticDomains.Code#^1")]
    public async Task TextOperatorOnAFieldThatIsNotTextIsRejected(string filter)
    {
        var act = async () => await Api.GetEntries(new(Filter: new() { GridifyFilter = filter })).ToArrayAsync();
        (await act.Should().ThrowAsync<FluentValidation.ValidationException>()).WithMessage("*only works on text fields*");
    }

    [Theory]
    [InlineData("=PL", @"LexemeForm[en]#i*\=pl")]
    [InlineData("<archaic>", @"LexemeForm[en]#^\<arch")]
    [InlineData("*kata", @"LexemeForm[en]=\*kata")]
    public async Task CanFilterForAValueThatStartsLikeAnOperator(string word, string filter)
    {
        await CreateEntriesWithTextInEveryField(word, "kata");

        var results = await Api.GetEntries(new(Filter: new() { GridifyFilter = filter })).ToArrayAsync();
        results.Select(e => e.LexemeForm["en"]).Should().BeEquivalentTo(word);
    }

    [Fact]
    public async Task CanCombineTextOperators()
    {
        await CreateEntriesWithTextInEveryField("Школа", "Mango", "café");

        var results = await Api.GetEntries(new(Filter: new()
        {
            GridifyFilter = "(LexemeForm[en]#di*CAFE|LexemeForm[en]#i*школа),Senses.Gloss[en]#^c"
        })).ToArrayAsync();
        results.Select(e => e.LexemeForm["en"]).Should().BeEquivalentTo("café".Normalize(NormalizationForm.FormD));
    }

    [Fact]
    public async Task CanFilterForAValueThatStartsLikeATextOperator()
    {
        await CreateEntriesWithTextInEveryField("#*starred", "starred");

        // Gridify skips the space, so the # still sits where an operator could start
        var results = await Api.GetEntries(new(Filter: new() { GridifyFilter = @"LexemeForm[en]#^ \#*star" })).ToArrayAsync();
        results.Select(e => e.LexemeForm["en"]).Should().BeEquivalentTo("#*starred");
    }

    [Fact]
    public async Task AValueThatStartsLikeATextOperatorMustBeEscaped()
    {
        await CreateEntriesWithTextInEveryField("#*starred");

        var act = async () => await Api.GetEntries(new(Filter: new() { GridifyFilter = "LexemeForm[en]=#*starred" })).ToArrayAsync();
        await act.Should().ThrowAsync<Gridify.GridifyFilteringException>();

        var results = await Api.GetEntries(new(Filter: new() { GridifyFilter = @"LexemeForm[en]=\#*starred" })).ToArrayAsync();
        results.Select(e => e.LexemeForm["en"]).Should().BeEquivalentTo("#*starred");
    }

    [Fact]
    public async Task CanFilterExampleSentenceText()
    {
        var results = await Api.GetEntries(new(Filter: new() { GridifyFilter = "Senses.ExampleSentences.Sentence[en]=*phone" })).ToArrayAsync();
        results.Select(e => e.LexemeForm["en"]).Should().BeEquivalentTo(Banana);
    }

    [Fact]
    public async Task CanFilterExampleSentenceText_AndSearch()
    {
        var results = await Api.SearchEntries(Banana, new(Filter: new() { GridifyFilter = "Senses.ExampleSentences.Sentence[en]=*phone" })).ToArrayAsync();
        results.Select(e => e.LexemeForm["en"]).Should().BeEquivalentTo(Banana);
    }

    [Fact]
    public async Task CanFilterToExampleSentenceWithMissingSentence()
    {
        var results = await Api
            .GetEntries(new(Filter: new() { GridifyFilter = "Senses.ExampleSentences.Sentence[es]=" })).ToArrayAsync();
        //Senses.ExampleSentences=null matches entries which have senses but no examples
        //it does not include Apple because it has no senses, to include it a filter Senses=null is needed
        results.Select(e => e.LexemeForm["en"]).Should().BeEquivalentTo(Kiwi, Banana);
    }

    [Theory]
    [InlineData("a", "a", true)]
    [InlineData("a", "A")]
    [InlineData("A", "Ã")]
    [InlineData("ap", "apple")]
    [InlineData("ap", "APPLE")]
    [InlineData("ing", "walking")]
    [InlineData("ing", "WALKING")]
    [InlineData("Ãp", "Ãpple")]
    [InlineData("Ãp", "ãpple")]
    [InlineData("ap", "Ãpple")]
    [InlineData("app", "Ãpple")]//crdt fts only kicks in at 3 chars
    [InlineData("Ã", "A")]
    [InlineData("É", "È")]
    [InlineData("báná", "bana")]
    [InlineData("b̀a", "b̀a", true)] // no precomposed b̀, so 3 chars in NFC but only 2 letters for fts
    [InlineData("한글", "한글자")] // 2 syllables but 6 jamo in NFD
    [InlineData("й", "й")] // D, C
    [InlineData("й", "й")] // C, D
    [InlineData("й", "й", true)] // C, C
    [InlineData("й", "й", true)] // D, D
    [InlineData("ймыл", "ймыл")] // D, C
    [InlineData("ймыл", "ймыл")] // C, D
    [InlineData("ймыл", "ймыл", true)] // C, C
    [InlineData("ймыл", "ймыл", true)] // D, D
    public async Task SuccessfulMatches(string searchTerm, string word, bool identical = false)
    {
        // identical is to make the test cases more readable when they only differ in their normalization
        (searchTerm == word).Should().Be(identical);
        await Api.CreateEntry(new Entry { LexemeForm = { ["en"] = word } });
        var words = await Api.SearchEntries(searchTerm).Select(e => e.LexemeForm["en"]).ToArrayAsync();
        words.Should().NotBeEmpty();
        // The API normalizes to NFD on write, so results should be NFD regardless of input
        words.Should().Contain(word.Normalize(NormalizationForm.FormD));
    }

    [Theory]
    [InlineData("a", "b")]
    [InlineData("ab", "b")]
    [InlineData("apple", "orange")] // Completely different words
    public async Task NegativeMatches(string searchTerm, string word)
    {
        await Api.CreateEntry(new Entry { LexemeForm = { ["en"] = word } });
        var words = await Api.SearchEntries(searchTerm).Select(e => e.LexemeForm["en"]).ToArrayAsync();
        words.Should().NotContain(word);
        words.Should().NotContain(word.Normalize(NormalizationForm.FormD));
    }

    [Theory]
    [InlineData("words ")]
    [InlineData(" neele")]
    [InlineData("\t neele \u00A0")]
    [InlineData("ne ")] //crdt fts only kicks in at 3 chars
    [InlineData("two words ")]
    public async Task SpacesAroundTheSearchTextAreIgnored(string searchTerm)
    {
        var entry = await Api.CreateEntry(new Entry { LexemeForm = { ["en"] = "neele two words" } });
        (await Api.SearchEntries(searchTerm).Select(e => e.Id).ToArrayAsync()).Should().Equal(entry.Id);
        (await Api.CountEntries(searchTerm)).Should().Be(1);
        (await Api.GetEntryIndex(entry.Id, searchTerm)).Should().Be(0);
    }

    [Fact]
    public async Task OnlySpacesIsNoSearch()
    {
        var all = await Api.CountEntries();
        (await Api.CountEntries("  ")).Should().Be(all);
        (await Api.SearchEntries("  ").CountAsync()).Should().Be(all);
    }

    [Theory]
    [InlineData("a", "a", true)]
    [InlineData("a", "A", true)]
    [InlineData("a", "Ã", false)]
    [InlineData("ba", "bá", false)]
    [InlineData("bana", "bana", true)]//crdt fts only kicks in at 3 chars
    [InlineData("bana", "BANA", true)]
    [InlineData("bana", "báná", false)]
    [InlineData("báná", "báná", true)]
    [InlineData("báná", "bàná", false)]
    [InlineData("báná", "bana", false)]
    public async Task MatchDiacritics(string searchTerm, string word, bool shouldMatch)
    {
        var entry = await Api.CreateEntry(new Entry { LexemeForm = { ["en"] = word } });
        var options = new QueryOptions(MatchDiacritics: true);
        var ids = await Api.SearchEntries(searchTerm, options).Select(e => e.Id).ToArrayAsync();
        var count = await Api.CountEntries(searchTerm, options);
        var index = await Api.GetEntryIndex(entry.Id, searchTerm, new IndexQueryOptions(MatchDiacritics: true));
        if (shouldMatch)
        {
            ids.Should().Contain(entry.Id);
            index.Should().BeGreaterThanOrEqualTo(0);
        }
        else
        {
            ids.Should().NotContain(entry.Id);
            index.Should().Be(-1);
        }
        count.Should().Be(ids.Length);
    }

    [Theory]
    [InlineData("tan")]
    [InlineData("ta")]//non fts search
    public async Task MatchDiacritics_SearchRelevanceOrder(string searchTerm)
    {
        // with MatchDiacritics, tán's headword doesn't match "tan" at all; only its gloss keeps it in the results, below headword matches
        var tán = await Api.CreateEntry(new Entry { LexemeForm = { ["en"] = "tán" }, Senses = [new Sense { Gloss = { ["en"] = searchTerm } }] });
        var matan = await Api.CreateEntry(new Entry { LexemeForm = { ["en"] = "matan" } });
        Guid[] ids = [tán.Id, matan.Id];

        var forgiving = await Api.SearchEntries(searchTerm, new(new(SortField.SearchRelevance)))
            .Where(e => ids.Contains(e.Id)).Select(e => e.Id).ToArrayAsync();
        forgiving.Should().Equal(tán.Id, matan.Id);

        var exact = await Api.SearchEntries(searchTerm, new(new(SortField.SearchRelevance), MatchDiacritics: true))
            .Where(e => ids.Contains(e.Id)).Select(e => e.Id).ToArrayAsync();
        exact.Should().Equal(matan.Id, tán.Id);
    }

    [Fact]
    public async Task CanSearchTextLongerThanTheStackBuffer()
    {
        var gloss = new string('x', 2000) + "nééle";
        var entry = await Api.CreateEntry(new Entry { LexemeForm = { ["en"] = "long" }, Senses = [new Sense { Gloss = { ["en"] = gloss } }] });
        var ids = await Api.SearchEntries("neele").Select(e => e.Id).ToArrayAsync();
        ids.Should().Contain(entry.Id);
    }

    [Theory]
    [InlineData("bá", "bana", "bána")]//non fts search
    [InlineData("ná", "bana", "baná")]//non fts search
    [InlineData("báná", "bana", "báná")]
    [InlineData("aná", "kbana", "kbaná")]
    public async Task SearchRelevanceOrder_ExactDiacriticsFirst(string searchTerm, string otherWord, string exactWord)
    {
        var other = await Api.CreateEntry(new Entry { LexemeForm = { ["en"] = otherWord } });
        var exact = await Api.CreateEntry(new Entry { LexemeForm = { ["en"] = exactWord } });
        Guid[] ids = [other.Id, exact.Id];

        var results = await Api.SearchEntries(searchTerm, new(new(SortField.SearchRelevance)))
            .Where(e => ids.Contains(e.Id)).Select(e => e.Id).ToArrayAsync();
        results.Should().Equal(exact.Id, other.Id);
    }

    [Theory]
    [InlineData("word1", "word1", "word1")]
    [InlineData("app", "app,apple,banana", "app,apple")]
    [InlineData("apple", "app,apple,banana", "apple")]
    [InlineData("att", "battery,att,attack,zatt,rap:pratt", "att,attack,zatt,battery,rap")]
    [InlineData("a", "a,da,ma,aa,c:a,ti:a", "a,aa,da,ma,c,ti")]//test non fts search
    [InlineData("ap", "app,apple,banana", "app,apple")]//test non fts search
    [InlineData("at", "battery,att,attack,zatt,rap:pratt", "att,attack,zatt,battery,rap")] //test non fts search
    // matching headwords trump glosses, even if the headword match is penalized for other long fields
    [InlineData("aap", "maap-aap,maap,liaap,aap:to-penalize-the-bm25-rank-this-gloss-is-very-very-very-very-very-very-very-very-very-long", "aap,maap,liaap,maap-aap")]
    // matching headwords of the same length are ordered alphabetically
    [InlineData("aap", "aap,baap:penalize-so-it-should-come-after-caap,caap", "aap,baap,caap")]
    public async Task RankedOrder(string searchTerm, string wordsAndGlosses, string expectedOrder)
    {
        var ids = new HashSet<Guid>();
        var wordsAndGlossesSplit = wordsAndGlosses.Split(",").Select(w => w.Split(":"));
        foreach (var wordAndGloss in Faker.Faker.Random.Shuffle(wordsAndGlossesSplit))
        {
            wordAndGloss.Should().HaveCountLessThanOrEqualTo(2);
            var word = wordAndGloss[0];
            var id = Guid.NewGuid();
            ids.Add(id);
            var entry = new Entry() { Id = id, LexemeForm = { { "en", word } } };
            if (wordAndGloss.Length > 1)
                entry.Senses.Add(new Sense() { Gloss = { { "en", wordAndGloss[1] } } });
            await Api.CreateEntry(entry);
        }
        var result = await Api.SearchEntries(searchTerm, new(new(SortField.SearchRelevance)))
            .Where(e => ids.Contains(e.Id))//only include entries from this test
            .Select(e => e.LexemeForm["en"])
            .ToArrayAsync();
        string.Join(",", result).Should().Be(expectedOrder);
    }

    // "word:gloss|word:gloss/another gloss", listed in the wanted order. The words are named so that ordering them by length or alphabet fails.
    [Theory]
    [InlineData("house", "bbbb:house|aa:big house")]
    [InlineData("HOUSE", "bbb:House|aa:houses")]
    [InlineData("ete", "bbb:\u00E9t\u00E9|aa:eter")]
    [InlineData("\u00E9t\u00E9", "bbb:ete|aa:\u00E9t\u00E9s")]
    [InlineData("flor", "bbb:flor|aa:fl\u00F3r|a:flor, rosa")] // exact diacritics first, as in the word
    [InlineData("big house", "bbb:big house|aa:a big house")]
    [InlineData("house", "longhouse|longhouses:shed|aa:house")] // matches in the word stay first
    // the best gloss of a word counts
    [InlineData("house", "bbb:a very long gloss with house/house|aa:houses")]
    [InlineData("house", "bbb:fr=house|aa:en=houses")]
    // a gloss can be a list; one that is exactly the search goes before that
    [InlineData("house", "ccc:house|bbb:house; hut|bbbb:hut, house|bbbbb:hut\u060C house|aa:houses")]
    [InlineData("hut, house", "bbb:hut, house|aa:a hut, house")]
    // then the less there is besides the search
    [InlineData("berr", "bbb:berry|aa:cranberry")]
    [InlineData("house", "ccc:houses|bbb:hut, warehouse|aa:a house that belongs to the chief")]
    // a whole word before a part of another one
    [InlineData("eat", "ccc:eat|bbb:to eat|aa:heat")]
    [InlineData("eat", "bbb:heat eat|aa:beaters")]
    [InlineData("eau", "bbb:de l'eau|aa:beau")]
    [InlineData("tage", "bbb:un tage|aa:e\u0301tage")]
    [InlineData("go", "bbb:to go|aa:goat")]
    // the same gloss: shorter words, then alphabetical
    [InlineData("house", "a:house|ab:house|ac:House|bbb:house")]
    // too short for the full text search
    [InlineData("ox", "bbb:ox|cccc:cow, ox|aa:foxes")]
    [InlineData("x", "bbb:x|aa:ox")]
    public async Task RankedOrder_Glosses(string searchTerm, string wordsAndGlosses)
    {
        if (wordsAndGlosses.Contains("fr="))
            await Api.CreateWritingSystem(new WritingSystem { Id = Guid.NewGuid(), WsId = "fr", Name = "fr", Abbreviation = "fr", Font = "Arial", Type = WritingSystemType.Analysis });
        var entries = wordsAndGlosses.Split('|').Select(w => w.Split(':')).Select(w => new Entry
        {
            Id = Guid.NewGuid(),
            LexemeForm = { ["en"] = w[0] },
            Senses = [.. w.Skip(1).SelectMany(glosses => glosses.Split('/')).Select(g => g.Split('=')).Select(g => new Sense { Gloss = { [g.Length > 1 ? g[0] : "en"] = g[^1] } })],
        }).ToArray();
        foreach (var entry in Faker.Faker.Random.Shuffle(entries)) await Api.CreateEntry(entry);

        var options = new QueryOptions(new(SortField.SearchRelevance));
        var expected = entries.Select(e => e.LexemeForm["en"]).ToArray();
        (await Api.SearchEntries(searchTerm, options).Select(e => e.LexemeForm["en"]).ToArrayAsync()).Should().Equal(expected);
        for (var i = 0; i < expected.Length; i++)
        {
            (await Api.SearchEntries(searchTerm, options with { Offset = i, Count = 1 }).Select(e => e.LexemeForm["en"]).ToArrayAsync()).Should().Equal(expected[i]);
            (await Api.GetEntryIndex(entries[i].Id, searchTerm, new IndexQueryOptions(options.Order))).Should().Be(i);
        }
    }

    [Fact]
    public async Task RankedOrder_TheBestLanguageOfAGlossCounts()
    {
        await Api.CreateWritingSystem(new WritingSystem { Id = Guid.NewGuid(), WsId = "fr", Name = "fr", Abbreviation = "fr", Font = "Arial", Type = WritingSystemType.Analysis });
        await Api.CreateEntry(new Entry { LexemeForm = { ["en"] = "aa" }, Senses = [new Sense { Gloss = { ["en"] = "houses" } }] });
        await Api.CreateEntry(new Entry { LexemeForm = { ["en"] = "bbb" }, Senses = [new Sense { Gloss = { ["en"] = "house", ["fr"] = "a large house for many" } }] });
        await Api.CreateEntry(new Entry { LexemeForm = { ["en"] = "ccc" }, Senses = [new Sense { Gloss = { ["en"] = "a large house for many", ["fr"] = "house" } }] });

        (await Api.SearchEntries("house", new QueryOptions(new(SortField.SearchRelevance))).Select(e => e.LexemeForm["en"]).ToArrayAsync()).Should().Equal("bbb", "ccc", "aa");
    }

    [Theory]
    [InlineData("house")]
    [InlineData("ho")] // too short for the full text search
    public async Task RankedOrder_OtherFormsOfTheWordComeBeforeGlosses(string searchTerm)
    {
        await Api.CreateEntry(new Entry { LexemeForm = { ["en"] = "aa" }, Senses = [new Sense { Gloss = { ["en"] = searchTerm } }] });
        await Api.CreateEntry(new Entry { LexemeForm = { ["en"] = "a housing, not a houseboat" }, CitationForm = { ["en"] = "ccc" } });
        await Api.CreateEntry(new Entry { LexemeForm = { ["en"] = "house" }, CitationForm = { ["en"] = "bbbb" }, Senses = [new Sense { Gloss = { ["en"] = "a house" } }] });

        var results = await Api.SearchEntries(searchTerm, new(new(SortField.SearchRelevance))).Select(e => e.CitationForm["en"] ?? "").ToArrayAsync();
        results.Should().Equal("ccc", "bbbb", "");
    }

    [Theory]
    [InlineData("house", ExtraSearchFields.None)]
    [InlineData("ho", ExtraSearchFields.None)] // too short for the full text search
    [InlineData("house", ExtraSearchFields.Definition)]
    public async Task RankedOrder_WordsThatLookTheSame_AreInTheOrderOfTheirMorphTypes(string searchTerm, ExtraSearchFields fields)
    {
        MorphTypeKind[] morphTypes = [MorphTypeKind.Stem, MorphTypeKind.Prefix, MorphTypeKind.Suffix];
        // the ids are in the opposite order
        foreach (var (i, morphType) in morphTypes.Index())
        {
            await Api.CreateEntry(new Entry
            {
                Id = new Guid(9 - i, 0, 0, new byte[8]), MorphType = morphType, LexemeForm = { ["en"] = "aa" },
                Senses = [new Sense { Gloss = { ["en"] = "house" } }],
            });
        }

        var options = new QueryOptions(new(SortField.SearchRelevance)) { SearchFields = fields };
        (await Api.SearchEntries(searchTerm, options).Select(e => e.MorphType).ToArrayAsync()).Should().Equal(morphTypes);
    }

    [Fact]
    public async Task RankedOrder_MatchDiacritics_AppliesToGlosses()
    {
        await Api.CreateEntry(new Entry { LexemeForm = { ["en"] = "aa" }, Senses = [new Sense { Gloss = { ["en"] = "ete" } }, new Sense { Gloss = { ["en"] = "un \u00E9t\u00E9" } }] });
        await Api.CreateEntry(new Entry { LexemeForm = { ["en"] = "bbb" }, Senses = [new Sense { Gloss = { ["en"] = "\u00E9t\u00E9" } }] });

        var results = await Api.SearchEntries("\u00E9t\u00E9", new(new(SortField.SearchRelevance), MatchDiacritics: true)).Select(e => e.LexemeForm["en"]).ToArrayAsync();
        results.Should().Equal("bbb", "aa");
    }

    [Fact]
    public async Task RankedOrder_OtherFieldsDoNotMoveGlosses()
    {
        var text = new RichString(string.Join(" ", Enumerable.Repeat("a long text about something else", 20)), "en");
        await Api.CreateEntry(new Entry
        {
            LexemeForm = { ["en"] = "aa" },
            Senses = [new Sense { Gloss = { ["en"] = "house" }, Definition = { ["en"] = text }, ExampleSentences = [new ExampleSentence { Sentence = { ["en"] = text } }] }]
        });
        await Api.CreateEntry(new Entry { LexemeForm = { ["en"] = "bbb" }, Senses = [new Sense { Gloss = { ["en"] = "house" } }] });
        await Api.CreateEntry(new Entry { LexemeForm = { ["en"] = "a" }, Senses = [new Sense { Definition = { ["en"] = new RichString("house", "en") } }] });
        await Api.CreateEntry(new Entry { LexemeForm = { ["en"] = "cccc" }, Senses = [new Sense { Gloss = { ["en"] = "a house of many words" } }] });

        var options = new QueryOptions(new(SortField.SearchRelevance)) { SearchFields = ExtraSearchFields.All };
        var results = await Api.SearchEntries("house", options).Select(e => e.LexemeForm["en"]).ToArrayAsync();
        results.Should().Equal("aa", "bbb", "cccc", "a");
    }

    [Theory]
    [InlineData("word1", "word1", "word1")]
    [InlineData("app", "app,apple,banana", "app,apple")]
    [InlineData("apple", "app,apple,banana", "apple")]
    [InlineData("att", "battery,att,attack,zatt,rap:pratt", "att,attack,battery,rap,zatt")]
    [InlineData("a", "a,da,ma,aa,c:a,ti:a", "a,aa,c,da,ma,ti")]//test non fts search
    [InlineData("ap", "app,apple,banana", "app,apple")] //test non fts search
    [InlineData("at", "battery,att,attack,zatt,rap:pratt", "att,attack,battery,rap,zatt")] //test non fts search
    public async Task HeadwordOrder(string searchTerm, string wordsAndGlosses, string expectedOrder)
    {
        var ids = new HashSet<Guid>();
        var wordsAndGlossesSplit = wordsAndGlosses.Split(",").Select(w => w.Split(":"));
        foreach (var wordAndGloss in Faker.Faker.Random.Shuffle(wordsAndGlossesSplit))
        {
            wordAndGloss.Should().HaveCountLessThanOrEqualTo(2);
            var word = wordAndGloss[0];
            var id = Guid.NewGuid();
            ids.Add(id);
            var entry = new Entry() { Id = id, LexemeForm = { { "en", word } } };
            if (wordAndGloss.Length > 1)
                entry.Senses.Add(new Sense() { Gloss = { { "en", wordAndGloss[1] } } });
            await Api.CreateEntry(entry);
        }

        var result = (await Api.SearchEntries(searchTerm, new(new(SortField.Headword)))
                .ToArrayAsync())
                .Where(e => ids.Contains(e.Id)) //only include entries from this test
                .Select(e => e.LexemeForm["en"]);
        string.Join(",", result).Should().Be(expectedOrder);
    }

    [Theory]
    [InlineData("a;", "a;test")]  // Non-FTS search (2 chars total)
    [InlineData("abc;", "abc;test")] // FTS search (4 chars total)
    [InlineData("a:", "a:test")]  // Non-FTS with colon (2 chars total)
    [InlineData("abc:", "abc:test")] // FTS with colon (4 chars total)
    [InlineData("a\"", "a\"test")] // Non-FTS with quote (2 chars total)
    [InlineData("abc\"", "abc\"test")] // FTS with quote (4 chars total)
    [InlineData("a'", "a'test")]  // Non-FTS with apostrophe (U+0027, 2 chars total)
    [InlineData("abc'", "abc'test")] // FTS with apostrophe (U+0027, 4 chars total)
    public async Task PunctuationWorks(string searchTerm, string word)
    {
        await Api.CreateEntry(new Entry { LexemeForm = { ["en"] = word } });
        var results = await Api.SearchEntries(searchTerm).Select(e => e.LexemeForm["en"]).ToArrayAsync();
        results.Should().Contain(word);
    }

    // This test guards against the mistake of only matching on headword
    [Theory]
    [InlineData("mango")] // FTS
    [InlineData("m")] // non-FTS
    public async Task SearchEntries_MatchesLexeme(string searchTerm)
    {
        var prefixQuery = $"{searchTerm}-";
        var lexemeOnlyMatchEntry = await Api.CreateEntry(new Entry
        {
            LexemeForm = { ["en"] = "mango" },
            CitationForm = { ["en"] = "zzzzzzzz" },
            MorphType = MorphTypeKind.Stem,
        });
        var lexemeOnlyMatchWithMorphToken = await Api.CreateEntry(new Entry
        {
            LexemeForm = { ["en"] = "mango" },
            CitationForm = { ["en"] = "zzzzzzzz" },
            MorphType = MorphTypeKind.Prefix,
        });
        var entries = await Api.SearchEntries(searchTerm).ToArrayAsync();
        entries.Should().Contain(e => e.Id == lexemeOnlyMatchEntry.Id);
        entries.Should().Contain(e => e.Id == lexemeOnlyMatchWithMorphToken.Id);
    }

    [Theory]
    [InlineData("mango-")] // FTS
    [InlineData("o-")] // non-FTS
    public async Task SearchEntries_CitationFormOverridesMorphTokens(string searchTerm)
    {
        var prefixQuery = $"{searchTerm}-";
        var entryWithOverriddenMorphToken = await Api.CreateEntry(new Entry
        {
            LexemeForm = { ["en"] = "mango" },
            // citation form overrides "mango-"
            CitationForm = { ["en"] = "zzzzzzzz" },
            MorphType = MorphTypeKind.Prefix,
        });
        var entries = await Api.SearchEntries(searchTerm).ToArrayAsync();
        entries.Should().NotContain(e => e.Id == entryWithOverriddenMorphToken.Id);
    }

    [Theory]
    [InlineData("mango-")] // FTS
    [InlineData("o-")] // non-FTS
    public async Task MorphTokenSearch_FindsPrefixEntry(string searchTerm)
    {
        var id = Guid.NewGuid();
        await Api.CreateEntry(new Entry { Id = id, LexemeForm = { ["en"] = "mango" }, MorphType = MorphTypeKind.Prefix });

        var results = await Api.SearchEntries(searchTerm).ToArrayAsync();
        results.Should().Contain(e => e.Id == id);
    }

    [Theory]
    [InlineData("-mango")] // FTS
    [InlineData("-m")] // non-FTS
    public async Task MorphTokenSearch_FindsSuffixEntry(string searchTerm)
    {
        var id = Guid.NewGuid();
        await Api.CreateEntry(new Entry { Id = id, LexemeForm = { ["en"] = "mango" }, MorphType = MorphTypeKind.Suffix });

        var results = await Api.SearchEntries(searchTerm).ToArrayAsync();
        results.Should().Contain(e => e.Id == id);
    }

    [Fact]
    public async Task MorphTokenSearch_DoesNotMatchWithoutToken()
    {
        await Api.CreateEntry(new Entry { LexemeForm = { ["en"] = "mango" }, MorphType = MorphTypeKind.Root });

        // Searching for "-mango" should NOT match a Root entry (no morph tokens)
        var results = await Api.SearchEntries("mango-").Select(e => e.LexemeForm["en"]).ToArrayAsync();
        results.Should().NotContain("mango");
    }

    [Theory]
    [InlineData("mango", SortField.Headword)] // FTS
    [InlineData("m", SortField.Headword)] // non-FTS
    [InlineData("mango", SortField.SearchRelevance)] // FTS
    [InlineData("m", SortField.SearchRelevance)] // non-FTS
    public async Task SearchEntries_EntryWithNoMorphType_Works(string searchTerm, SortField sortField)
    {
        // MorphType.Unknown will likely not be included in the morph-type DB-table
        var id = Guid.NewGuid();
        await Api.CreateEntry(new Entry { Id = id, LexemeForm = { ["en"] = "mango" }, MorphType = MorphTypeKind.Unknown });
        var results = await Api.SearchEntries(searchTerm, new(new(sortField))).ToArrayAsync();
        results.Should().Contain(e => e.Id == id);
    }
}

// A seperate class to preserve the readability of the results in the main test class
public abstract class NullAndEmptyQueryEntryTestsBase : MiniLcmTestBase
{
    private readonly string Apple = "Apple";
    private readonly string Null = string.Empty; // nulls get normalized to empty strings
    private readonly string EmptyString = string.Empty;
    private readonly string NullString = "null";

    public override async Task InitializeAsync()
    {
        await base.InitializeAsync();
        await Api.CreateEntry(new Entry() { LexemeForm = { { "en", Apple } } });
        // null / missing key
        await Api.CreateEntry(new Entry());
        // blank - via BaseApi, because validation rejects empty values, but existing projects still contain them
        await BaseApi.CreateEntry(new Entry() { LexemeForm = { ["en"] = EmptyString } });
        // null string
        await Api.CreateEntry(new Entry() { LexemeForm = { ["en"] = NullString } });
    }

    [Fact]
    public async Task CanFilterIsNullOrEmpty()
    {
        var results = await Api.GetEntries(new(Filter: new() { GridifyFilter = "LexemeForm[en]=" })).ToArrayAsync();
        results.Select(e => e.LexemeForm["en"]).Should().BeEquivalentTo(Null, EmptyString);
    }

    [Fact]
    public async Task CanFilterIsNotNullOrEmpty()
    {
        var results = await Api.GetEntries(new(Filter: new() { GridifyFilter = "LexemeForm[en]!=" })).ToArrayAsync();
        results.Select(e => e.LexemeForm["en"]).Should().BeEquivalentTo(Apple, NullString);
    }

    [Fact]
    public async Task CanFilterEqualsNullString()
    {
        var results = await Api.GetEntries(new(Filter: new() { GridifyFilter = "LexemeForm[en]=null" })).ToArrayAsync();
        results.Select(e => e.LexemeForm["en"]).Should().BeEquivalentTo(NullString);
    }

    [Fact]
    public async Task CanFilterNotEqualsNullString()
    {
        var results = await Api.GetEntries(new(Filter: new() { GridifyFilter = "LexemeForm[en]!=null" })).ToArrayAsync();
        // Sadly the != operator isn't consistent, but it's an edge case that probably isn't crucial:
        // crdt logic: key exists (and/or value is not null, I'm not sure exactly) && LexemeForm[en] != "null"
        // fwdata logic: LexemeForm[en] != "null"
        // i.e. the entry that doesn't have LexemeForm[en] at all, is only included in the fwdata results
        results.Select(e => e.LexemeForm["en"]).Should().BeSubsetOf([Apple, Null, EmptyString]);
        results.Count().Should().BeInRange(2, 3);
    }

    [Fact]
    public async Task CanFilterContainsNullString()
    {
        var results = await Api.GetEntries(new(Filter: new() { GridifyFilter = "LexemeForm[en]=*null" })).ToArrayAsync();
        results.Select(e => e.LexemeForm["en"]).Should().BeEquivalentTo(NullString);
    }
}
