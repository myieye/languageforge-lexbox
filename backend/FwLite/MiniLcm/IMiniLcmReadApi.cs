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
    /// <summary>
    /// The entries that changed by themselves with the last change of this one, or with its deletion: homographs that got another number.
    /// Empty where the project doesn't know.
    /// </summary>
    Task<Guid[]> GetEntriesChangedWith(Guid entryId) => Task.FromResult<Guid[]>([]);
    /// <summary>
    /// A page of all entries, sorted by id, for comparing every word with every other.
    /// </summary>
    Task<EntryOutline[]> GetEntryOutlines(int offset, int count);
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

    Task<ReadFileResponse> GetFileStream(MediaUri mediaUri, bool downloadIfMissing = true)
    {
        return Task.FromResult(new ReadFileResponse(ReadFileResult.NotSupported));
    }
    /// <summary>
    /// The reversal entries of one index, or of every index. A subentry comes after its parent, and the
    /// subentries of one parent come in their stored order. Top-level entries have no stored order.
    /// Leaves out a FieldWorks index that can't be read, for example because its writing system isn't valid.
    /// </summary>
    IAsyncEnumerable<ReversalEntry> GetReversalEntries(WritingSystemId? writingSystem = null);
    Task<ReversalEntry?> GetReversalEntry(Guid id);
    /// <summary>
    /// The reversal entries that lead to the sense, from every index, each once and in no particular order.
    /// Empty if there is no such sense.
    /// </summary>
    IAsyncEnumerable<ReversalEntry> GetReversalEntriesForSense(Guid senseId);
    /// <summary>
    /// The reversal indexes that have entries, ordered by writing system code. Leaves out a FieldWorks index that can't be read.
    /// </summary>
    Task<ReversalIndex[]> GetReversalIndexes();
    /// <summary>
    /// The ids of an index's top-level entries, in the order of a list. With a query only those whose text, or the
    /// text of one of their subentries, contains it, best match first. Get the content with <see cref="GetReversalIndexRows"/>.
    /// </summary>
    Task<Guid[]> FindReversalEntries(WritingSystemId writingSystem, string? query = null, bool matchDiacritics = false);
    /// <summary>
    /// What to show for these entries of an index, with their subentries and words, in the order of the ids. Unknown ids are skipped.
    /// </summary>
    Task<ReversalIndexRow[]> GetReversalIndexRows(WritingSystemId writingSystem, IReadOnlyCollection<Guid> ids);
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
        return new(Order, Exemplar?.Normalized(form), Filter?.Normalized(form), MatchDiacritics);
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
    public bool HasFilter => Filter is { GridifyFilter.Length: > 0 } || Exemplar is { Value.Length: > 0 };
    public virtual FilterQueryOptions Normalized(NormalizationForm form)
    {
        return new(Exemplar?.Normalized(form), Filter?.Normalized(form), MatchDiacritics);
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
        return new(Order, Exemplar?.Normalized(form), Count, Offset, Filter?.Normalized(form), MatchDiacritics);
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

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum SortField
{
    Headword, //citation form -> lexeme form
    SearchRelevance
}
