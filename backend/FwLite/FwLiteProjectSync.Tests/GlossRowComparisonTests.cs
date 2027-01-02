using FwLiteProjectSync.Tests.Fixtures;
using MiniLcm;
using MiniLcm.Culture;
using MiniLcm.Filtering;
using MiniLcm.Models;

namespace FwLiteProjectSync.Tests;

/// <summary>A FieldWorks project and the CRDT project imported from it have to list the same rows in the same order.</summary>
public class GlossRowComparisonTests : IAsyncLifetime
{
    private static readonly string[] AnalysisWritingSystems = ["en", "fr"];
    private readonly SyncFixture _fixture = SyncFixture.Create(nameof(GlossRowComparisonTests), nameof(GlossRowComparisonTests));
    private readonly PartOfSpeech[] _partsOfSpeech = [.. new[] { "Noun", "Verb" }.Select(name => new PartOfSpeech { Id = Guid.NewGuid(), Name = { ["en"] = name } })];
    private readonly SemanticDomain[] _domains = [.. new[] { "9.1", "9.1.1", "9.2" }.Select(code => new SemanticDomain { Id = Guid.NewGuid(), Code = code, Name = { ["en"] = code } })];
    private readonly Publication _otherPublication = new() { Id = Guid.NewGuid(), Name = { ["en"] = "Other" } };
    private readonly ComplexFormType _complexFormType = new() { Id = Guid.NewGuid(), Name = new() { ["en"] = "Test compound" } };

    public Task InitializeAsync() => _fixture.InitializeAsync();
    public Task DisposeAsync() => _fixture.DisposeAsync();

    private async Task CreateWords(Random random, int count)
    {
        var api = _fixture.FwDataApi;
        await api.CreateWritingSystem(new WritingSystem { Id = Guid.NewGuid(), WsId = "fr", Name = "French", Abbreviation = "fr", Font = "Arial", Type = WritingSystemType.Analysis });
        await api.CreateWritingSystem(new WritingSystem { Id = Guid.NewGuid(), WsId = "sw", Name = "Swahili", Abbreviation = "sw", Font = "Arial", Type = WritingSystemType.Vernacular });
        foreach (var partOfSpeech in _partsOfSpeech) await api.CreatePartOfSpeech(partOfSpeech);
        foreach (var domain in _domains) await api.CreateSemanticDomain(domain);
        await api.CreatePublication(_otherPublication);
        await api.CreateComplexFormType(_complexFormType);
        var publications = await api.GetPublications().ToArrayAsync();

        string[] texts = ["", "", "ant", "Ant", "ánt", "ANT hill", "plant", "bee", "bee sting", "co-op", "coop", "-dog", " dog", "3 eggs", "(egg)", "œuf"];
        string Text() => texts[random.Next(texts.Length)];
        bool Sometimes(int oneIn = 2) => random.Next(oneIn) == 0;
        MultiString Forms(params string[] wsIds)
        {
            var value = new MultiString();
            foreach (var ws in wsIds) if (Text() is { Length: > 0 } text) value[ws] = text;
            return value;
        }
        // a FieldWorks project keeps a space between the marker and the form when it searches headwords ("- dog"), also by word
        MultiString Trimmed(MultiString forms)
        {
            foreach (var ws in forms.Values.Keys.ToArray()) forms[ws] = forms[ws].Trim();
            return forms;
        }
        RichMultiString RichTexts(params string[] wsIds)
        {
            var value = new RichMultiString();
            foreach (var ws in wsIds) if (Sometimes(3) && Text() is { Length: > 0 } text) value[ws] = new RichString(text, ws);
            return value;
        }
        MorphTypeKind[] morphTypes = [MorphTypeKind.Stem, MorphTypeKind.Suffix, MorphTypeKind.Phrase];

        for (var i = 0; i < count; i++)
        {
            await api.CreateEntry(new Entry
            {
                Id = Guid.NewGuid(),
                MorphType = morphTypes[random.Next(morphTypes.Length)],
                LexemeForm = Trimmed(Forms("en", "sw")),
                CitationForm = Sometimes(3) ? Trimmed(Forms("en", "sw")) : new(),
                PublishIn = [.. publications.Where(_ => Sometimes())],
                ComplexFormTypes = Sometimes(4) ? [_complexFormType] : [],
                Senses =
                [
                    ..Enumerable.Range(0, random.Next(4)).Select(_ => new Sense
                    {
                        Id = Guid.NewGuid(),
                        Gloss = Forms(AnalysisWritingSystems),
                        Definition = RichTexts(AnalysisWritingSystems),
                        PartOfSpeechId = Sometimes(3) ? null : _partsOfSpeech[random.Next(2)].Id,
                        SemanticDomains = [.. _domains.Where(_ => Sometimes(3))],
                        ExampleSentences =
                        [
                            ..Enumerable.Range(0, random.Next(3)).Select(_ => new ExampleSentence
                            {
                                Id = Guid.NewGuid(),
                                Sentence = RichTexts("en", "sw"),
                                Translations = Sometimes() ? [new Translation { Id = Guid.NewGuid(), Text = RichTexts(AnalysisWritingSystems) }] : [],
                            }),
                        ],
                    }),
                ],
            });
        }

        await _fixture.SyncService.Import(_fixture.CrdtApi, _fixture.FwDataApi);
    }

