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
    /// <summary>
    /// The letters the headwords in the sorted/filtered entry list start with, in list order.
    /// Empty unless the list is sorted by <see cref="SortField.Headword"/>, as no other order groups words by letter.
    /// </summary>
    Task<EntryLetter[]> GetEntryLetters(string? query = null, IndexQueryOptions? options = null);

    /// <summary>
    /// The entries by gloss: one row per sense, so an entry with three senses comes three times, each at its gloss's place.
    /// Senses without a gloss in the writing system, and entries without senses, come last, by headword.
    /// A filter has to match the row's own sense. So does a query, unless the entry itself matches: then all its senses are listed.
    /// </summary>
    IAsyncEnumerable<GlossRow> GetGlossRows(string? query = null, GlossRowOptions? options = null);
    Task<GlossRowCount> CountGlossRows(string? query = null, GlossRowOptions? options = null);
    /// <summary>
    /// Get the index of a sense's row within <see cref="GetGlossRows"/>, or without a sense the index of the entry's first row.
    /// Returns -1 if there is no such row.
    /// </summary>
    Task<int> GetGlossRowIndex(Guid entryId, Guid? senseId = null, string? query = null, GlossRowOptions? options = null);
    /// <summary>The letters the glosses start with. Rows without a gloss belong to none.</summary>
    Task<EntryLetter[]> GetGlossLetters(string? query = null, GlossRowOptions? options = null);
    /// <summary>
    /// The letters in the lexeme and citation forms of all entries, for each writing system that has any.
    /// </summary>
    Task<WordLetters[]> GetWordLetters();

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
    /// <summary>
    /// The lexeme form first, then the alternate forms in their FieldWorks order, which has meaning.
    /// Empty if there is no such entry.
    /// </summary>
    IAsyncEnumerable<Allomorph> GetAllomorphs(Guid entryId)
    {
        throw new NotSupportedException("Allomorphs are only supported by FieldWorks projects");
    }
    Task<NewAllomorphType> GetNewAllomorphType(Guid entryId)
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
    /// <summary>The view for people who haven't chosen one, see <see cref="ViewAssignment.ViewId"/>: it may not exist any more</summary>
    Task<string?> GetDefaultView()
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
    /// <summary>Everything said about an entry, its senses and its examples, also about those that were deleted.</summary>
    Task<EntryComments> GetEntryComments(Guid entryId)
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
    /// <summary>The unread ones of <see cref="GetEntryComments"/>.</summary>
    IAsyncEnumerable<UserComment> GetUnreadCommentsForEntry(Guid entryId)
    {
        throw new NotSupportedException("Comments are only supported by CRDT projects");
    }
    /// <summary>Without a thread, those that <see cref="GetUnreadCommentsForEntry"/> finds in some entry: not those of deleted entries.</summary>
    Task<int> CountUnreadComments(Guid? threadId = null)
    {
        throw new NotSupportedException("Comments are only supported by CRDT projects");
    }
    /// <summary>The entry, whether it is reviewed, and what to hand back when somebody marks it as they see it now.</summary>
    Task<EntryWithReview?> GetEntryWithReview(Guid id)
    {
        throw new NotSupportedException("Reviews are only supported by CRDT projects");
    }
    Task<EntryReview[]> GetEntryReviews(IReadOnlyCollection<Guid> entryIds)
    {
        throw new NotSupportedException("Reviews are only supported by CRDT projects");
    }
    /// <summary>Whether this project uses reviewing: somebody marked a word, and the mark wasn't taken away. It can be out of date.</summary>
    Task<bool> HasReviewMarks()
    {
        throw new NotSupportedException("Reviews are only supported by CRDT projects");
    }
}

/// <param name="Letter">
/// As one of its words has it, so in either case. Can be several characters ("ng").
/// Of Ethiopic the consonant, and of Chinese the sound or strokes if the list is sorted by them ("B", "3劃").
/// Empty for the words that come before the first letter: no headword, digits, punctuation.
/// </param>
/// <param name="Index">Where its first word is in the list.</param>
public record EntryLetter(string Letter, int Index);

/// <param name="SenseId">The sense in <paramref name="Entry"/> that the row stands for. Null if the entry has no senses.</param>
public record GlossRow(Entry Entry, Guid? SenseId);

/// <param name="WithGloss">How many have a gloss in the writing system. These come first, so it is also the index of the first row without one.</param>
public record GlossRowCount(int Count, int WithGloss);

