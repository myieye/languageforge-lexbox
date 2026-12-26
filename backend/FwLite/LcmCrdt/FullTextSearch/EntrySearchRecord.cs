using LinqToDB.Mapping;

namespace LcmCrdt.FullTextSearch;

public record EntrySearchRecord
{
    public Guid Id { get; init; }
    public required string Headword { get; init; }
    public required string CitationForm { get; init; }
    public required string LexemeForm { get; init; }
    public required string Gloss { get; init; }
    public required string Definition { get; init; }
    // example sentences and their translations, values separated by EntrySearchService.ValueSeparator
    public string Example { get; init; } = "";
    public string Translation { get; init; } = "";
    // folded copies of the values above that the tokenizer can't match the way the search compares text (see SearchTextFolding)
    public string FoldedCore { get; init; } = "";
    public string FoldedExtra { get; init; } = "";
}
