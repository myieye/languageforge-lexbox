using System.Linq.Expressions;
using System.Text;
using System.Text.Json.Serialization;
using MiniLcm.Filtering;
using MiniLcm.Media;
using MiniLcm.Models;

namespace MiniLcm;

public partial interface IMiniLcmReadApi
{
    Task<WritingSystems> GetWritingSystems();
    Task<WritingSystem?> GetWritingSystem(WritingSystemId id, WritingSystemType type);
    IAsyncEnumerable<PartOfSpeech> GetPartsOfSpeech();
    IAsyncEnumerable<Publication> GetPublications();
    IAsyncEnumerable<SemanticDomain> GetSemanticDomains();
    IAsyncEnumerable<ComplexFormType> GetComplexFormTypes();
    IAsyncEnumerable<VariantType> GetVariantTypes();
    IAsyncEnumerable<MorphType> GetMorphTypes();
    Task<ComplexFormType?> GetComplexFormType(Guid id);
    Task<VariantType?> GetVariantType(Guid id);
    Task<MorphType?> GetMorphType(Guid id);
    Task<MorphType?> GetMorphType(MorphTypeKind kind);
    /// <summary>
    /// How many entries there are of each morph type, over the whole project. Kinds no entry uses are left out.
    /// </summary>
    Task<Dictionary<MorphTypeKind, int>> CountEntriesByMorphType();
    Task<int> CountEntries(string? query = null, FilterQueryOptions? options = null);
    IAsyncEnumerable<Entry> GetEntries(QueryOptions? options = null);
    IAsyncEnumerable<Entry> SearchEntries(string query, QueryOptions? options = null);
    Task<Entry?> GetEntry(Guid id);
    /// <summary>
    /// The entries with the given ids, in no particular order. Ids with no entry are skipped.
    /// </summary>
    Task<Entry[]> GetEntriesByIds(IReadOnlyCollection<Guid> ids);
    // a sense is an entity in its own right as it can be moved between entries
    Task<Sense?> GetSense(Guid id);
    Task<Sense?> GetSense(Guid entryId, Guid id);
    Task<PartOfSpeech?> GetPartOfSpeech(Guid id);
    Task<Publication?> GetPublication(Guid id);
    Task<SemanticDomain?> GetSemanticDomain(Guid id);
    Task<ExampleSentence?> GetExampleSentence(Guid entryId, Guid senseId, Guid id);
    Task<Picture?> GetPicture(Guid entryId, Guid senseId, Guid id);
    /// <summary>
    /// Get the index of an entry within the sorted/filtered entry list.
    /// Returns -1 if the entry is not found.
    /// </summary>
    Task<int> GetEntryIndex(Guid entryId, string? query = null, IndexQueryOptions? options = null);
    /// <summary>
    /// The letters the headwords in the sorted/filtered entry list start with, in list order.
    /// Empty unless the list is sorted by <see cref="SortField.Headword"/>, as no other order groups words by letter.
    /// </summary>
    Task<EntryLetter[]> GetEntryLetters(string? query = null, IndexQueryOptions? options = null);

