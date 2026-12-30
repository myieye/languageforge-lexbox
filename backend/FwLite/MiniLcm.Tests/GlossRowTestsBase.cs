using MiniLcm.Culture;
using MiniLcm.Filtering;

namespace MiniLcm.Tests;

public abstract class GlossRowTestsBase : MiniLcmTestBase
{
    protected static readonly Guid Noun = new("a8e41fd3-e343-4c7c-aa05-01ea3dd5cfb5");
    protected static readonly Guid Verb = new("86ff66f6-0774-407a-a0dc-3eeaf873daf7");

    /// <summary>See <see cref="CustomCollationSortingTestsBase"/>.</summary>
    protected virtual async Task CreateWritingSystemWithCollation(WritingSystem writingSystem)
    {
        await Api.CreateWritingSystem(writingSystem);
    }

    private static WritingSystem AnalysisWs(WritingSystemId wsId) => new()
    {
        Id = Guid.NewGuid(), Type = WritingSystemType.Analysis, WsId = wsId, Name = "Test", Abbreviation = "Ts", Font = "Arial",
    };

    private static Sense Meaning(string? gloss, Guid? partOfSpeechId = null, WritingSystemId? ws = null)
    {
        var sense = new Sense { Id = Guid.NewGuid(), PartOfSpeechId = partOfSpeechId };
        if (gloss is not null) sense.Gloss[ws ?? "en"] = gloss;
        return sense;
    }

    private Task<Entry> Word(string headword, params Sense[] senses)
    {
        return Api.CreateEntry(new Entry { Id = Guid.NewGuid(), LexemeForm = { ["en"] = headword }, Senses = [..senses] });
    }

    private static string Show(GlossRow row, WritingSystemId ws)
    {
        var sense = row.Entry.Senses.SingleOrDefault(s => s.Id == row.SenseId);
        return $"{sense?.Gloss[ws]}/{row.Entry.LexemeForm["en"]}";
    }

    private async Task<string[]> Rows(string? query = null, GlossRowOptions? options = null)
    {
        return await Api.GetGlossRows(query, options).Select(r => Show(r, options?.WritingSystem is { Code: not "default" } ws ? ws : "en")).ToArrayAsync();
    }

    private static GlossRowOptions Filtered(string filter) => new(Filter: new EntryFilter { GridifyFilter = filter });

    private async Task CreatePartsOfSpeech()
    {
        await Api.CreatePartOfSpeech(new() { Id = Noun, Name = { { "en", "Noun" } } });
        await Api.CreatePartOfSpeech(new() { Id = Verb, Name = { { "en", "Verb" } } });
    }

    [Fact]
    public async Task AWordComesOncePerMeaning_AtEachGlossesPlace()
    {
        await Word("mbali", Meaning("side"), Meaning("far"), Meaning("rib"));
        await Word("pafupi", Meaning("near"));

        (await Rows()).Should().Equal("far/mbali", "near/pafupi", "rib/mbali", "side/mbali");
    }

    [Fact]
    public async Task RowsWithoutAGloss_ComeLast_ByHeadword()
    {
        await Word("d", Meaning(null));
        await Word("c");
        await Word("b", Meaning(null), Meaning("zebra"));
        await Word("a", Meaning("only in French", ws: "fr"));

        (await Rows()).Should().Equal("zebra/b", "/a", "/b", "/c", "/d");
        (await Api.CountGlossRows()).Should().Be(new GlossRowCount(5, 1));
        (await Api.GetGlossRows().ToArrayAsync()).Single(r => r.Entry.LexemeForm["en"] == "c").SenseId.Should().BeNull();
    }

    [Fact]
    public async Task TheSameGloss_IsSortedByHeadword_ThenByTheOrderOfTheMeanings()
    {
        var first = Meaning("dog");
        var second = Meaning("dog");
        await Word("b");
        await Word("nyumba", Meaning("dog"));
        var garu = await Word("garu", first, Meaning("cat"), second);

        var rows = await Api.GetGlossRows().ToArrayAsync();

        rows.Take(4).Select(r => Show(r, "en")).Should().Equal("cat/garu", "dog/garu", "dog/garu", "dog/nyumba");
        rows[1..3].Select(r => r.SenseId).Should().Equal(first.Id, second.Id);
        rows[1].Entry.Should().BeEquivalentTo(await Api.GetEntry(garu.Id));
    }

