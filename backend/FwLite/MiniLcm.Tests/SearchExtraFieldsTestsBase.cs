using MiniLcm.Media;
using System.Text;
using MiniLcm.Culture;
using MiniLcm.SyncHelpers;

namespace MiniLcm.Tests;

/// <summary>
/// Conformance tests for searching definitions, examples and example translations:
/// both IMiniLcmApi implementations must agree on which entries the extra fields find and where they rank.
/// </summary>
public abstract class SearchExtraFieldsTestsBase : MiniLcmTestBase
{
    // the query appears: in Headword's lexeme form, in Gloss's gloss, in Definition's definition,
    // in Example's example sentence and in Translation's example translation
    private const string Query = "tamba";
    private const string Headword = "tambala";
    private const string Gloss = "aaa-gloss";
    private const string Definition = "bbb-definition";
    private const string Example = "ccc-example";
    private const string Translation = "ddd-translation";
    private const string Unrelated = "unrelated";

    public override async Task InitializeAsync()
    {
        await base.InitializeAsync();
        await Api.CreateEntry(new Entry { LexemeForm = { ["en"] = Unrelated }, Senses = [new() { Gloss = { ["en"] = "nothing" } }] });
        await Api.CreateEntry(new Entry
        {
            LexemeForm = { ["en"] = Translation },
            Senses =
            [
                new()
                {
                    ExampleSentences =
                    [
                        new()
                        {
                            Sentence = { ["en"] = new RichString("first sentence") },
                            Translations = [new() { Text = { ["en"] = new RichString("they danced the Tamba all night") } }]
                        }
                    ]
                }
            ]
        });
        await Api.CreateEntry(new Entry
        {
            LexemeForm = { ["en"] = Example },
            Senses =
            [
                new() { Gloss = { ["en"] = "first sense" } },
                new()
                {
                    ExampleSentences =
                    [
                        new() { Sentence = { ["en"] = new RichString("no match here") } },
                        new() { Sentence = { ["en"] = new RichString("ndi tambá kuno") } }
                    ]
                }
            ]
        });
        await Api.CreateEntry(new Entry
        {
            LexemeForm = { ["en"] = Definition },
            Senses = [new() { Definition = { ["en"] = new RichString("a dance called tamba") } }]
        });
        await Api.CreateEntry(new Entry { LexemeForm = { ["en"] = Gloss }, Senses = [new() { Gloss = { ["en"] = "tamba dance" } }] });
        await Api.CreateEntry(new Entry { LexemeForm = { ["en"] = Headword } });
    }

    private async Task<string[]> Search(string query, ExtraSearchFields fields, SortField sort = SortField.SearchRelevance, bool matchDiacritics = false)
    {
        var options = new QueryOptions(new SortOptions(sort, "en"), MatchDiacritics: matchDiacritics) { SearchFields = fields };
        var results = await Api.SearchEntries(query, options).Select(e => e.LexemeForm["en"]).ToArrayAsync();
        (await Api.CountEntries(query, options)).Should().Be(results.Length);
        return results;
    }

    [Fact]
    public async Task ByDefault_OnlyCoreFieldsAreSearched()
    {
        (await Search(Query, ExtraSearchFields.None)).Should().Equal(Headword, Gloss);
    }

    [Fact]
    public async Task Definition_IsSearchedWhenAsked()
    {
        (await Search(Query, ExtraSearchFields.Definition)).Should().Equal(Headword, Gloss, Definition);
    }

    [Fact]
    public async Task Examples_AreSearchedWhenAsked_SentencesAndTranslations()
    {
        // entries that only match an example come last, shortest headword first
        (await Search(Query, ExtraSearchFields.Examples)).Should().Equal(Headword, Gloss, Example, Translation);
    }

    private async Task<Entry> CreateEntryWithANote()
    {
        await Api.CreateWritingSystem(new WritingSystem { Id = Guid.NewGuid(), WsId = "fr", Name = "fr", Abbreviation = "fr", Font = "Arial", Type = WritingSystemType.Analysis });
        // two parts, and no senses
        var french = new RichString([new RichSpan { Text = "la tam", Ws = "fr" }, new RichSpan { Text = "bá du nord", Ws = "fr", Bold = RichTextToggle.On }]);
        return await Api.CreateEntry(new Entry { LexemeForm = { ["en"] = "eee-note" }, Note = { ["en"] = new RichString("ask an older speaker"), ["fr"] = french } });
    }

