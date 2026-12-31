using FwLiteProjectSync.Tests.Fixtures;
using MiniLcm;
using MiniLcm.Filtering;
using MiniLcm.Models;

namespace FwLiteProjectSync.Tests;

/// <summary>A FieldWorks project and the CRDT project imported from it have to find the same words in the same order.</summary>
public class SearchResultComparisonTests : IAsyncLifetime
{
    private readonly SyncFixture _fixture = SyncFixture.Create($"search-results-{Guid.NewGuid():N}", nameof(SearchResultComparisonTests));

    public Task InitializeAsync() => _fixture.InitializeAsync();
    public Task DisposeAsync() => _fixture.DisposeAsync();

    private static readonly string[] Texts =
    [
        "", "", "ant", "Ant", "\u00E1nt", "ANT hill", "plant", "to ant", "ant, bee", "bee; ant", "bee sting", "ants", "co-op", "coop", "3 eggs", "(egg)", "\u0153uf", "an anthill ant", "e\u0301te\u0301", "ete", "un \u00E9t\u00E9",
    ];

    private async Task CreateWords(Random random, int count)
    {
        var api = _fixture.FwDataApi;
        await api.CreateWritingSystem(new WritingSystem { Id = Guid.NewGuid(), WsId = "fr", Name = "French", Abbreviation = "fr", Font = "Arial", Type = WritingSystemType.Analysis });
        await api.CreateWritingSystem(new WritingSystem { Id = Guid.NewGuid(), WsId = "sw", Name = "Swahili", Abbreviation = "sw", Font = "Arial", Type = WritingSystemType.Vernacular });
        MultiString Plain(params string[] wsIds)
        {
            var value = new MultiString();
            foreach (var ws in wsIds) if (Texts[random.Next(Texts.Length)] is { Length: > 0 } text) value[ws] = text;
            return value;
        }
        RichMultiString Rich(params string[] wsIds)
        {
            var value = new RichMultiString();
            foreach (var ws in wsIds) if (random.Next(3) == 0 && Texts[random.Next(Texts.Length)] is { Length: > 0 } text) value[ws] = new RichString(text, ws);
            return value;
        }
        MorphTypeKind[] morphTypes = [MorphTypeKind.Stem, MorphTypeKind.Suffix, MorphTypeKind.Phrase];
        for (var i = 0; i < count; i++)
        {
            var morphType = morphTypes[random.Next(morphTypes.Length)];
            // No query matches the form of a suffix: whether "ant" is the start of "-ant" differs between the two
            var isUnmatched = morphType == MorphTypeKind.Suffix || random.Next(4) == 0;
            await api.CreateEntry(new Entry
            {
                Id = Guid.NewGuid(),
                MorphType = morphType,
                LexemeForm = isUnmatched ? new() { ["en"] = "zo", ["sw"] = "zo" } : Plain("en", "sw"),
                CitationForm = !isUnmatched && random.Next(3) == 0 ? Plain("en", "sw") : new(),
                Note = Rich("en", "fr"),
                Senses =
                [
                    ..Enumerable.Range(0, random.Next(4)).Select(_ => new Sense
                    {
                        Id = Guid.NewGuid(),
                        Gloss = Plain("en", "fr"),
                        Definition = Rich("en", "fr"),
                        ExampleSentences =
                        [
                            ..Enumerable.Range(0, random.Next(3)).Select(_ => new ExampleSentence
                            {
                                Id = Guid.NewGuid(),
                                Sentence = Rich("en", "sw"),
                                Translations = random.Next(2) == 0 ? [new Translation { Id = Guid.NewGuid(), Text = Rich("en", "fr") }] : [],
                            }),
                        ],
                    }),
                ],
            });
        }
        await _fixture.SyncService.Import(_fixture.CrdtApi, _fixture.FwDataApi);
    }