    private sealed record FilterCase(string? Filter, Func<Entry, Sense?, bool> Matches);

    /// <summary>What the word list's filters can ask for (list-query.ts), with what a row has to have.</summary>
    private FilterCase[] Filters()
    {
        var noun = _partsOfSpeech[0].Id;
        static string Plain(RichMultiString text, string ws) => text.TryGetValue(ws, out var value) ? value.GetPlainText() : "";
        static bool HasText(RichMultiString text) => text.Values.Any(t => !string.IsNullOrWhiteSpace(t.GetPlainText()));
        FilterCase[] simple =
        [
            new("Senses.SemanticDomains=null", (_, s) => s is { SemanticDomains.Count: 0 }),
            new("Senses.PartOfSpeechId=", (_, s) => s is { PartOfSpeechId: null }),
            new("PublishIn=null", (e, _) => e.PublishIn.Count == 0),
            new("Senses=null", (_, s) => s is null),
            new("Senses!=null", (_, s) => s is not null),
            new("Senses.ExampleSentences=null", (_, s) => s is not null && !s.ExampleSentences.Any(x => HasText(x.Sentence))),
            new("Senses.ExampleSentences.Translations=null", (_, s) => s?.ExampleSentences.Any(x => HasText(x.Sentence) && !x.Translations.Any(t => HasText(t.Text))) is true),
            new("Senses.ExampleSentences.ExistingSentence[sw]=", (_, s) => s?.ExampleSentences.Any(x => HasText(x.Sentence) && Plain(x.Sentence, "sw") == "") is true),
            new("Senses.Pictures=null", (_, s) => s is not null),
            new("Senses.SemanticDomains.Code=9.1", (_, s) => s?.SemanticDomains.Any(d => d.Code == "9.1") is true),
            new("Senses.SemanticDomains.Code^9.1", (_, s) => s?.SemanticDomains.Any(d => d.Code.StartsWith("9.1")) is true),
            new($"Senses.PartOfSpeechId={noun}", (_, s) => s?.PartOfSpeechId == noun),
            new($"Senses.SemanticDomains.Id={_domains[2].Id}", (_, s) => s?.SemanticDomains.Any(d => d.Id == _domains[2].Id) is true),
            new($"PublishIn.Id={_otherPublication.Id}", (e, _) => e.PublishIn.Any(p => p.Id == _otherPublication.Id)),
            new("ComplexFormTypes=null", (e, _) => e.ComplexFormTypes.Count == 0),
            new("CommentThreads!=null", (_, _) => false),
            new("(MorphType=Stem|MorphType=Phrase)", (e, _) => e.MorphType is MorphTypeKind.Stem or MorphTypeKind.Phrase),
            new("(LexemeForm[en]#di*ant|LexemeForm[sw]#di*ant)", (e, _) => new[] { "en", "sw" }.Any(ws => e.LexemeForm[ws].ContainsDiacriticMatch("ant", false))),
            new("(LexemeForm[en]=)", (e, _) => e.LexemeForm["en"] == ""),
            new("(CitationForm[en]#i^ant)", (e, _) => e.CitationForm["en"].StartsWithDiacriticMatch("ant", true)),
            new("(senses.gloss[en]#di*ant|senses.gloss[fr]#di*ant)", (_, s) => AnalysisWritingSystems.Any(ws => s?.Gloss[ws].ContainsDiacriticMatch("ant", false) is true)),
            new("(senses.gloss[en]=bee)", (_, s) => s?.Gloss["en"] == "bee"),
            new("(senses.gloss[en]!=bee)", (_, s) => s is not null && s.Gloss["en"] != "bee"),
            new("Senses.Gloss[en]=", (_, s) => s?.Gloss["en"] == ""),
            new("Senses.Definition[en]=", (_, s) => s is not null && Plain(s.Definition, "en") == ""),
            new("Senses.ExampleSentences.Sentence[sw]=", (_, s) => s?.ExampleSentences.Any(x => Plain(x.Sentence, "sw") == "") is true),
            new("Senses.ExampleSentences.Translations.Text[en]=", (_, s) => s?.ExampleSentences.Any(x => x.Translations.All(t => Plain(t.Text, "en") == "")) is true),
            new("Senses.ExampleSentences.SentenceTranslation[en]=", (_, s) => s?.ExampleSentences.Any(x => x.Sentence.Values.Any(t => !string.IsNullOrEmpty(t.GetPlainText())) && x.Translations.All(t => Plain(t.Text, "en") == "")) is true),
        ];
        return
        [
            new(null, (_, _) => true),
            ..simple,
            ..simple.Zip(simple.Skip(5), (a, b) => new FilterCase($"{a.Filter}, {b.Filter}", (e, s) => a.Matches(e, s) && b.Matches(e, s))),
        ];
    }

