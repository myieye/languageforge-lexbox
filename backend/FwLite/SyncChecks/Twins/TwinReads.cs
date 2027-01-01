using MiniLcm.Filtering;
using MiniLcm.Models;
using static SyncChecks.Twins.TwinObjects;

namespace SyncChecks.Twins;

/// <summary>
/// Steps that only read: <c>find ab</c> and <c>list</c>, with <c>, where</c> a filter, <c>, accents</c>, <c>, everywhere</c>, <c>, by relevance</c>,
/// <c>, sorted in ar</c>, <c>, backwards</c>, <c>, from 1 take 2</c>, or <c>, count</c> and <c>, index of e4</c> instead of the entries.
/// </summary>
public static class TwinReads
{
    public static readonly IReadOnlyDictionary<string, string> Filters = new Dictionary<string, string>
    {
        ["no-sense"] = "Senses=null",
        ["a-sense"] = "Senses!=null",
        ["no-example"] = "Senses.ExampleSentences=null",
        ["no-pos"] = "Senses.PartOfSpeechId=",
        ["no-domain"] = "Senses.SemanticDomains=null",
        ["domain-1"] = "Senses.SemanticDomains.Code^1",
        ["no-gloss"] = "Senses.Gloss[en]=",
        ["gloss-is-a"] = "Senses.Gloss[en]=a",
        ["gloss-has-b"] = "Senses.Gloss[en]=*b",
        ["gloss-starts-with-A"] = "Senses.Gloss[en]#i^A",
        ["no-definition"] = "Senses.Definition[en]=",
        ["definition-has-b"] = "Senses.Definition[en]=*b",
        ["lexeme-has-b"] = "LexemeForm[seh]=*b",
        ["lexeme-is-ab"] = "LexemeForm[seh]=ab",
        ["no-lexeme"] = "LexemeForm[seh]=",
        ["lexeme-ends-with-b"] = "LexemeForm[seh]$b",
        ["no-citation"] = "CitationForm[seh]=",
        ["note-has-a"] = "Note[en pt]#di*a",
        ["no-note"] = "Note[en]=",
        ["root"] = "MorphType=Root",
        ["no-type"] = "ComplexFormTypes=null",
        ["unpublished"] = "PublishIn=null",
        ["no-sentence"] = "Senses.ExampleSentences.Sentence[seh]=",
        ["sentence-has-b"] = "Senses.ExampleSentences.Sentence[seh]=*b",
        ["no-translation"] = "Senses.ExampleSentences.Translations=null",
        ["translation-is-empty"] = "Senses.ExampleSentences.Translations.Text[en]=",
        ["translation-has-a"] = "Senses.ExampleSentences.Translations.Text[en]=*a",
    };

    /// <summary>Every field, with the operators that the app uses. Those of Gridify itself can't give the same on both sides, see <see cref="TextFilter"/>.</summary>
    public static string RandomFilter(Random random)
    {
        var part = random.Next(6) switch
        {
            0 or 1 => Pick(WithoutText),
            2 => $"{Pick([.. TextFields, .. CustomFields])}{Pick("=", "!=")}",
            3 => $"{Pick(CustomFields)}#di*{Pick(Words)}",
            4 => $"{Pick(TextFields)}!={Pick(Words)}",
            _ => $"{Pick(TextFields)}#{Pick("", "i", "d", "di")}{Pick("*", "^", "$", "=")}{Pick(Words)}",
        };
        return random.Next(3) > 0 ? part : $"{part}{Pick("|", ";")}{Pick(WithoutText)}";

        string Pick(params string[] choices) => choices[random.Next(choices.Length)];
    }

