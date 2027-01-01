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

    public static bool IsRead(string step) => TwinStep.Parse(step) is ["find" or "list", ..];

    public static async Task<string> Read(IMiniLcmApi api, TwinStep step)
    {
        var query = step is ["find", var text] ? TwinTexts.Text(text) : null;
        string Extra(string start) => step.Extras.FirstOrDefault(e => e.StartsWith(start))?[start.Length..] ?? "";
        var order = new SortOptions(step.Has("by relevance") ? SortField.SearchRelevance : SortField.Headword, Extra("sorted in ") is { Length: > 0 } ws ? ws : SortOptions.DefaultWritingSystem, !step.Has("backwards"));
        var filter = Extra("where ") is { Length: > 0 } name ? new EntryFilter { GridifyFilter = Filters[name] } : null;
        var fields = step.Has("everywhere") ? ExtraSearchFields.Definition | ExtraSearchFields.Examples | ExtraSearchFields.Notes : ExtraSearchFields.None;
        if (step.Has("count")) return $"{await api.CountEntries(query, new FilterQueryOptions(null, filter, step.Has("accents")) { SearchFields = fields })}";
        if (Extra("index of ") is { Length: > 0 } entry) return $"{await api.GetEntryIndex(Id(entry), query, new IndexQueryOptions(order, null, filter, step.Has("accents")) { SearchFields = fields })}";
        int[] page = Extra("from ") is { Length: > 0 } from ? [.. from.Split(" take ").Select(int.Parse)] : [0, 100];
        var options = new QueryOptions(order, null, page[1], page[0], filter, step.Has("accents")) { SearchFields = fields };
        var names = new List<string>();
        await foreach (var found in query is null ? api.GetEntries(options) : api.SearchEntries(query, options)) names.Add(Name(found.Id) ?? "?");
        return string.Join(" ", names);
    }
}
