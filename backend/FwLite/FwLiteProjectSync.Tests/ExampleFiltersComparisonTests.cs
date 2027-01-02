using System.Text.Json;
using FwLiteProjectSync.Tests.Fixtures;
using MiniLcm;
using MiniLcm.Filtering;
using MiniLcm.Media;
using MiniLcm.Models;

namespace FwLiteProjectSync.Tests;

/// <summary>
/// What counts as an example, in a FieldWorks project, in the CRDT project imported from it, and in a plain scan of the words:
/// random words with texts that are missing, blank, in several spans, only a recording or only a translation.
/// </summary>
public class ExampleFiltersComparisonTests : IAsyncLifetime
{
    private const string Audio = "en-Zxxx-x-audio";
    private readonly SyncFixture _fixture = SyncFixture.Create("example-filters-" + Guid.NewGuid().ToString("N")[..8], nameof(ExampleFiltersComparisonTests));

    public Task InitializeAsync() => _fixture.InitializeAsync();
    public Task DisposeAsync() => _fixture.DisposeAsync();

    private async Task CreateWords(Random random, int count)
    {
        var api = _fixture.FwDataApi;
        async Task AddWritingSystem(string ws, WritingSystemType type) =>
            await api.CreateWritingSystem(new WritingSystem { Id = Guid.NewGuid(), WsId = ws, Name = ws, Abbreviation = ws, Font = "Arial", Type = type });
        await AddWritingSystem("fr", WritingSystemType.Analysis);
        await AddWritingSystem("sw", WritingSystemType.Vernacular);
        await AddWritingSystem(Audio, WritingSystemType.Vernacular);
        using var sound = new MemoryStream([1, 2, 3]);
        var recording = (await api.SaveFile(sound, new LcmFileMetadata("sentence.wav", "audio/wav"))).MediaUri!.Value.ToString();

        string[] texts = ["", "", " ", " \t", "\u00a0", "\u2003 ", "ant", " bee "];
        RichString Text(string ws)
        {
            string Next() => texts[random.Next(texts.Length)];
            return random.Next(4) == 0
                ? new RichString([new RichSpan { Text = Next(), Ws = ws }, new RichSpan { Text = Next(), Ws = ws, Bold = RichTextToggle.On }])
                : new RichString(Next(), ws);
        }
        RichMultiString Texts(params string[] wsIds)
        {
            var value = new RichMultiString();
            foreach (var ws in wsIds.Where(_ => random.Next(3) == 0))
                if (Text(ws) is var text && text.GetPlainText() != "") value[ws] = text;
            return value;
        }

        for (var i = 0; i < count; i++)
        {
            await api.CreateEntry(new Entry
            {
                Id = Guid.NewGuid(), LexemeForm = { ["en"] = $"word{i}" },
                Senses = [.. Enumerable.Range(0, random.Next(3)).Select(_ => new Sense
                {
                    Id = Guid.NewGuid(), Gloss = { ["en"] = "gloss" },
                    ExampleSentences = [.. Enumerable.Range(0, random.Next(3)).Select(_ => NewExample())]
                })]
            });
        }
        await _fixture.SyncService.Import(_fixture.CrdtApi, _fixture.FwDataApi);

        ExampleSentence NewExample()
        {
            var example = new ExampleSentence
            {
                Id = Guid.NewGuid(), Sentence = Texts("en", "sw"),
                Translations = [.. Enumerable.Range(0, random.Next(3)).Select(_ => new Translation { Id = Guid.NewGuid(), Text = Texts("en", "fr") })]
            };
            if (random.Next(6) == 0) example.Sentence[Audio] = new RichString(recording, Audio);
            return example;
        }
    }

    private static string Plain(RichMultiString text, string ws) => text.TryGetValue(ws, out var value) ? value.GetPlainText() : "";
    private static bool Blank(string text) => string.IsNullOrWhiteSpace(text);
    private static bool HasText(RichMultiString text) => text.Values.Any(t => !Blank(t.GetPlainText()));