    private static readonly string[] Words = ["a", "b", "ab", "Ab", "A"];
    private static readonly string[] TextFields =
    [
        .. from field in new[] { "LexemeForm", "CitationForm", "Senses.ExampleSentences.Sentence", "Senses.ExampleSentences.ExistingSentence" } from ws in new[] { "seh", "ar" } select $"{field}[{ws}]",
        .. from field in new[] { "LiteralMeaning", "Note", "Senses.Gloss", "Senses.Definition", "Senses.ExampleSentences.SentenceTranslation", "Senses.ExampleSentences.Translations.Text" } from ws in new[] { "en", "pt" } select $"{field}[{ws}]",
    ];
    private static readonly string[] CustomFields =
    [
        .. from field in new[] { (CustomFieldFilter.EntryPath, CustomFieldClass.Entry), (CustomFieldFilter.SensePath, CustomFieldClass.Sense), (CustomFieldFilter.ExamplePath, CustomFieldClass.ExampleSentence) }
        from name in new[] { "single", "plain" } select $"{field.Item1}[{TwinProjects.CustomField(field.Item2, name).Id}]",
    ];
    private static readonly string[] WithoutText =
    [
        .. from field in new[] { "Senses", "Senses.ExampleSentences", "Senses.ExampleSentences.Translations", "Senses.SemanticDomains", "Senses.Pictures", "ComplexFormTypes", "PublishIn" }
        from compare in new[] { "=null", "!=null" }
        select field + compare,
        .. from text in new[] { "Senses.SemanticDomains.Code^1", "Senses.SemanticDomains.Code=2", "Senses.PartOfSpeechId=", "Senses.PartOfSpeechId!=", "MorphType=Root", "MorphType!=Stem" } select text,
        $"Senses.PartOfSpeechId={Id("p1")}", $"Senses.PartOfSpeechId!={Id("p1")}", $"Senses.SemanticDomains.Id={Id("d1")}", $"PublishIn.Id={Id("b1")}", $"PublishIn.Id!={Id("b1")}",
    ];

    public static bool IsRead(string step) => TwinStep.Parse(step) is ["find" or "list" or "letters" or "glosses", ..];

    public static async Task<string> Read(IMiniLcmApi api, TwinStep step)
    {
        var query = step is ["find", var text] ? TwinTexts.Text(text) : null;
        string Extra(string start) => step.Extras.FirstOrDefault(e => e.StartsWith(start))?[start.Length..] ?? "";
        var order = new SortOptions(step.Has("by relevance") ? SortField.SearchRelevance : SortField.Headword, Extra("sorted in ") is { Length: > 0 } ws ? ws : SortOptions.DefaultWritingSystem, !step.Has("backwards"));
        var filter = Extra("where ") is { Length: > 0 } name ? new EntryFilter { GridifyFilter = Filters.GetValueOrDefault(name, name) } : null;
        var fields = step.Has("everywhere") ? ExtraSearchFields.Definition | ExtraSearchFields.Examples | ExtraSearchFields.Notes : ExtraSearchFields.None;
        if (step.Has("count")) return $"{await api.CountEntries(query, new FilterQueryOptions(null, filter, step.Has("accents")) { SearchFields = fields })}";
        if (Extra("index of ") is { Length: > 0 } entry) return $"{await api.GetEntryIndex(Id(entry), query, new IndexQueryOptions(order, null, filter, step.Has("accents")) { SearchFields = fields })}";
        if (step is ["letters", ..]) return string.Join(" ", (await api.GetEntryLetters(null, new IndexQueryOptions(order, null, filter))).Select(l => $"{l.Letter}{l.Index}"));
        if (step is ["glosses", var analysis, ..])
        {
            var words = step is [_, _, var searched] ? TwinTexts.Text(searched) : null;
            var rows = new GlossRowOptions(analysis, 100, 0, filter, step.Has("accents"));
            var shown = new List<string>();
            await foreach (var row in api.GetGlossRows(words, rows)) shown.Add($"{Name(row.Entry.Id)}{(row.SenseId is { } sense ? $"/{Name(sense)}" : "")}");
            return $"{string.Join(" ", shown)} {await api.CountGlossRows(words, rows)} {string.Join(" ", (await api.GetGlossLetters(words, rows)).Select(l => $"{l.Letter}{l.Index}"))}";
        }
        int[] page = Extra("from ") is { Length: > 0 } from ? [.. from.Split(" take ").Select(int.Parse)] : [0, 100];
        var options = new QueryOptions(order, null, page[1], page[0], filter, step.Has("accents")) { SearchFields = fields };
        var names = new List<string>();
        await foreach (var found in query is null ? api.GetEntries(options) : api.SearchEntries(query, options)) names.Add(Name(found.Id) ?? "?");
        return string.Join(" ", names);
    }
}