    /// <summary>The word matches, or the row's own meaning does.</summary>
    private static bool SearchFinds(string query, ExtraSearchFields fields, Entry entry, Sense? sense)
    {
        bool Contains(string? text) => text?.ContainsDiacriticMatch(query, false) is true;
        bool AnyContains(RichMultiString texts) => texts.Values.Any(text => Contains(text.GetPlainText()));
        var marker = entry.MorphType == MorphTypeKind.Suffix ? "-" : "";
        var core = entry.CitationForm.Values.Values.Any(Contains)
            || entry.LexemeForm.Values.Any(form => entry.CitationForm[form.Key] == "" && Contains(marker + form.Value.Trim()))
            || entry.LexemeForm.Values.Values.Any(Contains)
            || sense?.Gloss.Values.Values.Any(Contains) is true;
        if (fields == ExtraSearchFields.None) return core;
        var extra = sense is not null && (AnyContains(sense.Definition)
            || sense.ExampleSentences.Any(e => AnyContains(e.Sentence) || e.Translations.Any(t => AnyContains(t.Text))));
        return fields == ExtraSearchFields.AllOnly ? extra && !core : core || extra;
    }

    [Fact]
    public async Task BothProjectTypes_ListTheSameRows_ForEveryFilterAndSearch()
    {
        await CreateWords(new Random(1), 60);
        var all = await _fixture.CrdtApi.GetAllEntries().ToArrayAsync();
        var allRows = all.SelectMany(e => e.Senses.DefaultIfEmpty(), (Entry, Sense) => (Entry, Sense)).ToArray();
        (string? Query, ExtraSearchFields Fields)[] searches =
        [
            (null, ExtraSearchFields.None), ("an", ExtraSearchFields.None), ("ant", ExtraSearchFields.None), ("-dog", ExtraSearchFields.None),
            ("bee", ExtraSearchFields.All), ("ant", ExtraSearchFields.AllOnly),
        ];
        var failures = new List<string>();
        var checkedCount = 0;
        foreach (var (query, fields) in searches)
        foreach (var (filter, matches) in query is null ? Filters() : Filters().Where((_, i) => i % 6 == 0))
        foreach (var ws in query is null && filter?.Contains(", ") is not true ? AnalysisWritingSystems : ["en"])
        {
            var name = $"query {query} {fields}, filter {filter}, {ws}";
            var options = new GlossRowOptions(ws, QueryOptions.QueryAll, Filter: filter is null ? null : new EntryFilter { GridifyFilter = filter })
            {
                HeadwordWritingSystem = ws == "en" ? "en" : "sw", SearchFields = fields,
            };
            var fwData = await Read(_fixture.FwDataApi, query, options);
            var crdt = await Read(_fixture.CrdtApi, query, options);
            if (!fwData.SequenceEqual(crdt))
                failures.Add($"{name}: {fwData.Length} rows in FieldWorks, {crdt.Length} in CRDT{(fwData.ToHashSet().SetEquals(crdt) ? ", in another order" : "")}");
            var expected = allRows.Where(r => matches(r.Entry, r.Sense) && (query is null || SearchFinds(query, fields, r.Entry, r.Sense))).Select(r => (r.Entry.Id, r.Sense?.Id)).ToHashSet();
            if (!expected.SetEquals(crdt))
                failures.Add($"{name}: {crdt.Length} rows, expected {expected.Count}");
            // a new shape of query takes the CRDT side a while to build
            if (checkedCount++ % 4 != 0) continue;
            foreach (var api in (IMiniLcmApi[])[_fixture.FwDataApi, _fixture.CrdtApi])
                if (await DisagreesWithItself(api, query, options, ws) is { } problem) failures.Add($"{name}, {api.GetType().Name}: {problem}");
        }

        failures.Should().BeEmpty();
    }