    Task<ReadFileResponse> GetFileStream(MediaUri mediaUri, bool downloadIfMissing = true)
    {
        return Task.FromResult(new ReadFileResponse(ReadFileResult.NotSupported));
    }
    /// <summary>
    /// Streams the reversal entries of one index, or of every index. A subentry comes after its parent, and the
    /// subentries of one parent come in their stored order. Top-level entries have no stored order.
    /// </summary>
    IAsyncEnumerable<ReversalEntry> GetReversalEntries(WritingSystemId? writingSystem = null)
    {
        throw new NotSupportedException("Reversal entries are only supported by FieldWorks projects");
    }
    Task<ReversalEntry?> GetReversalEntry(Guid id)
    {
        throw new NotSupportedException("Reversal entries are only supported by FieldWorks projects");
    }
    /// <summary>
    /// The reversal entries that lead to the sense, from every index, each once and in no particular order.
    /// Empty if there is no such sense.
    /// </summary>
    IAsyncEnumerable<ReversalEntry> GetReversalEntriesForSense(Guid senseId)
    {
        throw new NotSupportedException("Reversal entries are only supported by FieldWorks projects");
    }
    /// <summary>
    /// The lexeme form first, then the alternate forms in their FieldWorks order, which has meaning.
    /// Empty if there is no such entry.
    /// </summary>
    IAsyncEnumerable<Allomorph> GetAllomorphs(Guid entryId)
    {
        throw new NotSupportedException("Allomorphs are only supported by FieldWorks projects");
    }
    Task<Allomorph?> GetAllomorph(Guid id)
    {
        throw new NotSupportedException("Allomorphs are only supported by FieldWorks projects");
    }
    IAsyncEnumerable<CustomView> GetCustomViews()
    {
        throw new NotSupportedException("Custom views are only supported by CRDT projects");
    }
    Task<CustomView?> GetCustomView(Guid id)
    {
        throw new NotSupportedException("Custom views are only supported by CRDT projects");
    }
    IAsyncEnumerable<Plugin> GetPlugins()
    {
        throw new NotSupportedException("Plugins are only supported by CRDT projects");
    }
    Task<Plugin?> GetPlugin(Guid id)
    {
        throw new NotSupportedException("Plugins are only supported by CRDT projects");
    }
    IAsyncEnumerable<CommentThread> GetCommentThreads(SubjectType subjectType, Guid subjectId, bool includeComments = false)
    {
        throw new NotSupportedException("Comments are only supported by CRDT projects");
    }
    Task<CommentThread?> GetCommentThread(Guid id)
    {
        throw new NotSupportedException("Comments are only supported by CRDT projects");
    }
    IAsyncEnumerable<UserComment> GetUserComments(Guid threadId)
    {
        throw new NotSupportedException("Comments are only supported by CRDT projects");
    }
    Task<UserComment?> GetUserComment(Guid id)
    {
        throw new NotSupportedException("Comments are only supported by CRDT projects");
    }
    IAsyncEnumerable<UserComment> GetUnreadComments(Guid? threadId = null)
    {
        throw new NotSupportedException("Comments are only supported by CRDT projects");
    }
    IAsyncEnumerable<UserComment> GetUnreadCommentsForSubject(SubjectType subjectType, Guid subjectId)
    {
        throw new NotSupportedException("Comments are only supported by CRDT projects");
    }
    Task<int> CountUnreadComments(Guid? threadId = null)
    {
        throw new NotSupportedException("Comments are only supported by CRDT projects");
    }
}

/// <param name="Letter">
/// As one of its words has it, so in either case. Can be several characters ("ng").
/// Empty for the words that come before the first letter: no headword, digits, punctuation.
/// </param>
/// <param name="Index">Where its first word is in the list.</param>
public record EntryLetter(string Letter, int Index);

public record IndexQueryOptions(
    SortOptions? Order = null,
    ExemplarOptions? Exemplar = null,
    EntryFilter? Filter = null,
    bool MatchDiacritics = false) : FilterQueryOptions(Exemplar, Filter, MatchDiacritics)
{
    public static new IndexQueryOptions Default { get; } = new();
    public SortOptions Order { get; init; } = Order ?? SortOptions.Default;

    public override IndexQueryOptions Normalized(NormalizationForm form)
    {
        return new(Order, Exemplar?.Normalized(form), Filter?.Normalized(form), MatchDiacritics) { SearchFields = SearchFields, CountLimit = CountLimit };
    }
}

/// <param name="MatchDiacritics">
/// When false, diacritics are ignored ("a" finds "á" and "á" finds "a").
/// </param>
public record FilterQueryOptions(
    ExemplarOptions? Exemplar = null,
    EntryFilter? Filter = null,
    bool MatchDiacritics = false)
{
    public static FilterQueryOptions Default { get; } = new();
    /// <summary>
    /// Fields searched in addition to the core ones (headword, lexeme form, citation form, gloss).
    /// Only applied to queries where <see cref="SearchQuery.SupportsExtraFields"/> is true.
    /// </summary>
    public ExtraSearchFields SearchFields { get; init; } = ExtraSearchFields.None;
    /// <summary>CountEntries stops counting at this number (a capped count, e.g. to show "100+")</summary>
    public int? CountLimit { get; init => field = value is < 0 ? throw new ArgumentOutOfRangeException(nameof(CountLimit), value, "must not be negative") : value; }
    public bool HasFilter => Filter is { GridifyFilter.Length: > 0 } || Exemplar is { Value.Length: > 0 };
    public virtual FilterQueryOptions Normalized(NormalizationForm form)
    {
        return new(Exemplar?.Normalized(form), Filter?.Normalized(form), MatchDiacritics) { SearchFields = SearchFields, CountLimit = CountLimit };
    }
}