    [Fact]
    public async Task Notes_AreSearchedWhenAsked_InEveryWritingSystem()
    {
        await CreateEntryWithANote();
        (await Search(Query, ExtraSearchFields.Notes)).Should().Equal(Headword, Gloss, "eee-note");
        (await Search(Query, ExtraSearchFields.All)).Should().Equal(Headword, Gloss, Definition, "eee-note", Example, Translation);
        (await Search(Query, ExtraSearchFields.Notes | ExtraSearchFields.ExcludeCoreMatches)).Should().Equal("eee-note");
        (await Search(Query, ExtraSearchFields.Definition | ExtraSearchFields.Examples | ExtraSearchFields.CustomFields)).Should().NotContain("eee-note");
        (await Search(Query, ExtraSearchFields.Notes, matchDiacritics: true)).Should().Equal(Headword, Gloss);
        (await Search("speakerla", ExtraSearchFields.Notes)).Should().BeEmpty();
        (await Search("ta", ExtraSearchFields.Notes | ExtraSearchFields.ExcludeCoreMatches)).Should().BeEmpty();
    }

    [Theory]
    [InlineData(ExtraSearchFields.All)]
    [InlineData(ExtraSearchFields.Notes)]
    public async Task ALongNoteDoesNotMoveItsWord_AndAMatchInANoteAloneComesLast(ExtraSearchFields fields)
    {
        var text = new RichString(string.Join(" ", Enumerable.Repeat("ask an older speaker", 50)));
        await Api.CreateEntry(new Entry { LexemeForm = { ["en"] = "aa" }, Note = { ["en"] = text }, Senses = [new() { Gloss = { ["en"] = "lion" } }] });
        await Api.CreateEntry(new Entry { LexemeForm = { ["en"] = "bbb" }, Senses = [new() { Gloss = { ["en"] = "lion" } }] });
        await Api.CreateEntry(new Entry { LexemeForm = { ["en"] = "a" }, Note = { ["en"] = new RichString("lion") } });
        await Api.CreateEntry(new Entry { LexemeForm = { ["en"] = "cccc" }, Senses = [new() { Gloss = { ["en"] = "a kind of mountain lion" } }] });

        (await Search("lion", fields)).Should().Equal("aa", "bbb", "cccc", "a");
        (await Search("lion", ExtraSearchFields.None)).Should().Equal("aa", "bbb", "cccc");
    }

    [Fact]
    public async Task Notes_AreFoundLikeOtherTexts_ButNotByTheAddressOfARecording()
    {
        const string audio = "en-Zxxx-x-audio";
        await Api.CreateWritingSystem(new WritingSystem { Id = Guid.NewGuid(), WsId = audio, Name = audio, Abbreviation = "audio", Font = "Arial", Type = WritingSystemType.Analysis });
        await Api.CreateEntry(new Entry { LexemeForm = { ["en"] = "noted" }, Note = { ["en"] = new RichString("die Straße"), [audio] = new RichString(MediaUri.NotFoundString) } });
        // the index's own tokenizer keeps these two apart
        (await Search("strasse", ExtraSearchFields.AllOnly)).Should().Equal("noted");
        (await Search("sil-media", ExtraSearchFields.AllOnly)).Should().BeEmpty();
    }

    [Fact]
    public async Task EditingANote_UpdatesWhatSearchFinds()
    {
        var before = await CreateEntryWithANote();
        var after = before.Copy();
        after.Note = new() { ["en"] = new RichString("a giraffe") };
        await Api.UpdateEntry(before, after);
        (await Search("giraffe", ExtraSearchFields.AllOnly)).Should().Equal("eee-note");
        (await Search("speaker", ExtraSearchFields.AllOnly)).Should().BeEmpty();
        await Api.UpdateEntry(after, new Entry { Id = after.Id, LexemeForm = after.LexemeForm.Copy() });
        (await Search("giraffe", ExtraSearchFields.AllOnly)).Should().BeEmpty();
    }