    private static async Task<(Guid, Guid?)[]> Read(IMiniLcmApi api, string? query, GlossRowOptions options)
    {
        return await api.GetGlossRows(query, options).Select(r => (r.Entry.Id, r.SenseId)).ToArrayAsync();
    }

    private static async Task<string?> DisagreesWithItself(IMiniLcmApi api, string? query, GlossRowOptions options, string ws)
    {
        var rows = await api.GetGlossRows(query, options).ToArrayAsync();
        var ids = rows.Select(r => (r.Entry.Id, r.SenseId)).ToArray();
        var withGloss = rows.Count(r => r.Entry.Senses.SingleOrDefault(s => s.Id == r.SenseId)?.Gloss[ws] is { Length: > 0 });
        if (await api.CountGlossRows(query, options) != new GlossRowCount(rows.Length, withGloss)) return "count";
        if (await api.CountGlossRows(query, options with { CountLimit = 5 }) is var limited && limited.Count != Math.Min(5, rows.Length)) return $"limited count {limited}";
        for (var offset = 0; offset < rows.Length; offset += 25)
            if (!(await Read(api, query, options with { Offset = offset, Count = 25 })).SequenceEqual(ids.Skip(offset).Take(25))) return $"page at {offset}";
        for (var i = 0; i < rows.Length; i += 11)
        {
            if (await api.GetGlossRowIndex(ids[i].Item1, ids[i].SenseId, query, options) != i) return $"index of {i}";
            if (await api.GetGlossRowIndex(ids[i].Item1, null, query, options) != Array.FindIndex(ids, r => r.Item1 == ids[i].Item1)) return $"first index of {i}";
        }
        return null;
    }
}