    [Fact]
    public async Task RowsWithTheSameGlossOrNone_AreSortedByTheChosenHeadwordWritingSystem()
    {
        await Api.CreateWritingSystem(AnalysisWs("fr") with { Type = WritingSystemType.Vernacular });
        await Api.CreateEntry(new Entry { LexemeForm = { ["en"] = "a", ["fr"] = "z" }, Senses = [Meaning("dog"), Meaning(null)] });
        await Api.CreateEntry(new Entry { LexemeForm = { ["en"] = "b", ["fr"] = "y" }, Senses = [Meaning("dog"), Meaning(null)] });

        (await Rows()).Should().Equal("dog/a", "dog/b", "/a", "/b");
        (await Rows(null, new GlossRowOptions { HeadwordWritingSystem = "fr" })).Should().Equal("dog/b", "dog/a", "/b", "/a");
    }

    [Fact]
    public async Task SortsByTheChosenAnalysisWritingSystem_WithItsCollation()
    {
        await CreateWritingSystemWithCollation(AnalysisWs("cs") with { SystemCollationLocale = "cs" });
        await Word("1", new Sense { Gloss = { ["cs"] = "chata", ["en"] = "a" } });
        await Word("2", new Sense { Gloss = { ["cs"] = "hrad", ["en"] = "b" } });
        await Word("3", new Sense { Gloss = { ["cs"] = "cena" } });
        var czech = new GlossRowOptions("cs");

        // English sorts c before h; Czech treats "ch" as a letter after h.
        (await Rows(null, czech)).Should().Equal("cena/3", "hrad/2", "chata/1");
        (await Rows()).Should().Equal("a/1", "b/2", "/3");
        (await Api.GetGlossLetters(null, czech)).Should().Equal(new EntryLetter("c", 0), new EntryLetter("h", 1), new EntryLetter("ch", 2));
    }

    [Fact]
    public async Task AFilter_HasToMatchTheMeaningOfTheRow()
    {
        await CreatePartsOfSpeech();
        await Word("run", Meaning("a run", Noun), Meaning("to run", Verb), Meaning("unknown"));
        await Word("cat", Meaning("cat", Noun));
        await Word("empty");

        (await Rows(null, Filtered($"Senses.PartOfSpeechId={Noun}"))).Should().Equal("a run/run", "cat/cat");
        (await Rows(null, Filtered("Senses.PartOfSpeechId="))).Should().Equal("unknown/run");
        (await Rows(null, Filtered($"Senses.PartOfSpeechId={Noun}, Senses.Gloss[en]=to run"))).Should().BeEmpty();
        (await Rows(null, Filtered("Senses.Gloss[en]=*run"))).Should().Equal("a run/run", "to run/run");
        (await Rows(null, Filtered("Senses.SemanticDomains=null, LexemeForm[en]=cat"))).Should().Equal("cat/cat");
        (await Rows(null, Filtered("Senses.ExampleSentences=null, LexemeForm[en]=cat"))).Should().Equal("cat/cat");
        (await Rows(null, Filtered("Senses.Pictures=null, LexemeForm[en]=cat"))).Should().Equal("cat/cat");
        (await Rows(null, Filtered("Senses=null"))).Should().Equal("/empty");
        (await Api.CountGlossRows(null, Filtered("Senses.PartOfSpeechId="))).Should().Be(new GlossRowCount(1, 1));
    }

    [Theory]
    [InlineData("water")] // FTS
    [InlineData("wa")] // non-FTS
    public async Task ASearch_ListsTheMeaningsThatMatch_OrAllOfAWordThatMatches(string query)
    {
        await CreatePartsOfSpeech();
        await Word("madzi", Meaning("water", Noun), Meaning("juice", Noun), Meaning("to water", Verb));
        await Word("waterini", Meaning("home"), Meaning(null));
        await Word("moto", Meaning("fire", Noun));

        (await Rows(query)).Should().Equal("home/waterini", "to water/madzi", "water/madzi", "/waterini");
        (await Rows(query, Filtered($"Senses.PartOfSpeechId={Noun}"))).Should().Equal("water/madzi");
        (await Api.CountGlossRows(query)).Should().Be(new GlossRowCount(4, 3));
    }

