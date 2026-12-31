using System.Text;
using MiniLcm.Culture;
using MiniLcm.Filtering;

namespace MiniLcm.Tests;

/// <summary>Searches and filters after random edits, compared with reading through all words</summary>
public abstract class SearchEqualsScanTestsBase : MiniLcmTestBase
{
    private static readonly string[] Languages = ["en", "fr"];
    private static readonly string[] Texts =
    [
        "house", "big house", "houses", "hut, house", "été", "ete", "to eat", "heat", "straße", "søk", "بيت كبير", "كتاب", "घर बड़ा", "कि", "a%b_c", "%", "\"quoted\" word",
        "it's -ing", "star*light", "[x] (y) {z}", "a,b|c", "back\\slash", "Wort\u200Eend", "ox", "x", "water the plants", "The Water", "𐐷𐐲𐑌", "to be; or", "-un", "AND OR NOT", "naïve café"
    ];

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public async Task TheSameWordsInAStableOrder(int seed)
    {
        await Api.CreateWritingSystem(new WritingSystem { Id = Guid.NewGuid(), WsId = "fr", Name = "fr", Abbreviation = "fr", Font = "Arial", Type = WritingSystemType.Analysis });
        await Api.CreateWritingSystem(new WritingSystem { Id = Guid.NewGuid(), WsId = "fr", Name = "fr", Abbreviation = "fr", Font = "Arial", Type = WritingSystemType.Vernacular });
        var random = new Random(seed);
        List<string> problems = [];
        for (var i = 0; i < 25; i++) await Api.CreateEntry(NewEntry(random), CreateEntryOptions.AsIs);
        for (var round = 0; round < 3; round++)
        {
            for (var i = 0; i < 4; i++) await Edit(random);
            var all = await Api.GetEntries(new QueryOptions(Count: QueryOptions.QueryAll)).ToArrayAsync();
            for (var i = 0; i < 10; i++) await Compare(random, all, problems);
        }
        problems.Should().BeEmpty();
    }

    private async Task Compare(Random random, Entry[] all, List<string> problems)
    {
        var query = random.Next(6) == 0 ? "" : Part(random);
        var fields = new[] { ExtraSearchFields.None, ExtraSearchFields.Definition, ExtraSearchFields.Examples, ExtraSearchFields.Notes, ExtraSearchFields.Definition | ExtraSearchFields.Notes, ExtraSearchFields.All, ExtraSearchFields.AllOnly }[random.Next(7)];
        var diacritics = random.Next(3) == 0;
        var (filter, matches) = random.Next(2) == 0 ? (null, _ => true) : Filter(random, diacritics);
        var what = $"“{query}” {fields} diacritics {diacritics} filter {filter}";
        var gridify = filter is null ? null : new EntryFilter { GridifyFilter = filter };
        var field = query == "" ? SortField.Headword : SortField.SearchRelevance;
        try
        {
            var options = new QueryOptions(new SortOptions(field, "en"), null, QueryOptions.QueryAll, 0, gridify, diacritics) { SearchFields = fields };
            var found = await Api.SearchEntries(query, options).ToArrayAsync();
            var expected = all.Where(e => Search([e], e.Senses, query, fields, diacritics) && matches(e)).ToArray();
            if (!found.Select(e => e.Id).ToHashSet().SetEquals(expected.Select(e => e.Id)))
                problems.Add($"WORDS {what}: extra {Show(found.ExceptBy(expected.Select(e => e.Id), e => e.Id))} missing {Show(expected.ExceptBy(found.Select(e => e.Id), e => e.Id))}");
            var count = await Api.CountEntries(query, options);
            if (count != found.Length) problems.Add($"COUNT {what}: {count}, not {found.Length}");
            List<Guid> paged = [];
            for (var offset = 0; offset < found.Length; offset += 3)
                paged.AddRange(await Api.SearchEntries(query, options with { Offset = offset, Count = 3 }).Select(e => e.Id).ToArrayAsync());
            if (!paged.SequenceEqual(found.Select(e => e.Id))) problems.Add($"PAGES {what}");
            if (found.Length > 0)
            {
                var at = random.Next(found.Length);
                var index = await Api.GetEntryIndex(found[at].Id, query, new IndexQueryOptions(new SortOptions(field, "en"), null, gridify, diacritics) { SearchFields = fields });
                if (index != at) problems.Add($"INDEX {what}: {index}, not {at}");
            }

            var rowOptions = new GlossRowOptions("en", Filter: gridify, MatchDiacritics: diacritics) { HeadwordWritingSystem = "en", SearchFields = fields };
            var rows = await Api.GetGlossRows(query, rowOptions).Select(r => (r.Entry.Id, r.SenseId)).ToArrayAsync();
            var expectedRows = all.SelectMany(e => e.Senses.DefaultIfEmpty(), (e, s) => (e, s))
                .Where(r => Search([r.e], r.s is null ? [] : [r.s], query, fields, diacritics) && matches(r.e.Copy().With(r.s))).Select(r => (r.e.Id, r.s?.Id)).ToArray();
            if (!rows.ToHashSet().SetEquals(expectedRows)) problems.Add($"ROWS {what}: extra {rows.Except(expectedRows).Count()} missing {expectedRows.Except(rows).Count()}");
        }
        catch (Exception e)
        {
            problems.Add($"THROWS {what}: {e.GetType().Name} {e.Message}");
        }
    }

