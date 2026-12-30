namespace MiniLcm.Tests;

/// <summary>Conformance tests for finding entries by their custom fields: with a search and with a filter</summary>
public abstract class CustomFieldSearchTestsBase : MiniLcmTestBase
{
    protected const string AudioWs = "en-Zxxx-x-audio";

    /// <summary>What is made, with the id that <see cref="CustomFieldDefinition.MakeId"/> gives it</summary>
    protected abstract Task AddField(string @class, string type, string name);

    /// <summary>Straight into the project, because it needs no real file then</summary>
    protected abstract Task AddRecording<T>(Guid entryId, T obj, Guid fieldId, string fileName) where T : class, IHasCustomFields, IObjectWithId;

    protected Guid Region { get; } = CustomFieldDefinition.MakeId(CustomFieldClass.Entry, CustomFieldType.PlainMultiText, "Region");
    protected Guid Remark { get; } = CustomFieldDefinition.MakeId(CustomFieldClass.Sense, CustomFieldType.SingleText, "Remark");
    protected Guid Speaker { get; } = CustomFieldDefinition.MakeId(CustomFieldClass.ExampleSentence, CustomFieldType.RichMultiText, "Speaker");
    private Guid Age { get; } = CustomFieldDefinition.MakeId(CustomFieldClass.Entry, "Integer", "Age");

    public override async Task InitializeAsync()
    {
        await base.InitializeAsync();
        await AddField(CustomFieldClass.Entry, CustomFieldType.PlainMultiText, "Region");
        await AddField(CustomFieldClass.Entry, CustomFieldType.SingleText, "Other");
        await AddField(CustomFieldClass.Sense, CustomFieldType.SingleText, "Remark");
        await AddField(CustomFieldClass.ExampleSentence, CustomFieldType.RichMultiText, "Speaker");
        await AddField(CustomFieldClass.Entry, "Integer", "Age");
        foreach (var ws in new[] { "fr", AudioWs })
            await Api.CreateWritingSystem(new WritingSystem { Id = Guid.NewGuid(), WsId = ws, Name = ws, Abbreviation = ws, Font = "Arial", Type = WritingSystemType.Analysis });

        await Create("bare", null, []);
        await Create("onEntry", Texts(Region, ("en", "coast"), ("fr", "à la Tamba")), [new Sense()]);
        await Create("onSense", null, [new Sense(), new Sense { CustomFields = Texts(Remark, ("fr", "says tambá, often")) }]);
        await Create("onExample", null, [new Sense { ExampleSentences = [new ExampleSentence(), new ExampleSentence { CustomFields = Texts(Speaker, ("en", "old Tamba (north)")) }] }]);
        await Create("tamba", Texts(Region, ("en", "tamba")), []);
        await Create("zDefinition", null, [new Sense { Definition = { ["en"] = new RichString("tamba", "en") } }]);
        await Create("onlyAudio", null, [new Sense()]);
        foreach (var word in new[] { "onEntry", "onlyAudio" }) await AddRecording(_entries[word].Id, _entries[word], Region, "tamba.wav");
        await AddRecording(_entries["onlyAudio"].Id, _entries["onlyAudio"].Senses[0], Remark, "tamba.wav");
    }

    private readonly Dictionary<string, Entry> _entries = [];

    private async Task Create(string word, CustomFieldValues? texts, List<Sense> senses) =>
        _entries[word] = await Api.CreateEntry(new Entry { LexemeForm = { ["en"] = word }, CustomFields = texts, Senses = senses });

    private static CustomFieldValues Texts(Guid field, params (string Ws, string Text)[] texts)
    {
        var values = new RichMultiString();
        foreach (var (ws, text) in texts) values[ws] = new RichString(text, ws);
        return new() { Texts = { [field] = values } };
    }

    private async Task<string[]> Search(string query, ExtraSearchFields fields, bool matchDiacritics = false)
    {
        var options = new QueryOptions(new SortOptions(SortField.SearchRelevance, "en"), MatchDiacritics: matchDiacritics) { SearchFields = fields };
        var results = await Api.SearchEntries(query, options).Select(e => e.LexemeForm["en"]).ToArrayAsync();
        (await Api.CountEntries(query, options)).Should().Be(results.Length);
        return results;
    }

    protected async Task<string[]> Filter(string filter, string? query = null, ExtraSearchFields fields = ExtraSearchFields.None)
    {
        var options = new QueryOptions(new SortOptions(SortField.Headword, "en"), Filter: new() { GridifyFilter = filter }) { SearchFields = fields };
        var entries = query is null ? Api.GetEntries(options) : Api.SearchEntries(query, options);
        var results = await entries.Select(e => e.LexemeForm["en"]).ToArrayAsync();
        (await Api.CountEntries(query, options)).Should().Be(results.Length);
        return results;
    }

    [Fact]
    public async Task Search_FindsEveryLevelAndWritingSystem_BelowTheOtherMatches()
    {
        (await Search("tamba", ExtraSearchFields.All)).Should().Equal("tamba", "zDefinition", "onEntry", "onSense", "onExample");
        (await Search("tamba", ExtraSearchFields.AllOnly)).Should().Equal("zDefinition", "onEntry", "onSense", "onExample");
        (await Search("tamba", ExtraSearchFields.CustomFields)).Should().Equal("tamba", "onEntry", "onSense", "onExample");
    }