    [Theory]
    [InlineData(1)]
        public async Task TheSameWordsInTheSameOrder(int seed)
    {
        var random = new Random(seed);
        await CreateWords(random, 60);
        string?[] queries = [null, "ant", "Ant", "\u00E1nt", "ant ", "an", "t", "ete", "\u00E9t\u00E9", "egg", "bee", "co-op", "-ant", "uf", "a"];
        string?[] filters =
        [
            null, null, "Note[en fr]=", "Note[en fr]!=", "Note[en]#di*ant", "Senses.Definition[en fr]=", "Senses.Definition[en fr]#di*an",
            "Senses.ExampleSentences.Sentence[en sw]=", "Senses.ExampleSentences.Translations.Text[en fr]!=", "(MorphType=Stem|MorphType=Phrase),Senses.Gloss[fr]#di*t",
        ];
        ExtraSearchFields[] fields = [ExtraSearchFields.None, ExtraSearchFields.Definition, ExtraSearchFields.Notes, ExtraSearchFields.All, ExtraSearchFields.AllOnly];
        List<string> differences = [];
        var found = 0;
        for (var i = 0; i < 60; i++)
        {
            var query = queries[random.Next(queries.Length)];
            var ws = random.Next(3) == 0 ? "sw" : "en";
            var order = new SortOptions(query is not null && random.Next(3) > 0 ? SortField.SearchRelevance : SortField.Headword, ws);
            var filter = filters[random.Next(filters.Length)] is { } gridify ? new EntryFilter { GridifyFilter = gridify } : null;
            var options = new QueryOptions(order, null, QueryOptions.QueryAll, 0, filter, random.Next(4) == 0) { SearchFields = fields[random.Next(fields.Length)] };
            var fwData = await Search(_fixture.FwDataApi);
            var crdt = await Search(_fixture.CrdtApi);
            found += crdt.Length;
            var asked = $"'{query}' {options.SearchFields} by {order.Field} {ws} {filter?.GridifyFilter} diacritics: {options.MatchDiacritics}";
            if (!fwData.SequenceEqual(crdt))
            {
                var first = fwData.Zip(crdt).TakeWhile(p => p.First == p.Second).Count();
                differences.Add($"{asked}\n  only in FieldWorks {await Names(fwData.Except(crdt))}, only in CRDT {await Names(crdt.Except(fwData))}, from {first} on FieldWorks {await Names(fwData.Skip(first))}, CRDT {await Names(crdt.Skip(first))}");
                continue;
            }

            var index = new IndexQueryOptions(order, null, filter, options.MatchDiacritics) { SearchFields = options.SearchFields };
            foreach (var api in new IMiniLcmApi[] { _fixture.FwDataApi, _fixture.CrdtApi })
            {
                if (await api.CountEntries(query, options) != crdt.Length) differences.Add($"count of {asked}");
                if (crdt.Length > 0)
                {
                    var at = random.Next(crdt.Length);
                    if (await api.GetEntryIndex(crdt[at], query, index) != at) differences.Add($"index of {asked}");
                }
            }
            var (letters, crdtLetters) = (await _fixture.FwDataApi.GetEntryLetters(query, index), await _fixture.CrdtApi.GetEntryLetters(query, index));
            if (!letters.SequenceEqual(crdtLetters)) differences.Add($"letters of {asked}");

            Task<Guid[]> Search(IMiniLcmApi api) =>
                (query is null ? api.GetEntries(options) : api.SearchEntries(query, options)).Select(e => e.Id).ToArrayAsync().AsTask();
        }
        differences.Take(8).Should().BeEmpty($"{differences.Count} differ");
        found.Should().BeGreaterThan(300);
    }

    private async Task<string> Names(IEnumerable<Guid> ids)
    {
        List<string> names = [];
        foreach (var id in ids.Take(3))
        {
            var entry = (await _fixture.CrdtApi.GetEntry(id))!;
            names.Add($"{entry.MorphType} {string.Join("+", entry.LexemeForm.Values.Select(v => $"{v.Key}={v.Value}({v.Value.Length})"))} / {string.Join("+", entry.CitationForm.Values.Select(v => $"{v.Key}={v.Value}({v.Value.Length})"))}: {string.Join("+", entry.Senses.SelectMany(s => s.Gloss.Values.Values))}");
        }
        return $"[{string.Join("; ", names)}]";
    }
}