    private static string Show(IEnumerable<Entry> entries) =>
        string.Join(" / ", entries.Take(2).Select(e => $"{e.Headword()} [{string.Join(", ", e.Senses.Select(s => string.Join("+", s.Gloss.Values.Values)))}] note {string.Join("+", e.Note.Select(n => n.Value.GetPlainText()))}"));

    private static bool Search(Entry[] entry, IEnumerable<Sense> senses, string query, ExtraSearchFields fields, bool diacritics)
    {
        if (query == "") return true;
        query = query.Normalize(NormalizationForm.FormD);
        bool Has(string? text) => !string.IsNullOrEmpty(text) && text.ContainsDiacriticMatch(query, diacritics);
        bool HasRich(RichMultiString? texts) => texts is not null && texts.Any(t => Has(t.Value.GetPlainText()));
        var core = Has(entry[0].LexemeForm["en"]) || Has(entry[0].LexemeForm["fr"]) || Has(entry[0].CitationForm["en"]) || Has(entry[0].CitationForm["fr"])
            || senses.Any(s => s.Gloss.Values.Values.Any(Has));
        if (!SearchQuery.SupportsExtraFields(query)) return core && (fields & ExtraSearchFields.ExcludeCoreMatches) == 0;
        var extra = (fields.HasFlag(ExtraSearchFields.Definition) && senses.Any(s => HasRich(s.Definition)))
            || (fields.HasFlag(ExtraSearchFields.Examples) && senses.SelectMany(s => s.ExampleSentences).Any(e => HasRich(e.Sentence) || e.Translations.Any(t => HasRich(t.Text))))
            || (fields.HasFlag(ExtraSearchFields.Notes) && HasRich(entry[0].Note));
        return fields.HasFlag(ExtraSearchFields.ExcludeCoreMatches) ? extra && !core : core || extra;
    }

    private static (string, Func<Entry, bool>) Filter(Random random, bool diacritics)
    {
        var one = OneFilter(random, diacritics);
        if (random.Next(3) > 0) return one;
        var two = OneFilter(random, diacritics);
        return ($"{one.Item1}, {two.Item1}", e => one.Item2(e) && two.Item2(e));
    }

    private static (string, Func<Entry, bool>) OneFilter(Random random, bool diacritics)
    {
        (string, Func<Entry, IEnumerable<IEnumerable<RichMultiString>>>)[] fields =
        [
            ("Note", e => [[e.Note]]),
            ("Senses.Definition", e => e.Senses.Select(s => (IEnumerable<RichMultiString>)[s.Definition])),
            ("Senses.ExampleSentences.Sentence", e => e.Senses.SelectMany(s => s.ExampleSentences).Select(x => (IEnumerable<RichMultiString>)[x.Sentence])),
            ("Senses.ExampleSentences.Translations.Text", e => e.Senses.SelectMany(s => s.ExampleSentences).Select(x => x.Translations.Select(t => t.Text))),
        ];
        var (path, texts) = fields[random.Next(fields.Length)];
        var languages = random.Next(3) switch { 0 => Languages, 1 => ["en"], _ => (string[])["fr"] };
        IEnumerable<string[]> Values(Entry e) => texts(e).Select(o => o.SelectMany(m => languages.Select(l => m.TryGetValue(l, out var t) ? t.GetPlainText() : "")).Where(t => t != "").ToArray());
        var value = (random.Next(2) == 0 ? Texts[random.Next(Texts.Length)] : Part(random)).Normalize(NormalizationForm.FormD);
        var escaped = string.Concat(value.Select(c => "(),|\\#*^$!=<>/".Contains(c) ? "\\" + c : c.ToString()));
        var several = $"{path}[{string.Join(' ', languages)}]";
        var ignore = diacritics ? "i" : "di";
        switch (random.Next(5))
        {
            case 0: return ($"{several}=", e => Values(e).Any(o => o.Length == 0));
            case 1: return ($"{several}!=", e => Values(e).Any(o => o.Length > 0));
            case 2: return ($"{several}#{ignore}*{escaped}", e => Values(e).Any(o => o.Any(t => TextFilter.Matches(t, value, TextComparison.Contains, StringExtensions.DiacriticMatchOptions(diacritics)))));
            case 3: return ($"{several}#{ignore}^{escaped}", e => Values(e).Any(o => o.Any(t => TextFilter.Matches(t, value, TextComparison.StartsWith, StringExtensions.DiacriticMatchOptions(diacritics)))));
            default: return ($"{several}#={escaped}", e => Values(e).Any(o => o.Contains(value)));
        }
    }

