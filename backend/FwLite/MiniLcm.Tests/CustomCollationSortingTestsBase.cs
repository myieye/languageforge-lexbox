using MiniLcm.Filtering;

namespace MiniLcm.Tests;

public abstract class CustomCollationSortingTestsBase : MiniLcmTestBase
{
    /// <summary>
    /// Creates a writing system with the collation set on it. FwData only imports collation from FLEx, so its
    /// implementation sets the collation on the LCM writing system directly.
    /// </summary>
    protected virtual async Task CreateWritingSystemWithCollation(WritingSystem writingSystem)
    {
        await Api.CreateWritingSystem(writingSystem);
    }

    private static WritingSystem NewWs(WritingSystemId wsId) => new()
    {
        Id = Guid.NewGuid(),
        Type = WritingSystemType.Vernacular,
        WsId = wsId,
        Name = "Collation test",
        Abbreviation = "Ct",
        Font = "Arial",
    };

    private async Task<string[]> SortedHeadwords(WritingSystemId wsId, params string[] lexemeForms)
    {
        var ids = new HashSet<Guid>();
        foreach (var lexemeForm in lexemeForms)
        {
            var entry = await Api.CreateEntry(new() { LexemeForm = { { wsId, lexemeForm } } });
            ids.Add(entry.Id);
        }

        return await Api
            .GetEntries(new QueryOptions(new SortOptions(SortField.Headword, wsId)))
            .Where(e => ids.Contains(e.Id))
            .Select(e => e.LexemeForm[wsId])
            .ToArrayAsync();
    }

    [Fact]
    public async Task HeadwordSort_UsesIcuCollationRules()
    {
        WritingSystemId wsId = "en-x-icu-test";
        await CreateWritingSystemWithCollation(NewWs(wsId) with { IcuCollationRules = "&z < a" });

        var headwords = await SortedHeadwords(wsId, "apple", "zebra");

        headwords.Should().Equal("zebra", "apple");
    }

    [Fact]
    public async Task HeadwordSort_UsesSystemCollationLocale()
    {
        WritingSystemId wsId = "cs";
        await CreateWritingSystemWithCollation(NewWs(wsId) with { SystemCollationLocale = "cs" });

        // English sorts c before h; Czech treats "ch" as a letter after h.
        var headwords = await SortedHeadwords(wsId, "cha", "ha");

        headwords.Should().Equal("ha", "cha");
    }