public record QueryOptions(
    SortOptions? Order = null,
    ExemplarOptions? Exemplar = null,
    int Count = QueryOptions.DefaultCount,
    int Offset = 0,
    EntryFilter? Filter = null,
    bool MatchDiacritics = false) : FilterQueryOptions(Exemplar, Filter, MatchDiacritics)
{
    public static new QueryOptions Default { get; } = new();
    public const int QueryAll = -1;
    public const int DefaultCount = 1000;
    public SortOptions Order { get; init; } = Order ?? SortOptions.Default;

    public override QueryOptions Normalized(NormalizationForm form)
    {
        return new(Order, Exemplar?.Normalized(form), Count, Offset, Filter?.Normalized(form), MatchDiacritics) { SearchFields = SearchFields, CountLimit = CountLimit };
    }

    public IEnumerable<T> ApplyPaging<T>(IEnumerable<T> enumerable)
    {
        if (Offset > 0)
            enumerable = enumerable.Skip(Offset);
        if (Count == QueryAll) return enumerable;
        return enumerable.Take(Count);
    }

    public IQueryable<T> ApplyPaging<T>(IQueryable<T> queryable)
    {
        if (Offset > 0)
            queryable = queryable.Skip(Offset);
        if (Count == QueryAll) return queryable;
        return queryable.Take(Count);
    }

    public IOrderedEnumerable<T> ApplyOrder<T, TKey>(IEnumerable<T> enumerable, Func<T, TKey> orderFunc)
    {
        return Order.ApplyOrder(enumerable, orderFunc);
    }

    public IOrderedQueryable<T> ApplyOrder<T, TKey>(IQueryable<T> enumerable, Expression<Func<T, TKey>> orderFunc)
    {
        return Order.ApplyOrder(enumerable, orderFunc);
    }
}

public record SortOptions(SortField Field, WritingSystemId WritingSystem = default, bool Ascending = true)
{
    public const string DefaultWritingSystem = "default";
    public static SortOptions Default { get; } = new(SortField.Headword, DefaultWritingSystem);

    public IOrderedEnumerable<T> ApplyOrder<T, TKey>(IEnumerable<T> enumerable, Func<T, TKey> orderFunc)
    {
        return Ascending ? enumerable.OrderBy(orderFunc) : enumerable.OrderByDescending(orderFunc);
    }

    public IOrderedQueryable<T> ApplyOrder<T, TKey>(IQueryable<T> enumerable, Expression<Func<T, TKey>> orderFunc)
    {
        return Ascending ? enumerable.OrderBy(orderFunc) : enumerable.OrderByDescending(orderFunc);
    }
}

public record ExemplarOptions(string Value, WritingSystemId WritingSystem)
{
    public ExemplarOptions Normalized(NormalizationForm form)
    {
        return new(Value.Normalize(form), WritingSystem);
    }
}

[Flags]
public enum ExtraSearchFields
{
    None = 0,
    Definition = 1,
    /// <summary>Example sentences and their translations</summary>
    Examples = 2,
    All = Definition | Examples,
    /// <summary>
    /// Leave out entries that match a core field, so the result is exactly what the extra fields add
    /// to the core search. Lets a client show them as a second section below the core results.
    /// </summary>
    ExcludeCoreMatches = 4,
    AllOnly = All | ExcludeCoreMatches,
}

public static class SearchQuery
{
    public const int MinExtraFieldsQueryLength = 3;

    /// <summary>
    /// Extra fields hold sentences, where a 1 or 2 letter query matches nearly everything and can't use an index.
    /// Combining marks don't count (the FTS trigram tokenizer drops them).
    /// </summary>
    public static bool SupportsExtraFields(string? query)
    {
        if (string.IsNullOrEmpty(query)) return false;
        var count = 0;
        foreach (var rune in query.Normalize(NormalizationForm.FormC).EnumerateRunes())
        {
            if (Rune.GetUnicodeCategory(rune) == System.Globalization.UnicodeCategory.NonSpacingMark) continue;
            if (++count >= MinExtraFieldsQueryLength) return true;
        }
        return false;
    }
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum SortField
{
    Headword, //citation form -> lexeme form
    SearchRelevance
}