    [Fact]
    public async Task Search_LeavesThemOutUnlessAsked()
    {
        (await Search("tamba", ExtraSearchFields.None)).Should().Equal("tamba");
        (await Search("tamba", ExtraSearchFields.Definition | ExtraSearchFields.Examples)).Should().Equal("tamba", "zDefinition");
        (await Search("tam", ExtraSearchFields.CustomFields | ExtraSearchFields.ExcludeCoreMatches)).Should().Equal("onEntry", "onSense", "onExample");
        (await Search("ta", ExtraSearchFields.CustomFields | ExtraSearchFields.ExcludeCoreMatches)).Should().BeEmpty();
    }

    [Fact]
    public async Task Search_FollowsTheChoiceOfDiacritics_AndNeverSpansTwoTexts()
    {
        (await Search("tambá", ExtraSearchFields.AllOnly, matchDiacritics: true)).Should().Equal("onSense");
        (await Search("coastà", ExtraSearchFields.AllOnly)).Should().BeEmpty();
        (await Search("coast à", ExtraSearchFields.AllOnly)).Should().BeEmpty();
        (await Search(".wav", ExtraSearchFields.AllOnly)).Should().BeEmpty("the file name of a recording isn't text");
    }

    /// <summary>A text of the word brings all its meanings, one of a meaning or its examples only that meaning</summary>
    [Fact]
    public async Task ListByGloss_FindsTheMeaningsThatHaveTheText()
    {
        await Create("byGloss", Texts(Region, ("en", "zebra coast")), [
            new Sense { Gloss = { ["en"] = "one" }, CustomFields = Texts(Remark, ("en", "giraffe")) },
            new Sense { Gloss = { ["en"] = "two" }, ExampleSentences = [new ExampleSentence { CustomFields = Texts(Speaker, ("en", "elephant")) }] },
            new Sense { Gloss = { ["en"] = "three" } }]);

        (await Glosses("zebra", ExtraSearchFields.All)).Should().Equal("one", "three", "two");
        (await Glosses("giraffe", ExtraSearchFields.AllOnly)).Should().Equal("one");
        (await Glosses("elephant", ExtraSearchFields.CustomFields)).Should().Equal("two");
        (await Glosses("giraffe", ExtraSearchFields.Definition | ExtraSearchFields.Examples)).Should().BeEmpty();
        (await Glosses(".wav", ExtraSearchFields.AllOnly)).Should().BeEmpty();

        (await Glosses(null, filter: $"CustomFields[{Region}]#i*zebra")).Should().Equal("one", "three", "two");
        (await Glosses(null, filter: $"Senses.CustomFields[{Remark}]#i*giraffe")).Should().Equal("one");
        (await Glosses(null, filter: $"Senses.ExampleSentences.CustomFields[{Speaker}]#i*elephant")).Should().Equal("two");
        (await Glosses(null, filter: $"CustomFields[{Region}]#i*zebra,Senses.CustomFields[{Remark}]=")).Should().Equal("three", "two");
    }

    private async Task<string[]> Glosses(string? query, ExtraSearchFields fields = ExtraSearchFields.None, string? filter = null)
    {
        var options = new GlossRowOptions("en", Filter: filter is null ? null : new() { GridifyFilter = filter }) { HeadwordWritingSystem = "en", SearchFields = fields };
        var rows = await Api.GetGlossRows(query, options).ToArrayAsync();
        (await Api.CountGlossRows(query, options)).Count.Should().Be(rows.Length);
        return [.. rows.Select(r => r.Entry.Senses.Single(s => s.Id == r.SenseId).Gloss["en"])];
    }

    [Fact]
    public async Task Search_FindsWhatWasEdited()
    {
        var entry = await Api.GetEntries().SingleAsync(e => e.LexemeForm["en"] == "onExample");
        var example = entry.Senses[0].ExampleSentences[1];
        var before = entry.Copy();
        example.CustomFields = Texts(Speaker, ("en", "zebra"));
        entry.Senses[0].CustomFields = Texts(Remark, ("en", "giraffe"));
        entry.CustomFields = Texts(Region, ("en", "elephant"));
        await Api.UpdateEntry(before, entry);

        foreach (var text in new[] { "zebra", "giraffe", "elephant" })
            (await Search(text, ExtraSearchFields.AllOnly)).Should().Equal("onExample");
        (await Search("north", ExtraSearchFields.AllOnly)).Should().BeEmpty();
    }

    [Theory]
    [InlineData("tamba", "onEntry", "tamba")]
    [InlineData("à la", "onEntry")]
    [InlineData("coastà")]
    [InlineData("wav")]
    public async Task Filter_Contains_OnEntries(string text, params string[] expected)
    {
        (await Filter($"CustomFields[{Region}]#di*{text}")).Should().Equal(expected);
    }