    [Fact]
    public async Task ASearchInDefinitionsAndExamples_ListsTheMeaningsThatMatch()
    {
        static RichMultiString Text(string text) => new() { ["en"] = new RichString(text, "en") };
        var definition = Meaning("lake");
        definition.Definition = Text("much water");
        var example = Meaning("drink");
        example.ExampleSentences = [new ExampleSentence { Id = Guid.NewGuid(), Sentence = Text("the water") }];
        var translation = Meaning("boil");
        translation.ExampleSentences = [new ExampleSentence { Id = Guid.NewGuid(), Translations = [new Translation { Id = Guid.NewGuid(), Text = Text("hot water") }] }];
        await Word("madzi", Meaning("water"), definition, Meaning("juice"), example, translation);

        (await Rows("water", new GlossRowOptions { SearchFields = ExtraSearchFields.All })).Should().Equal("boil/madzi", "drink/madzi", "lake/madzi", "water/madzi");
        (await Rows("water", new GlossRowOptions { SearchFields = ExtraSearchFields.AllOnly })).Should().Equal("boil/madzi", "drink/madzi", "lake/madzi");
        (await Rows("wa", new GlossRowOptions { SearchFields = ExtraSearchFields.AllOnly })).Should().BeEmpty();
    }

    /// <summary>A note belongs to the word, so it brings all its meanings</summary>
    [Fact]
    public async Task ASearchInNotes_ListsEveryMeaningOfTheWord()
    {
        var word = await Word("madzi", Meaning("lake"), Meaning("juice"));
        await Word("nyanja", Meaning("sea"));
        var after = word.Copy();
        after.Note = new() { ["en"] = new RichString("ask about water", "en") };
        await Api.UpdateEntry(word, after);

        (await Rows("water", new GlossRowOptions { SearchFields = ExtraSearchFields.AllOnly })).Should().Equal("juice/madzi", "lake/madzi");
        (await Rows("water", new GlossRowOptions { SearchFields = ExtraSearchFields.Definition | ExtraSearchFields.Examples })).Should().BeEmpty();
        (await Rows(null, new GlossRowOptions { Filter = new() { GridifyFilter = "Note[en fr]#di*water" } })).Should().Equal("juice/madzi", "lake/madzi");
        (await Rows(null, new GlossRowOptions { Filter = new() { GridifyFilter = "Senses.Definition[en fr]=,Senses.Gloss[en fr]#di^la" } })).Should().Equal("lake/madzi");
    }

    [Fact]
    public async Task TheIndex_IsThatOfTheMeaning_OrOfTheFirstRowOfTheWord()
    {
        var gone = Meaning("middle");
        var mbali = await Word("mbali", Meaning("side"), Meaning("far"), gone);
        var empty = await Word("empty");

        (await Api.GetGlossRowIndex(mbali.Id, mbali.Senses[0].Id)).Should().Be(2);
        (await Api.GetGlossRowIndex(mbali.Id)).Should().Be(0);
        (await Api.GetGlossRowIndex(empty.Id)).Should().Be(3);
        (await Api.GetGlossRowIndex(Guid.NewGuid())).Should().Be(-1);
        (await Api.GetGlossRowIndex(mbali.Id, mbali.Senses[0].Id, null, Filtered("Senses.Gloss[en]=far"))).Should().Be(-1);

        await Api.DeleteSense(mbali.Id, gone.Id);
        (await Api.GetGlossRowIndex(mbali.Id, gone.Id)).Should().Be(-1);
        (await Rows()).Should().Equal("far/mbali", "side/mbali", "/empty");
    }

