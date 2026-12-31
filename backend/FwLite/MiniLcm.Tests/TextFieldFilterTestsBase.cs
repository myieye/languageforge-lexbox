namespace MiniLcm.Tests;

/// <summary>Conformance tests for filters on one text field, above all "is empty" in several writing systems</summary>
public abstract class TextFieldFilterTestsBase : MiniLcmTestBase
{
    private const string Gloss = "Senses.Gloss", Definition = "Senses.Definition", Note = "Note", Sentence = "Senses.ExampleSentences.Sentence",
        Translation = "Senses.ExampleSentences.Translations.Text";

    public override async Task InitializeAsync()
    {
        await base.InitializeAsync();
        await Api.CreateWritingSystem(new WritingSystem { Id = Guid.NewGuid(), WsId = "fr", Name = "fr", Abbreviation = "fr", Font = "Arial", Type = WritingSystemType.Analysis });

        await Create("bare", null);
        await Create("full", Text(("en", "seen at a river"), ("fr", "vu")), Texts(("en", "River bank"), ("fr", "rive")));
        await Create("onlyFr", Text(("fr", "rivière, (nord)|a")), Texts(("fr", "rivière")));
        await Create("halves", null, Texts(("en", "dog")), Texts(("fr", "chien")));
        await Create("oneLacks", null, Texts(("en", "driver")), Texts());
        // what someone emptied, and a text in two parts
        await Create("blank", Text(("en", ""), ("fr", "")), Texts(("en", ""), ("fr", "")));
        await Create("spans", new RichMultiString { ["en"] = new RichString([new RichSpan { Text = "riv", Ws = "en" }, new RichSpan { Text = "er", Ws = "en", Bold = RichTextToggle.On }]) });
    }

    private static RichMultiString Text(params (string Ws, string Text)[] texts)
    {
        var value = new RichMultiString();
        foreach (var (ws, text) in texts) value[ws] = new RichString(text, ws);
        return value;
    }

    /// <summary>The same texts in each field of a sense and its example</summary>
    private static Sense Texts(params (string Ws, string Text)[] texts)
    {
        var gloss = new MultiString();
        foreach (var (ws, text) in texts) gloss[ws] = text;
        return new Sense
        {
            Gloss = gloss,
            Definition = Text(texts),
            ExampleSentences = [new ExampleSentence { Sentence = Text(texts), Translations = [new Translation { Text = Text(texts) }] }]
        };
    }

    private Task Create(string word, RichMultiString? note, params Sense[] senses) =>
        BaseApi.CreateEntry(new Entry { LexemeForm = { ["en"] = word }, Note = note ?? new(), Senses = [.. senses] }, CreateEntryOptions.AsIs);

    private async Task<string[]> Filter(string filter)
    {
        var options = new QueryOptions(new SortOptions(SortField.Headword, "en"), Filter: new() { GridifyFilter = filter });
        var results = await Api.GetEntries(options).Select(e => e.LexemeForm["en"]).ToArrayAsync();
        (await Api.CountEntries(null, options)).Should().Be(results.Length);
        return results;
    }

    public static TheoryData<string> RepeatedFields => [Gloss, Definition, Sentence, Translation];

    [Theory]
    [MemberData(nameof(RepeatedFields))]
    public async Task IsEmpty_FindsAWordWithOneThatHasNoTextInAnyOfTheWritingSystems(string field)
    {
        (await Filter($"{field}[en fr]=")).Should().Equal("blank", "oneLacks");
        (await Filter($"{field}[en]=")).Should().Equal("blank", "halves", "oneLacks", "onlyFr");
        (await Filter($"{field}[fr]=")).Should().Equal("blank", "halves", "oneLacks");
    }

    [Theory]
    [MemberData(nameof(RepeatedFields))]
    public async Task IsNotEmpty_FindsAWordWithOneThatHasText(string field)
    {
        (await Filter($"{field}[en fr]!=")).Should().Equal("full", "halves", "oneLacks", "onlyFr");
        (await Filter($"{field}[en]!=")).Should().Equal("full", "halves", "oneLacks");
    }

