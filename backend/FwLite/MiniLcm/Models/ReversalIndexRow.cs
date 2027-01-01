namespace MiniLcm.Models;

/// <summary>A reversal index that has entries, identified by its writing system.</summary>
public record ReversalIndex(WritingSystemId WritingSystem, int EntryCount);

/// <summary>
/// A reversal entry as a list shows it. Only for reading and never stored, so it doesn't depend on how reversal entries are stored.
/// </summary>
public record ReversalIndexRow
{
    public required Guid Id { get; init; }
    /// <summary>What the entry is searched, sorted and shown by. Null if it has no text at all.</summary>
    public string? Text { get; init; }
    /// <summary>Another writing system than that of the index, if the entry has text only there.</summary>
    public WritingSystemId? TextWritingSystem { get; init; }
    /// <summary>One for each linked sense, in stored order.</summary>
    public ReversalWord[] Words { get; init; } = [];
    public ReversalIndexRow[] Subentries { get; init; } = [];
}

/// <summary>A sense that a reversal entry leads to, with what is needed to show its entry's headword.</summary>
public record ReversalWord
{
    public required Guid EntryId { get; init; }
    public required Guid SenseId { get; init; }
    public MultiString LexemeForm { get; init; } = [];
    public MultiString CitationForm { get; init; } = [];
    public MorphTypeKind MorphType { get; init; }
    public int HomographNumber { get; init; }
    public MultiString Gloss { get; init; } = [];
    public RichMultiString Definition { get; init; } = [];
}