    [Fact]
    public async Task AllExtraFields_RankBelowEveryCoreMatch()
    {
        (await Search(Query, ExtraSearchFields.All)).Should().Equal(Headword, Gloss, Definition, Example, Translation);
    }

    [Fact]
    public async Task HeadwordSort_IsUnaffectedByTiers()
    {
        (await Search(Query, ExtraSearchFields.All, SortField.Headword)).Should().Equal(Gloss, Definition, Example, Translation, Headword);
    }

    [Fact]
    public async Task ExcludeCoreMatches_ReturnsOnlyWhatTheExtraFieldsAdd()
    {
        (await Search(Query, ExtraSearchFields.AllOnly)).Should().Equal(Definition, Example, Translation);
        (await Search(Query, ExtraSearchFields.Definition | ExtraSearchFields.ExcludeCoreMatches)).Should().Equal(Definition);
        // each section keeps the chosen sort
        (await Search(Query, ExtraSearchFields.AllOnly, SortField.Headword)).Should().Equal(Definition, Example, Translation);
        // core results + extra-only results = the union
        var union = await Search(Query, ExtraSearchFields.All);
        var core = await Search(Query, ExtraSearchFields.None);
        union.Should().Equal([.. core, .. await Search(Query, ExtraSearchFields.AllOnly)]);
    }

    [Theory]
    [InlineData("Senses.ExampleSentences=null", Definition, Example)] // Example has a sense without examples
    [InlineData("Senses.ExampleSentences!=null", Example, Translation)]
    [InlineData("Senses.Gloss[en]=first sense", Example)]
    [InlineData("LexemeForm[en]=*tion", Definition, Translation)]
    [InlineData("Senses=null")]
    public async Task Filters_NarrowTheExtraResults(string filter, params string[] expected)
    {
        var options = new QueryOptions(new SortOptions(SortField.SearchRelevance, "en"), Filter: new() { GridifyFilter = filter }) { SearchFields = ExtraSearchFields.AllOnly };
        (await Api.SearchEntries(Query, options).Select(e => e.LexemeForm["en"]).ToArrayAsync()).Should().Equal(expected);
        (await Api.CountEntries(Query, options)).Should().Be(expected.Length);
        (await Api.CountEntries(Query, options with { CountLimit = 1 })).Should().Be(Math.Min(expected.Length, 1));
    }

    [Fact]
    public async Task CountLimit_CapsTheCount()
    {
        var options = new FilterQueryOptions { SearchFields = ExtraSearchFields.AllOnly };
        (await Api.CountEntries(Query, options)).Should().Be(3);
        (await Api.CountEntries(Query, options with { CountLimit = 2 })).Should().Be(2);
        (await Api.CountEntries(Query, options with { CountLimit = 10 })).Should().Be(3);
        (await Api.CountEntries("zzqxj", options with { CountLimit = 1 })).Should().Be(0);
        var negative = () => options with { CountLimit = -1 };
        negative.Should().Throw<ArgumentOutOfRangeException>();
    }

    [Fact]
    public async Task ExcludeCoreMatches_ShortQueriesReturnNothing()
    {
        (await Search("ta", ExtraSearchFields.AllOnly)).Should().BeEmpty();
        (await Search("t", ExtraSearchFields.AllOnly)).Should().BeEmpty();
    }

    [Fact]
    public async Task MatchDiacritics_AppliesToExtraFields()
    {
        (await Search("tambá", ExtraSearchFields.All, matchDiacritics: true)).Should().Equal(Example);
        (await Search("tamba", ExtraSearchFields.All, matchDiacritics: true)).Should().Equal(Headword, Gloss, Definition, Translation);
    }

    [Fact]
    public async Task ShortQueries_NeverSearchExtraFields()
    {
        // "ta" is in the definition, example and translation that "tamba" finds
        (await Search("ta", ExtraSearchFields.All)).Should().Equal(Headword, Gloss);
        (await Search("t", ExtraSearchFields.All)).Should().Equal(await Search("t", ExtraSearchFields.None));
    }