    [Fact]
    public async Task IsEmpty_OfAFieldThatAWordHasOnce()
    {
        (await Filter($"{Note}[en fr]=")).Should().Equal("bare", "blank", "halves", "oneLacks");
        (await Filter($"{Note}[en]=")).Should().Equal("bare", "blank", "halves", "oneLacks", "onlyFr");
        (await Filter($"{Note}[en fr]!=")).Should().Equal("full", "onlyFr", "spans");
        (await Filter("LexemeForm[en fr]=")).Should().BeEmpty();
        (await Filter("LexemeForm[en fr]#di*halv")).Should().Equal("halves");
        (await Filter("CitationForm[en fr]!=")).Should().BeEmpty();
        (await Filter("LiteralMeaning[en fr]!=")).Should().BeEmpty();
    }

    [Theory]
    [MemberData(nameof(RepeatedFields))]
    public async Task FindsTextInAnyOfTheWritingSystems(string field)
    {
        (await Filter($"({field}[en]#di*riv|{field}[fr]#di*riv)")).Should().Equal("full", "oneLacks", "onlyFr");
        (await Filter($"({field}[en]#di^riv|{field}[fr]#di^riv)")).Should().Equal("full", "onlyFr");
        (await Filter($"{field}[en]#di$er")).Should().Equal("oneLacks");
        (await Filter($"({field}[en]=driver|{field}[fr]=driver)")).Should().Equal("oneLacks");
        (await Filter($"({field}[en]=rive|{field}[fr]=Rive)")).Should().BeEmpty("equals is exact");
    }

    [Theory]
    [MemberData(nameof(RepeatedFields))]
    public async Task TextOperatorsLookAtEachTextOfSeveralWritingSystems(string field)
    {
        (await Filter($"{field}[en fr]#di^riv")).Should().Equal("full", "onlyFr");
        (await Filter($"{field}[en fr]#$rive")).Should().Equal("full");
        (await Filter($"{field}[en fr]#=River bank")).Should().Equal("full");
        (await Filter($"{field}[en fr]#di*bankriv")).Should().BeEmpty("a match never spans two texts");
    }

    [Theory]
    [MemberData(nameof(RepeatedFields))]
    public async Task AWritingSystemWhoseNameStartsLikeAnother_IsntTakenForIt(string field)
    {
        await Api.CreateWritingSystem(new WritingSystem { Id = Guid.NewGuid(), WsId = "en-GB", Name = "en-GB", Abbreviation = "en-GB", Font = "Arial", Type = WritingSystemType.Analysis });
        await Api.CreateWritingSystem(new WritingSystem { Id = Guid.NewGuid(), WsId = "en-GB", Name = "en-GB", Abbreviation = "en-GB", Font = "Arial", Type = WritingSystemType.Vernacular });
        await Create("british", null, Texts(("en-GB", "colour")));
        (await Filter($"{field}[en fr]=")).Should().Equal("blank", "british", "oneLacks");
        (await Filter($"{field}[en fr]#di*colour")).Should().BeEmpty();
        (await Filter($"{field}[en-GB fr]=")).Should().Equal("blank", "halves", "oneLacks");
        (await Filter($"{field}[en-GB fr]#di*driver")).Should().BeEmpty();
        (await Filter($"{field}[en-GB fr]#di*colour")).Should().Equal("british");
    }

    [Fact]
    public async Task EqualsFindsEachOfTwoTranslations()
    {
        await Create("two", null, new Sense
        {
            ExampleSentences = [new ExampleSentence { Sentence = Text(("en", "x")), Translations = [new Translation { Text = Text(("en", "the hut")) }, new Translation { Text = Text(("en", "hut the")) }] }]
        });
        (await Filter($"{Translation}[en]#=the hut")).Should().Equal("two");
        (await Filter($"{Translation}[en]#=hut the")).Should().Equal("two");
        (await Filter($"{Translation}[en]#=Hut the")).Should().BeEmpty("equals is exact");
        (await Filter($"{Translation}[en]#=hut")).Should().BeEmpty();
    }

    [Fact]
    public async Task FindsTextInNotes()
    {
        (await Filter($"{Note}[en]#di*RIVER")).Should().Equal("full", "spans");
        (await Filter($"{Note}[en]=river")).Should().Equal("spans");
        (await Filter($@"{Note}[fr]#di*\, \(nord\)\|a")).Should().Equal("onlyFr");
    }

    [Theory]
    [InlineData("Senses.Definition[en fr]=dog")]
    [InlineData("Senses.Gloss[en fr]!=dog")]
    [InlineData("Note[en fr]=*dog")]
    public async Task ComparingWithTheJoinedTextsIsRejected(string filter)
    {
        var act = () => Filter(filter);
        await act.Should().ThrowAsync<FluentValidation.ValidationException>();
    }
}