/// <param name="WritingSystem">The analysis writing system whose glosses are sorted.</param>
public record GlossRowOptions(
    WritingSystemId WritingSystem = default,
    int Count = QueryOptions.DefaultCount,
    int Offset = 0,
    EntryFilter? Filter = null,
    bool MatchDiacritics = false) : FilterQueryOptions(null, Filter, MatchDiacritics)
{
    public static new GlossRowOptions Default { get; } = new();
    /// <summary>The vernacular writing system that sorts rows with the same gloss, or without one.</summary>
    public WritingSystemId HeadwordWritingSystem { get; init; }

    public override GlossRowOptions Normalized(NormalizationForm form)
    {
        return this with { Filter = Filter?.Normalized(form) };
    }
}

public record IndexQueryOptions(
    SortOptions? Order = null,
    ExemplarOptions? Exemplar = null,
    EntryFilter? Filter = null,
    bool MatchDiacritics = false,
    bool NeedsReview = false) : FilterQueryOptions(Exemplar, Filter, MatchDiacritics, NeedsReview)
{
    public static new IndexQueryOptions Default { get; } = new();
    public SortOptions Order { get; init; } = Order ?? SortOptions.Default;

    public override IndexQueryOptions Normalized(NormalizationForm form)
    {
        return new(Order, Exemplar?.Normalized(form), Filter?.Normalized(form), MatchDiacritics, NeedsReview) { SearchFields = SearchFields, CountLimit = CountLimit };
    }
}

/// <param name="MatchDiacritics">
/// When false, diacritics are ignored ("a" finds "á" and "á" finds "a").
/// </param>
/// <param name="NeedsReview">
/// Only words that nobody reviewed, or that changed since. Only supported by CRDT projects.
/// </param>
public record FilterQueryOptions(
    ExemplarOptions? Exemplar = null,
    EntryFilter? Filter = null,
    bool MatchDiacritics = false,
    bool NeedsReview = false)
{
    public static FilterQueryOptions Default { get; } = new();
    /// <summary>
    /// Fields searched in addition to the core ones (headword, lexeme form, citation form, gloss).
    /// Only applied to queries where <see cref="SearchQuery.SupportsExtraFields"/> is true.
    /// </summary>
    public ExtraSearchFields SearchFields { get; init; } = ExtraSearchFields.None;
    /// <summary>CountEntries stops counting at this number (a capped count, e.g. to show "100+")</summary>
    public int? CountLimit { get; init => field = value is < 0 ? throw new ArgumentOutOfRangeException(nameof(CountLimit), value, "must not be negative") : value; }
    public bool HasFilter => Filter is { GridifyFilter.Length: > 0 } || Exemplar is { Value.Length: > 0 } || NeedsReview;
    public virtual FilterQueryOptions Normalized(NormalizationForm form)
    {
        return new(Exemplar?.Normalized(form), Filter?.Normalized(form), MatchDiacritics, NeedsReview) { SearchFields = SearchFields, CountLimit = CountLimit };
    }
}

public record QueryOptions(
    SortOptions? Order = null,
    ExemplarOptions? Exemplar = null,
    int Count = QueryOptions.DefaultCount,
    int Offset = 0,
    EntryFilter? Filter = null,
    bool MatchDiacritics = false,
    bool NeedsReview = false) : FilterQueryOptions(Exemplar, Filter, MatchDiacritics, NeedsReview)
{
    public static new QueryOptions Default { get; } = new();
    public const int QueryAll = -1;
    public const int DefaultCount = 1000;
    public SortOptions Order { get; init; } = Order ?? SortOptions.Default;

    public override QueryOptions Normalized(NormalizationForm form)
    {
        return new(Order, Exemplar?.Normalized(form), Count, Offset, Filter?.Normalized(form), MatchDiacritics, NeedsReview) { SearchFields = SearchFields, CountLimit = CountLimit };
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
    /// <summary>
    /// Leave out entries that match a core field, so the result is exactly what the extra fields add
    /// to the core search. Lets a client show them as a second section below the core results.
    /// </summary>
    ExcludeCoreMatches = 4,
    /// <summary>Text custom fields of entries, senses and example sentences</summary>
    CustomFields = 8,
    /// <summary>The note of an entry</summary>
    Notes = 16,
    All = Definition | Examples | CustomFields | Notes,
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