    [Fact]
    public async Task EntryQueries_StillListAWordOnce()
    {
        await Word("mbali", Meaning("side"), Meaning("far"));

        (await Api.GetEntries().CountAsync()).Should().Be(1);
        (await Api.CountEntries()).Should().Be(1);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public async Task CountPagesIndexesAndLetters_MatchTheList_ForRandomWords(int seed)
    {
        await CreatePartsOfSpeech();
        var random = new Random(seed);
        string?[] glosses = [null, null, "ant", "Ant", "ánt", "bee", "bee sting", "cat", "-dog", "3 eggs"];
        MorphTypeKind[] morphTypes = [MorphTypeKind.Stem, MorphTypeKind.Suffix];
        var words = new List<Entry>();
        for (var i = 0; i < 40; i++)
        {
            words.Add(await Api.CreateEntry(new Entry
            {
                Id = Guid.NewGuid(),
                MorphType = morphTypes[random.Next(2)],
                LexemeForm = { ["en"] = "ab"[random.Next(2)] + (random.Next(2) == 0 ? "" : "nt") },
                Senses = [..Enumerable.Range(0, random.Next(4)).Select(_ => Meaning(glosses[random.Next(glosses.Length)], random.Next(2) == 0 ? Noun : null))],
            }));
        }

        foreach (var query in (string?[])[null, "nt", "ant"])
        foreach (var filter in (string?[])[null, $"Senses.PartOfSpeechId={Noun}", "MorphType=Suffix"])
        {
            var options = new GlossRowOptions(Count: QueryOptions.QueryAll, Filter: filter is null ? null : new EntryFilter { GridifyFilter = filter });
            var because = $"seed {seed}, query {query}, filter {filter}";
            var rows = await Api.GetGlossRows(query, options).ToArrayAsync();
            string GlossOf(GlossRow row) => row.Entry.Senses.SingleOrDefault(s => s.Id == row.SenseId)?.Gloss["en"] ?? "";

            var found = await (query is null ? Api.GetEntries(new QueryOptions(Count: -1)) : Api.SearchEntries(query, new QueryOptions(Count: -1))).ToArrayAsync();
            var expected = found.Where(e => filter?.StartsWith("Morph") is not true || e.MorphType == MorphTypeKind.Suffix)
                .SelectMany(e => e.Senses.DefaultIfEmpty(), (e, s) => (e.Id, Headword: e.LexemeForm["en"], Sense: s))
                .Where(r => filter?.StartsWith("Senses") is not true || r.Sense?.PartOfSpeechId == Noun)
                .Where(r => query is null || r.Headword.Contains(query) || r.Sense?.Gloss["en"].ContainsDiacriticMatch(query, false) is true)
                .Select(r => (r.Id, r.Sense?.Id));
            rows.Select(r => (r.Entry.Id, r.SenseId)).Should().BeEquivalentTo(expected, because);

            var withGloss = rows.TakeWhile(r => GlossOf(r) != "").Count();
            rows.Skip(withGloss).Select(GlossOf).Should().AllBe("", because);
            foreach (var sameGloss in rows.GroupBy(GlossOf))
                sameGloss.Select(r => r.Entry.LexemeForm["en"]).Should().BeInAscendingOrder(StringComparer.Ordinal, because);
            (await Api.CountGlossRows(query, options)).Should().Be(new GlossRowCount(rows.Length, withGloss), because);

            var paged = new List<GlossRow>();
            for (var offset = 0; offset < rows.Length; offset += 7)
                paged.AddRange(await Api.GetGlossRows(query, options with { Offset = offset, Count = 7 }).ToArrayAsync());
            paged.Select(r => (r.Entry.Id, r.SenseId)).Should().Equal(rows.Select(r => (r.Entry.Id, r.SenseId)), because);

            for (var i = 0; i < rows.Length; i += 5)
                (await Api.GetGlossRowIndex(rows[i].Entry.Id, rows[i].SenseId, query, options)).Should().Be(i, because);

            var letters = await Api.GetGlossLetters(query, options);
            letters.Should().OnlyContain(l => l.Index < withGloss, because);
            foreach (var letter in letters.Where(l => l.Letter != ""))
                GlossOf(rows[letter.Index]).Normalize(System.Text.NormalizationForm.FormD).Should().StartWithEquivalentOf(letter.Letter, because);
        }
    }

    [Fact]
    public async Task AfterAMerge_TheMeaningsAreRowsOfTheOtherWord()
    {
        await CreatePartsOfSpeech();
        var source = await Word("nyumba", Meaning("house", Noun), Meaning("dwell", Verb));
        var target = await Word("khomo", Meaning("home", Noun), Meaning("door", Noun));

        var result = target.Copy();
        result.Senses[0].Gloss["en"] = "home; house";
        await Api.MergeEntries(source, target, result, new Dictionary<Guid, Guid> { [source.Senses[0].Id] = target.Senses[0].Id });

        (await Rows()).Should().Equal("door/khomo", "dwell/khomo", "home; house/khomo");
        (await Rows(options: Filtered($"Senses.PartOfSpeechId={Verb}"))).Should().Equal("dwell/khomo");
        (await Rows("dwell")).Should().Equal("dwell/khomo");
        (await Api.CountGlossRows()).Should().Be(new GlossRowCount(3, 3));
        (await Api.GetGlossRowIndex(target.Id, source.Senses[1].Id)).Should().Be(1);
        (await Api.GetGlossRowIndex(source.Id, source.Senses[1].Id)).Should().Be(-1);
    }

    [Fact]
    public async Task TheSameGlossAndHeadword_IsSortedByHomographNumber()
    {
        var words = new[] { await Word("bank", Meaning("money")), await Word("bank", Meaning("money")), await Word("bank", Meaning("money")) };

        (await Numbers()).Should().Equal((words[0].Id, 1), (words[1].Id, 2), (words[2].Id, 3));

        await Api.DeleteEntry(words[0].Id);
        (await Numbers()).Should().Equal((words[1].Id, 1), (words[2].Id, 2));

        async Task<(Guid, int)[]> Numbers() => await Api.GetGlossRows().Select(r => (r.Entry.Id, r.Entry.HomographNumber)).ToArrayAsync();
    }
}