    [Fact]
    public async Task AMatchCannotSpanTwoValues()
    {
        // "first sentence" and "they danced..." are an example and its translation; "here" and "ndi" end and start two examples
        (await Search("sentence they", ExtraSearchFields.All)).Should().BeEmpty();
        (await Search("here ndi", ExtraSearchFields.All)).Should().BeEmpty();
        (await Search("herendi", ExtraSearchFields.All)).Should().BeEmpty();
    }

    [Fact]
    public async Task EditingAnExample_UpdatesWhatSearchFinds()
    {
        var entry = await Api.SearchEntries(Example).SingleAsync();
        var sense = entry.Senses[1];
        var before = sense.ExampleSentences[1];
        var after = before.Copy();
        after.Sentence["en"] = new RichString("ndi zungu kuno");
        await Api.UpdateExampleSentence(entry.Id, sense.Id, before, after);
        (await Search(Query, ExtraSearchFields.Examples)).Should().Equal(Headword, Gloss, Translation);
        (await Search("zungu", ExtraSearchFields.Examples)).Should().Equal(Example);

        await Api.DeleteExampleSentence(entry.Id, sense.Id, before.Id);
        (await Search("zungu", ExtraSearchFields.Examples)).Should().BeEmpty();

        await Api.CreateExampleSentence(entry.Id, sense.Id, new ExampleSentence { Sentence = { ["en"] = new RichString("a new zungu") } });
        (await Search("zungu", ExtraSearchFields.Examples)).Should().Equal(Example);
    }

    [Fact]
    public async Task MovingAnExampleToAnotherEntry_MovesWhatSearchFinds()
    {
        var from = await Api.SearchEntries(Example).SingleAsync();
        var to = await Api.SearchEntries(Gloss).SingleAsync();
        (await Search("kuno", ExtraSearchFields.Examples)).Should().Equal(Example);

        await Api.MoveExampleSentence(to.Id, to.Senses[0].Id, from.Senses[1].ExampleSentences[1].Id, new BetweenPosition(null, null), MoveKind.Reparent);

        (await Search("kuno", ExtraSearchFields.Examples)).Should().Equal(Gloss);
    }

    [Fact]
    public async Task MovingASenseToAnotherEntry_MovesWhatSearchFinds()
    {
        var from = await Api.SearchEntries(Definition).SingleAsync();
        var to = await Api.SearchEntries(Headword).SingleAsync();
        (await Search("dance called", ExtraSearchFields.Definition)).Should().Equal(Definition);

        await Api.MoveSense(to.Id, from.Senses[0].Id, new BetweenPosition(null, null), MoveKind.Reparent);

        (await Search("dance called", ExtraSearchFields.Definition)).Should().Equal(Headword);
    }

    // The last character of each query counts for nothing in the comparison, so what's left is too short for the index
    [Theory]
    [InlineData("\u0928\u092E\u0903", "\u0928\u092E\u0903")] // Devanagari namah, which ends in a visarga
    [InlineData("\u0928\u092E\u0903", "\u0928\u092E")]
    [InlineData("\u0643\u062A\u0640", "\u0643\u062A")] // Arabic with a tatweel
    public async Task QueriesThatFoldToTwoLetters_StillSearchExtraFields(string query, string text)
    {
        await Api.CreateEntry(new Entry { LexemeForm = { ["en"] = "in example" }, Senses = [new() { ExampleSentences = [new() { Sentence = { ["en"] = new RichString($"a {text} b") } }] }] });
        await Api.CreateEntry(new Entry { LexemeForm = { ["en"] = "in definition" }, Senses = [new() { Definition = { ["en"] = new RichString($"a {text} b") } }] });
        await Api.CreateEntry(new Entry { LexemeForm = { ["en"] = "in both" }, Senses = [new() { Gloss = { ["en"] = text }, Definition = { ["en"] = new RichString(text) } }] });
        await Api.CreateEntry(new Entry { LexemeForm = { ["en"] = text + "x" } });

        (await Search(query, ExtraSearchFields.AllOnly)).Should().Equal("in definition", "in example");
        (await Search(query, ExtraSearchFields.All)).Should().Equal(text + "x", "in both", "in definition", "in example");
        (await Search(query, ExtraSearchFields.None)).Should().Equal(text + "x", "in both");
        (await Search(query, ExtraSearchFields.AllOnly, SortField.Headword)).Should().Equal("in definition", "in example");
    }