    private async Task Edit(Random random)
    {
        var all = await Api.GetEntries(new QueryOptions(Count: QueryOptions.QueryAll)).ToArrayAsync();
        var entry = all[random.Next(all.Length)];
        var after = entry.Copy();
        var sense = after.Senses.Count > 0 ? after.Senses[random.Next(after.Senses.Count)] : null;
        switch (random.Next(9))
        {
            case 0: await Api.CreateEntry(NewEntry(random), CreateEntryOptions.AsIs); return;
            case 1: await Api.DeleteEntry(entry.Id); return;
            case 2: after.Note = Rich(random); break;
            case 3: after.LexemeForm = Plain(random); after.CitationForm = random.Next(2) == 0 ? new() : Plain(random); break;
            case 4 when sense is not null: sense.Definition = Rich(random); break;
            case 5 when sense is not null: sense.Gloss = Plain(random); break;
            case 6 when sense is { ExampleSentences.Count: > 0 }: sense.ExampleSentences[0].Sentence = Rich(random); break;
            case 7 when sense is not null: after.Senses.Remove(sense); break;
            default: after.Senses.Add(NewSense(random, entry.Id)); break;
        }
        await Api.UpdateEntry(entry, after);
    }

    private static Entry NewEntry(Random random)
    {
        var id = Guid.NewGuid();
        return new Entry { Id = id, LexemeForm = Plain(random), CitationForm = random.Next(3) == 0 ? Plain(random) : new(), Note = Rich(random), Senses = [.. Enumerable.Range(0, random.Next(3)).Select(_ => NewSense(random, id))] };
    }

    private static Sense NewSense(Random random, Guid entryId) => new()
    {
        Id = Guid.NewGuid(), EntryId = entryId, Gloss = Plain(random), Definition = Rich(random),
        ExampleSentences = [.. Enumerable.Range(0, random.Next(3)).Select(_ => new ExampleSentence
        {
            Id = Guid.NewGuid(), Sentence = Rich(random),
            Translations = [.. Enumerable.Range(0, random.Next(3)).Select(_ => new Translation { Id = Guid.NewGuid(), Text = Rich(random) })]
        })]
    };

    private static MultiString Plain(Random random)
    {
        var text = new MultiString();
        foreach (var ws in Languages) if (random.Next(3) > 0) text[ws] = Texts[random.Next(Texts.Length)];
        return text;
    }

    private static RichMultiString Rich(Random random)
    {
        var text = new RichMultiString();
        foreach (var ws in Languages)
        {
            if (random.Next(2) == 0) continue;
            var value = Texts[random.Next(Texts.Length)];
            var cut = random.Next(1, value.Length);
            text[ws] = value.Length < 3 || char.IsLowSurrogate(value[cut]) || random.Next(2) == 0
                ? new RichString(value, ws)
                : new RichString([new RichSpan { Text = value[..cut], Ws = ws }, new RichSpan { Text = value[cut..], Ws = ws, Bold = RichTextToggle.On }]);
        }
        return text;
    }

    private static string Part(Random random)
    {
        var text = Texts[random.Next(Texts.Length)];
        var start = random.Next(text.Length);
        var part = text.Substring(start, random.Next(1, Math.Min(7, text.Length - start) + 1));
        if (char.IsLowSurrogate(part[0])) part = part[1..];
        if (part.Length > 0 && char.IsHighSurrogate(part[^1])) part = part[..^1];
        return part.Trim() is { Length: > 0 } trimmed ? trimmed : "house";
    }
}

file static class EntryExtensions
{
    public static Entry With(this Entry entry, Sense? sense)
    {
        entry.Senses = sense is null ? [] : [.. entry.Senses.Where(s => s.Id == sense.Id)];
        return entry;
    }
}