    private static readonly (string Filter, Func<Sense, bool> Matches)[] Filters =
    [
        ("Senses.ExampleSentences=null", s => !s.ExampleSentences.Any(x => HasText(x.Sentence))),
        ("Senses.ExampleSentences!=null", s => s.ExampleSentences.Any(x => HasText(x.Sentence))),
        ("Senses.ExampleSentences.Translations=null", s => s.ExampleSentences.Any(x => HasText(x.Sentence) && !x.Translations.Any(t => HasText(t.Text)))),
        ("Senses.ExampleSentences.Translations!=null", s => s.ExampleSentences.Any(x => HasText(x.Sentence) && x.Translations.Any(t => HasText(t.Text)))),
        ..new[] { "en", "sw" }.SelectMany(ws => new (string, Func<Sense, bool>)[]
        {
            ($"Senses.ExampleSentences.ExistingSentence[{ws}]=", s => s.ExampleSentences.Any(x => HasText(x.Sentence) && Blank(Plain(x.Sentence, ws)))),
            ($"Senses.ExampleSentences.ExistingSentence[{ws}]!=", s => s.ExampleSentences.Any(x => !Blank(Plain(x.Sentence, ws)))),
            ($"Senses.ExampleSentences.Sentence[{ws}]=", s => s.ExampleSentences.Any(x => Plain(x.Sentence, ws) == "")),
        }),
        ($"Senses.ExampleSentences.ExistingSentence[{Audio}]=", s => s.ExampleSentences.Any(x => HasText(x.Sentence) && Plain(x.Sentence, Audio) == "")),
        ("Senses.ExampleSentences.ExistingSentence[en sw]=", s => s.ExampleSentences.Any(x => HasText(x.Sentence) && Blank(Plain(x.Sentence, "en")) && Blank(Plain(x.Sentence, "sw")))),
        ..new[] { "en", "fr" }.SelectMany(ws => new (string, Func<Sense, bool>)[]
        {
            ($"Senses.ExampleSentences.SentenceTranslation[{ws}]=", s => s.ExampleSentences.Any(x => HasText(x.Sentence) && x.Translations.All(t => Blank(Plain(t.Text, ws))))),
            ($"Senses.ExampleSentences.SentenceTranslation[{ws}]!=", s => s.ExampleSentences.Any(x => HasText(x.Sentence) && x.Translations.Any(t => !Blank(Plain(t.Text, ws))))),
        }),
        ("Senses.ExampleSentences.SentenceTranslation[en fr]=", s => s.ExampleSentences.Any(x => HasText(x.Sentence) && x.Translations.All(t => Blank(Plain(t.Text, "en")) && Blank(Plain(t.Text, "fr"))))),
    ];

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public async Task EveryFilterAboutExamplesFindsWhatAPlainScanFinds(int seed)
    {
        await CreateWords(new Random(seed), 300);
        var all = await _fixture.CrdtApi.GetAllEntries().ToArrayAsync();
        if (Environment.GetEnvironmentVariable("WORDS_FILE") is { Length: > 0 } file)
            await File.WriteAllTextAsync($"{file}{seed}.json", JsonSerializer.Serialize(all, new JsonSerializerOptions(JsonSerializerDefaults.Web)));

        var failures = new List<string>();
        foreach (var (filter, matches) in Filters)
        {
            var expected = all.Where(e => e.Senses.Any(matches)).Select(e => e.Id).ToHashSet();
            var options = new QueryOptions(Count: QueryOptions.QueryAll, Filter: new EntryFilter { GridifyFilter = filter });
            foreach (var (name, api) in new (string, IMiniLcmApi)[] { ("FieldWorks", _fixture.FwDataApi), ("CRDT", _fixture.CrdtApi) })
            {
                var found = await api.GetEntries(options).ToArrayAsync();
                if (!expected.SetEquals(found.Select(e => e.Id)))
                    failures.Add($"{name}, {filter}: {found.Length}, expected {expected.Count}, e.g. {JsonSerializer.Serialize((all.FirstOrDefault(e => expected.Contains(e.Id) != found.Any(f => f.Id == e.Id)))?.Senses.SelectMany(s => s.ExampleSentences).Select(x => new { S = x.Sentence, T = x.Translations.Select(t => t.Text) }))}");
                if (await api.CountEntries(null, options) != found.Length) failures.Add($"{name}, {filter}: count");
            }
            if (expected.Count == 0 || expected.Count == all.Length) failures.Add($"{filter} says nothing: {expected.Count}");
        }
        failures.Should().BeEmpty();
    }
}