    [Fact]
    public async Task AnExampleMatchDoesNotRankAsAHeadwordMatch_WhenTheQueryHasMorphMarkers()
    {
        // the root's own headword doesn't match "tamba-", only its example does
        await Api.CreateEntry(new Entry { LexemeForm = { ["en"] = "tamba" }, MorphType = MorphTypeKind.Root, Senses = [new() { ExampleSentences = [new() { Sentence = { ["en"] = new RichString("with tamba- in it") } }] }] });
        await Api.CreateEntry(new Entry { LexemeForm = { ["en"] = "longtamba" }, MorphType = MorphTypeKind.Prefix });

        (await Search("tamba-", ExtraSearchFields.All)).Should().Equal("longtamba", "tamba");
    }

    [Fact]
    public async Task AShortQueryWithAMorphMarker_KeepsTheMarker()
    {
        // The visarga counts for nothing, so what's left is too short for the index
        const string query = "-\u092E\u0903";
        await Api.CreateEntry(new Entry { LexemeForm = { ["en"] = "\u0915\u092E" }, MorphType = MorphTypeKind.Root, Senses = [new() { ExampleSentences = [new() { Sentence = { ["en"] = new RichString("with -\u092E\u0903 in it") } }] }] });
        await Api.CreateEntry(new Entry { LexemeForm = { ["en"] = "\u092E" }, MorphType = MorphTypeKind.Suffix });

        (await Search(query, ExtraSearchFields.None)).Should().Equal("\u092E");
        (await Search(query, ExtraSearchFields.AllOnly)).Should().Equal("\u0915\u092E");
        (await Search(query, ExtraSearchFields.All)).Should().Equal("\u092E", "\u0915\u092E");
    }

    [Theory]
    [InlineData("say \"hi\"")]
    [InlineData("\"\"\"")]
    [InlineData("tam*")]
    [InlineData("^tamba")]
    [InlineData("a OR b")]
    [InlineData("Gloss : x")]
    [InlineData("{Gloss} : \"x\"")]
    [InlineData("NEAR(a b)")]
    [InlineData("100%")]
    [InlineData("a_b_c")]
    [InlineData("it's (here)")]
    [InlineData("back\\slash")]
    [InlineData("---")]
    public async Task QuerySyntaxIsPlainText(string query)
    {
        await Api.CreateEntry(new Entry { LexemeForm = { ["en"] = "in core" }, Senses = [new() { Gloss = { ["en"] = $"x {query} y" } }] });
        await Api.CreateEntry(new Entry { LexemeForm = { ["en"] = "in extra" }, Senses = [new() { Definition = { ["en"] = new RichString($"x {query} y") } }] });

        (await Search(query, ExtraSearchFields.None)).Should().Equal("in core");
        (await Search(query, ExtraSearchFields.AllOnly)).Should().Equal("in extra");
        (await Search(query, ExtraSearchFields.All)).Should().Equal("in core", "in extra");
    }