    private async Task<(string Letter, string? FirstWord)[]> Letters(SortOptions order)
    {
        var letters = await Api.GetEntryLetters(null, new IndexQueryOptions(order));
        var words = await Api.GetEntries(new QueryOptions(order)).Select(e => e.LexemeForm[order.WritingSystem].Normalize()).ToArrayAsync();
        return [..letters.Select(l => (l.Letter, (string?)words[l.Index]))];
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task EntryLetters_FollowIcuCollationRules(bool ascending)
    {
        WritingSystemId wsId = "en-x-icu-test";
        await CreateWritingSystemWithCollation(NewWs(wsId) with { IcuCollationRules = "&n < ng <<< Ng &z < a" });
        await SortedHeadwords(wsId, "nzo", "nga", "Ngo", "o", "náb", "apple", "zebra");

        var letters = await Letters(new SortOptions(SortField.Headword, wsId, ascending));

        letters.Where(l => l.Letter != "").Should().Equal(ascending
            ? [("n", "nzo"), ("Ng", "Ngo"), ("o", "o"), ("z", "zebra"), ("a", "apple")]
            : [("a", "apple"), ("z", "zebra"), ("o", "o"), ("Ng", "nga"), ("n", "náb")]);
    }

    [Fact]
    public async Task EntryLetters_FollowSystemCollationLocale()
    {
        WritingSystemId wsId = "cs";
        await CreateWritingSystemWithCollation(NewWs(wsId) with { SystemCollationLocale = "cs" });
        await SortedHeadwords(wsId, "cha", "ha", "čaj", "cep", "ábel", "abc", "ihned");

        var letters = await Letters(new SortOptions(SortField.Headword, wsId));

        letters.Where(l => l.Letter != "").Should()
            .Equal(("a", "abc"), ("c", "cep"), ("č", "čaj"), ("h", "ha"), ("ch", "cha"), ("i", "ihned"));
    }

    /// <summary>Beginnings of words, with the letter they belong to in Czech and in English.</summary>
    private static readonly (string Beginning, string Czech, string English)[] Beginnings =
    [
        ("a", "a", "a"), ("Á", "a", "a"), ("a\u0301", "a", "a"), ("c", "c", "c"), ("C", "c", "c"), ("č", "č", "c"), ("c\u030C", "č", "c"),
        ("ch", "ch", "c"), ("Ch", "ch", "c"), ("d", "d", "d"), ("h", "h", "h"), ("z", "z", "z"), ("Ž", "ž", "z"), ("ŋ", "ŋ", "ŋ"), ("ʔ", "ʔ", "ʔ"),
        ("3", "", ""), ("-a", "", ""), ("(c", "", ""), ("ˈd", "", ""), ("ˌa", "", ""),
    ];

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public async Task EntryLetters_MatchTheList_ForRandomWords(int seed)
    {
        await CreateWritingSystemWithCollation(NewWs("cs") with { SystemCollationLocale = "cs" });
        var random = new Random(seed);
        var letterOf = new Dictionary<(Guid, WritingSystemId), string>();
        MorphTypeKind[] morphTypes = [MorphTypeKind.Stem, MorphTypeKind.Stem, MorphTypeKind.Suffix, MorphTypeKind.Prefix];
        for (var i = 0; i < 120; i++)
        {
            var entry = new Entry { Id = Guid.NewGuid(), MorphType = morphTypes[random.Next(morphTypes.Length)] };
            foreach (WritingSystemId ws in (WritingSystemId[])["cs", "en"])
            {
                letterOf[(entry.Id, ws)] = "";
                // the citation form wins over the lexeme form, and either or both can be missing
                foreach (var form in (MultiString[])[entry.LexemeForm, entry.CitationForm])
                {
                    if (random.Next(3) == 0) continue;
                    var (beginning, czech, english) = Beginnings[random.Next(Beginnings.Length)];
                    // so few endings that there are homographs
                    form[ws] = beginning + "eo"[random.Next(2)] + (random.Next(2) == 0 ? "" : "s");
                    letterOf[(entry.Id, ws)] = ws == "cs" ? czech : english;
                }
            }
            await Api.CreateEntry(entry);
        }

        foreach (WritingSystemId ws in (WritingSystemId[])["cs", "en"])
        foreach (var ascending in (bool[])[true, false])
        foreach (var query in (string?[])[null, "e", "os"])
        foreach (var filter in (EntryFilter?[])[null, new EntryFilter { GridifyFilter = "LexemeForm[en]=*s" }])
        {
            var order = new SortOptions(SortField.Headword, ws, ascending);
            var options = new QueryOptions(order, Filter: filter, Count: QueryOptions.QueryAll);
            var entries = await (query is null ? Api.GetEntries(options) : Api.SearchEntries(query, options)).ToArrayAsync();
            var inList = entries.Select(e => letterOf[(e.Id, ws)]).ToArray();
            var expected = inList.Index().Where(l => l.Index == 0 || inList[l.Index - 1] != l.Item).Select(l => (l.Item, l.Index));

            var letters = await Api.GetEntryLetters(query, new IndexQueryOptions(order, Filter: filter));

            letters.Select(l => (LetterOfBeginning(l.Letter, ws), l.Index))
                .Should().Equal(expected, "seed {0}, {1}, ascending {2}, query {3}, filter {4}", seed, ws, ascending, query, filter?.GridifyFilter);
        }

        static string LetterOfBeginning(string text, WritingSystemId ws)
        {
            var beginning = Beginnings.FirstOrDefault(b => b.Beginning.Normalize().Equals(text, StringComparison.OrdinalIgnoreCase));
            return (ws == "cs" ? beginning.Czech : beginning.English) ?? text;
        }
    }

    [Fact]
    public async Task ComplexForms_SortByDefaultVernacularCollation()
    {
        WritingSystemId wsId = "de";
        await CreateWritingSystemWithCollation(NewWs(wsId) with { IcuCollationRules = "&z < a" });
        // the default vernacular writing system is the first one
        var vernacular = (await Api.GetWritingSystems()).Vernacular.First();
        await Api.MoveWritingSystem(wsId, WritingSystemType.Vernacular, new(null, vernacular.WsId));

        var component = await Api.CreateEntry(new() { LexemeForm = { { wsId, "base" } } });
        var apple = await Api.CreateEntry(new() { LexemeForm = { { wsId, "apple" } } });
        var zebra = await Api.CreateEntry(new() { LexemeForm = { { wsId, "zebra" } } });
        await Api.CreateComplexFormComponent(ComplexFormComponent.FromEntries(apple, component));
        await Api.CreateComplexFormComponent(ComplexFormComponent.FromEntries(zebra, component));

        var entry = await Api.GetEntry(component.Id);

        entry!.ComplexForms.Select(c => c.ComplexFormHeadword).Should().Equal("zebra", "apple");
    }
}