    [Fact]
    public async Task Filter_Contains_OnSensesAndExamples()
    {
        (await Filter($"Senses.CustomFields[{Remark}]#di*TAMBA")).Should().Equal("onSense");
        (await Filter($"Senses.CustomFields[{Remark}]#i*tamba")).Should().BeEmpty();
        (await Filter($@"Senses.CustomFields[{Remark}]#di*tamba\, often")).Should().Equal("onSense");
        (await Filter($@"Senses.ExampleSentences.CustomFields[{Speaker}]#di*\(north\)")).Should().Equal("onExample");
    }

    [Fact]
    public async Task Filter_Empty_AndNotEmpty()
    {
        (await Filter($"CustomFields[{Region}]=")).Should().Equal("bare", "onExample", "onSense", "zDefinition");
        (await Filter($"CustomFields[{Region}]!=")).Should().Equal("onEntry", "onlyAudio", "tamba");
        // One sense or example is enough, as in every filter on them. So a word can be in both lists, and one without senses in neither
        (await Filter($"Senses.CustomFields[{Remark}]=")).Should().Equal("onEntry", "onExample", "onSense", "zDefinition");
        (await Filter($"Senses.CustomFields[{Remark}]!=")).Should().Equal("onlyAudio", "onSense");
        (await Filter($"Senses.ExampleSentences.CustomFields[{Speaker}]=")).Should().Equal("onExample");
        (await Filter($"Senses.ExampleSentences.CustomFields[{Speaker}]!=")).Should().Equal("onExample");
    }

    [Fact]
    public async Task Filter_CombinesWithOthersAndWithASearch()
    {
        (await Filter($"CustomFields[{Region}]!=, Senses=null")).Should().Equal("tamba");
        (await Filter($"(CustomFields[{Region}]!=|LexemeForm[en]=bare), MorphType=Stem")).Should().Equal("bare", "onEntry", "onlyAudio", "tamba");
        (await Filter($"CustomFields[{Region}]!=", "tamba", ExtraSearchFields.AllOnly)).Should().Equal("onEntry");
        // In a value it is only text
        (await Filter($@"LexemeForm[en]=bare\,CustomFields[{Guid.NewGuid()}]")).Should().BeEmpty();
    }

    [Theory]
    [InlineData("=")]
    [InlineData("!=")]
    [InlineData("#di*tamba")]
    public async Task Filter_ByAFieldWhoseTextsArentKnown_FindsNothing(string comparison)
    {
        (await Filter($"CustomFields[{Guid.NewGuid()}]{comparison}")).Should().BeEmpty("it was deleted");
        (await Filter($"CustomFields[{Remark}]{comparison}")).Should().BeEmpty("it is a field of senses");
        (await Filter($"CustomFields[{Age}]{comparison}")).Should().BeEmpty("numbers are only in FieldWorks");
        (await Filter($"CustomFields[nonsense]{comparison}")).Should().BeEmpty();
    }

    [Fact]
    public async Task Filter_AllowsASpaceBeforeTheFieldId()
    {
        (await Filter($"CustomFields [{Region}]!=")).Should().Equal("onEntry", "onlyAudio", "tamba");
        (await Filter($"CustomFields [{Guid.NewGuid()}]=")).Should().BeEmpty("it was deleted");
    }

    [Theory]
    [InlineData("=")]
    [InlineData("!=x")]
    [InlineData(@"#di*a\, \(b\)")]
    [InlineData("=a(b)/i")]
    public async Task Filter_ByAFieldWhoseTextsArentKnown_KeepsTheAlternatives(string comparison)
    {
        var unknown = $"CustomFields[{Guid.NewGuid()}]{comparison}";
        (await Filter($"LexemeForm[en]=bare|{unknown}")).Should().Equal("bare");
        (await Filter($"({unknown}|CustomFields[{Region}]!=), Senses=null")).Should().Equal("tamba");
        (await Filter($"LexemeForm[en]=bare,{unknown}")).Should().BeEmpty();
    }

    [Fact]
    public async Task TextWithSeveralFormats_IsReadAsOne()
    {
        RichString Formatted() => new([new RichSpan { Text = "wander", Ws = "en" }, new RichSpan { Text = "ings far", Ws = "en", Bold = RichTextToggle.On }]);
        await Create("formatted", null, [new Sense
        {
            CustomFields = new() { Texts = { [Remark] = new() { ["en"] = Formatted() } } },
            ExampleSentences = [new ExampleSentence { CustomFields = new() { Texts = { [Speaker] = new() { ["en"] = Formatted() } } } }]
        }]);

        (await Search("wanderings", ExtraSearchFields.AllOnly)).Should().Equal("formatted");
        (await Search("far", ExtraSearchFields.AllOnly)).Should().Equal("formatted");
        (await Filter($"Senses.CustomFields[{Remark}]#di*wanderings")).Should().Equal("formatted");
        (await Filter($"Senses.ExampleSentences.CustomFields[{Speaker}]#di*wanderings")).Should().Equal("formatted");
    }

    [Fact]
    public async Task Filter_WithoutAFieldId_IsRefused()
    {
        var act = () => Filter("CustomFields=");
        await act.Should().ThrowAsync<FluentValidation.ValidationException>().WithMessage("*id of a custom field*");
    }
}