    [Theory]
    [InlineData(ExtraSearchFields.All, SortField.SearchRelevance)]
    [InlineData(ExtraSearchFields.AllOnly, SortField.SearchRelevance)]
    [InlineData(ExtraSearchFields.AllOnly, SortField.Headword)]
    public async Task PagesAndIndexesAgreeWithTheWholeList(ExtraSearchFields fields, SortField sort)
    {
        // same headword, so only the last tie-breaker keeps the pages apart
        for (var i = 0; i < 5; i++)
            await Api.CreateEntry(new Entry { LexemeForm = { ["en"] = "same" }, Senses = [new() { Definition = { ["en"] = new RichString("a tamba") } }] });
        var options = new QueryOptions(new SortOptions(sort, "en")) { SearchFields = fields };
        var all = await Api.SearchEntries(Query, options).Select(e => e.Id).ToArrayAsync();
        all.Should().HaveCountGreaterThan(7).And.OnlyHaveUniqueItems();

        var paged = new List<Guid>();
        for (var offset = 0; offset < all.Length; offset += 3)
            paged.AddRange(await Api.SearchEntries(Query, options with { Offset = offset, Count = 3 }).Select(e => e.Id).ToArrayAsync());
        paged.Should().Equal(all);

        var indexOptions = new IndexQueryOptions(new SortOptions(sort, "en")) { SearchFields = fields };
        for (var i = 0; i < all.Length; i++)
            (await Api.GetEntryIndex(all[i], Query, indexOptions)).Should().Be(i);
        var unrelated = await Api.SearchEntries(Unrelated).SingleAsync();
        (await Api.GetEntryIndex(unrelated.Id, Query, indexOptions)).Should().Be(-1);
    }

    [Fact]
    public async Task CoreOrder_IsTheSameWithExtraFields()
    {
        // a second gloss match whose examples repeat the query must not overtake the first because of them
        await Api.CreateEntry(new Entry
        {
            LexemeForm = { ["en"] = "aab-gloss" },
            Senses =
            [
                new()
                {
                    Gloss = { ["en"] = "a tamba song" },
                    ExampleSentences = [new() { Sentence = { ["en"] = new RichString("tamba tamba tamba tamba") } }]
                }
            ]
        });
        var core = await Search(Query, ExtraSearchFields.None);
        core.Should().HaveCount(3);
        (await Search(Query, ExtraSearchFields.All)).Should().StartWith(core);
    }

    // The matcher is tested on its own in TextMatchFixtureTests. This is about the whole search: an index in front of
    // the matcher must not lose results, whether the text is in a core field or an extra one.
    [Fact]
    public async Task SearchFindsWhatTheMatcherMatches()
    {
        (string Text, string Query)[] pointed =
        [
            ("\u0643\u064E\u062A\u064E\u0628\u064E", "\u0643\u062A\u0628"), // Arabic, with and without vowel marks
            ("\u05E9\u05B8\u05C1\u05DC\u05D5\u05B9\u05DD", "\u05E9\u05DC\u05D5\u05DD"), // Hebrew, with and without points
            ("\u072B\u0720\u0733\u0721\u0733\u0710", "\u072B\u0720\u0721\u0710"), // Syriac, with and without vowels
        ];
        var cases = TextMatchFixtureTests.LoadCases().Select(c => (c.Text, c.Query, c.MatchDiacritics))
            .Concat(pointed.SelectMany(p => new[] { (p.Text, p.Query, false), (p.Query, p.Text, false), (p.Text, p.Query, true) }))
            .ToArray();

        var wrong = new List<string>();
        foreach (var (text, query, matchDiacritics) in cases)
        {
            var expected = text.Normalize(NormalizationForm.FormD).ContainsDiacriticMatch(query.Normalize(NormalizationForm.FormD), matchDiacritics);
            var core = await Api.CreateEntry(new Entry { LexemeForm = { ["en"] = text } });
            var extra = await Api.CreateEntry(new Entry { LexemeForm = { ["en"] = "zzz" }, Senses = [new() { Definition = { ["en"] = new RichString(text) } }] });

            var options = new QueryOptions(MatchDiacritics: matchDiacritics);
            var found = await Api.SearchEntries(query, options).AnyAsync(e => e.Id == core.Id);
            if (found != expected) wrong.Add($"'{query}' in lexeme form '{text}' (matchDiacritics: {matchDiacritics}): {found}");
            if (SearchQuery.SupportsExtraFields(query))
            {
                found = await Api.SearchEntries(query, options with { SearchFields = ExtraSearchFields.AllOnly }).AnyAsync(e => e.Id == extra.Id);
                if (found != expected) wrong.Add($"'{query}' in definition '{text}' (matchDiacritics: {matchDiacritics}): {found}");
            }

            await Api.DeleteEntry(core.Id);
            await Api.DeleteEntry(extra.Id);
        }
        wrong.Should().BeEmpty();
    }
}
