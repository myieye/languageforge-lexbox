using System.Globalization;
using System.Data;
using Gridify;
using LcmCrdt.Changes.Entries;
using LcmCrdt.FullTextSearch;
using LcmCrdt.Utils;
using LinqToDB;
using LinqToDB.Async;
using LinqToDB.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using MiniLcm.Culture;
using MiniLcm.Exceptions;
using MiniLcm.Filtering;
using MiniLcm.SyncHelpers;
using SIL.Harmony.Db;

namespace LcmCrdt.Data;

public class MiniLcmRepositoryFactory(
    IDbContextFactory<LcmCrdtDbContext> dbContextFactory,
    IServiceProvider serviceProvider,
    EntrySearchServiceFactory? entrySearchServiceFactory = null)
{
    public MiniLcmRepository CreateRepo()
    {
        return CreateRepoInternal(dbContextFactory.CreateDbContext());
    }

    public async Task<MiniLcmRepository> CreateRepoAsync(CancellationToken cancellationToken = new CancellationToken())
    {
        return CreateRepoInternal(await dbContextFactory.CreateDbContextAsync(cancellationToken));
    }

    private MiniLcmRepository CreateRepoInternal(LcmCrdtDbContext dbContext)
    {
        if (entrySearchServiceFactory is null) return ActivatorUtilities.CreateInstance<MiniLcmRepository>(serviceProvider, dbContext);
        return ActivatorUtilities.CreateInstance<MiniLcmRepository>(serviceProvider, dbContext, entrySearchServiceFactory.CreateSearchService(dbContext));
    }
}

public class MiniLcmRepository(
    LcmCrdtDbContext dbContext,
    IMiniLcmCultureProvider cultureProvider,
    IWritingSystemCollatorProvider collatorProvider,
    IOptions<LcmCrdtConfig> config,
    SetupCollationInterceptor collationSetup,
    EntrySearchService? entrySearchService = null
) : IAsyncDisposable, IDisposable
{
    public EntrySearchService? SearchService { get; } = entrySearchService;

    // Complex forms sort with the same collation as the entry list
    private IComparer<string> ComplexFormComparer(WritingSystem? writingSystem) =>
        writingSystem is null
            ? cultureProvider.GetCompareInfo(null).GetStringComparer(CompareOptions.IgnoreCase)
            : collatorProvider.GetCollator(writingSystem);

    private async ValueTask EnsureConnectionOpen()
    {
        // Registers the writing-system collations on this query's connection (opening it if needed).
        // A connection can be opened before writing systems exist and then reused, so relying on the
        // connection-opened interceptor alone can leave the collations unregistered — see
        // SetupCollationInterceptor.EnsureCollationsSetup.
        await collationSetup.EnsureCollationsSetup(dbContext);
    }

    public ValueTask DisposeAsync()
    {
        return dbContext.DisposeAsync();
    }

    public void Dispose()
    {
        dbContext.Dispose();
    }


    public IQueryable<Entry> Entries => dbContext.Entries.ToLinqToDB();
    public IQueryable<ComplexFormComponent> ComplexFormComponents => dbContext.ComplexFormComponents;
    public IQueryable<ComplexFormType> ComplexFormTypes => dbContext.ComplexFormTypes;
    public IQueryable<MorphType> MorphTypes => dbContext.MorphTypes;
    public IQueryable<Sense> Senses => dbContext.Senses;
    public IQueryable<ExampleSentence> ExampleSentences => dbContext.ExampleSentences;
    public IQueryable<WritingSystem> WritingSystems => dbContext.WritingSystems;
    public IQueryable<WritingSystem> WritingSystemsOrdered => dbContext.WritingSystemsOrdered;
    public IQueryable<SemanticDomain> SemanticDomains => dbContext.SemanticDomains;
    public IQueryable<PartOfSpeech> PartsOfSpeech => dbContext.PartsOfSpeech;
    public IQueryable<Publication> Publications => dbContext.Publications;
    public IQueryable<CustomView> CustomViews => dbContext.CustomViews;
    public IQueryable<Plugin> Plugins => dbContext.Plugins;
    public IQueryable<CommentThread> CommentThreads => dbContext.CommentThreads;
    public IQueryable<UserComment> UserComments => dbContext.UserComments;


    private WritingSystem? _defaultVernacularWs;
    private WritingSystem? _defaultAnalysisWs;
    public async ValueTask<WritingSystem?> GetWritingSystem(WritingSystemId id, WritingSystemType type)
    {
        if (id.Code == "default")
        {
            return type switch
            {
                WritingSystemType.Analysis => _defaultAnalysisWs ??=
                    await AsyncExtensions.FirstOrDefaultAsync(WritingSystemsOrdered, ws => ws.Type == type),
                WritingSystemType.Vernacular => _defaultVernacularWs ??=
                    await AsyncExtensions.FirstOrDefaultAsync(WritingSystemsOrdered, ws => ws.Type == type),
                _ => throw new ArgumentOutOfRangeException(nameof(type), type, null)
            } ?? throw NotFoundException.ForWs(id, type);
        }

        return await AsyncExtensions.FirstOrDefaultAsync(WritingSystemsOrdered, ws => ws.WsId == id && ws.Type == type);
    }

    public async Task<AddEntryComponentChange> CreateComplexFormComponentChange(
        ComplexFormComponent complexFormComponent,
        BetweenPosition? between = null)
    {
        complexFormComponent.Order = await OrderPicker.PickOrder(
            dbContext.ComplexFormComponents.Where(c => c.ComplexFormEntryId == complexFormComponent.ComplexFormEntryId),
            between);
        return new AddEntryComponentChange(complexFormComponent);
    }

    public async Task<ComplexFormComponent?> FindComplexFormComponent(ComplexFormComponent complexFormComponent)
    {
        return await AsyncExtensions.SingleOrDefaultAsync(ComplexFormComponents,
            c =>
            c.ComplexFormEntryId == complexFormComponent.ComplexFormEntryId
            && c.ComponentEntryId == complexFormComponent.ComponentEntryId
            && c.ComponentSenseId == complexFormComponent.ComponentSenseId);
    }

    public async Task<ComplexFormComponent> FindComplexFormComponent(Guid objectId)
    {
        return (await AsyncExtensions.SingleOrDefaultAsync(ComplexFormComponents, c => c.Id == objectId)) ??
               throw NotFoundException.ForType<ComplexFormComponent>(objectId);
    }

    public async Task<int> CountEntries(string? query = null, FilterQueryOptions? options = null)
    {
        options ??= FilterQueryOptions.Default;
        var (queryable, _) = await FilterEntries(Entries, query, options);
        if (options.CountLimit is { } limit) queryable = queryable.Take(limit);
        return await AsyncExtensions.CountAsync(queryable);
    }

    public async IAsyncEnumerable<Entry> GetEntries(
        string? query = null,
        QueryOptions? options = null)
    {
        IQueryable<Entry> queryable;
        (queryable, options) = await FilterAndSortEntries(query, options ?? QueryOptions.Default);

        queryable = options.ApplyPaging(queryable);
        var complexFormComparer = ComplexFormComparer(await GetWritingSystem(default, WritingSystemType.Vernacular));
        await EnsureConnectionOpen();//sometimes there can be a race condition where the collations arent setup
        //separate statements for the entries and their children, so one snapshot keeps the graph consistent for sync.
        //Held while the caller consumes the stream: in WAL mode that only delays checkpoints
        await using var readTransaction = await dbContext.Database.BeginReadTransaction();
        await foreach (var chunk in AsyncExtensions.AsAsyncEnumerable(queryable).Chunk(EntryChunkSize))
        {
            await LoadEntryChildren(chunk);
            foreach (var entry in chunk)
            {
                entry.Finalize(complexFormComparer);
                yield return entry;
            }
        }
    }

    //streams the list without holding all of it in memory; also the most ids one set of child queries takes
    internal int EntryChunkSize
    {
        get;
        set
        {
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(value);
            ArgumentOutOfRangeException.ThrowIfGreaterThan(value, MaxSqliteParameters);
            field = value;
        }
    } = 1000;

    private const int MaxSqliteParameters = 32766;

    private async Task<(IQueryable<Entry> queryable, QueryOptions options)> FilterAndSortEntries(
        string? query,
        QueryOptions options)
    {
        options = await EnsureWritingSystemIsPopulated(options);

        var queryable = Entries;
        var (filteredQuery, sortingHandled) = await FilterEntries(queryable, query, options, options.Order);
        if (!sortingHandled)
            filteredQuery = await ApplySorting(filteredQuery, options, query);

        return (filteredQuery, options);
    }

    private async Task<QueryOptions> EnsureWritingSystemIsPopulated(QueryOptions queryOptions)
    {
        if (queryOptions.Order.WritingSystem != default) return queryOptions;

        var writingSystem = await GetWritingSystem(default, WritingSystemType.Vernacular)
            ?? throw NotFoundException.ForWs(default, WritingSystemType.Vernacular);
        var order = queryOptions.Order with { WritingSystem = writingSystem.WsId };
        return queryOptions with { Order = order };
    }

    private async Task<(IQueryable<Entry> queryable, bool sortingHandled)> FilterEntries(IQueryable<Entry> queryable,
        string? query,
        FilterQueryOptions options,
        SortOptions? sortOptions = null)
    {
        if (options.Exemplar is not null)
        {
            var ws = (await GetWritingSystem(options.Exemplar.WritingSystem, WritingSystemType.Vernacular))?.WsId
                ?? throw NotFoundException.ForWs(options.Exemplar.WritingSystem, WritingSystemType.Vernacular);
            queryable = queryable.WhereExemplar(ws, options.Exemplar.Value);
        }

        if (options.Filter?.GridifyFilter != null)
        {
            // Do this BEFORE doing the FTS, which returns an expression that confuses the gridify query
            EntryFilter.ThrowIfInvalid(options.Filter.GridifyFilter, config.Value.Mapper);
            queryable = queryable.ApplyFiltering(options.Filter.GridifyFilter, config.Value.Mapper);
        }

        bool sortingHandled = false;
        if (!string.IsNullOrEmpty(query))
        {
            if (SearchService is not null && SearchService.CanSearch(query, options.SearchFields))
            {
                var morphTypes = await dbContext.MorphTypes.ToArrayAsyncEF();
                var extraFields = options.SearchFields;
                if (sortOptions is not null && sortOptions.Field == SortField.SearchRelevance)
                {
                    //ranking must be done at the same time as part of the full-text search, so we can't use normal sorting
                    sortingHandled = true;
                    queryable = SearchService.FilterAndRank(queryable, query, sortOptions.WritingSystem, morphTypes, options.MatchDiacritics, extraFields);
                }
                else
                {
                    var filterWs = sortOptions?.WritingSystem
                        ?? (await GetWritingSystem(default, WritingSystemType.Vernacular))?.WsId
                        ?? default;
                    queryable = SearchService.Filter(queryable, query, filterWs, morphTypes, options.MatchDiacritics, extraFields);
                }
            }
            else if (options.SearchFields.HasFlag(ExtraSearchFields.ExcludeCoreMatches))
            {
                // extra fields are not searched for short queries (or without the index), so they add nothing
                queryable = queryable.Where(e => false);
            }
            else
            {
                queryable = Filtering.SearchFilter(queryable, dbContext.GetTable<MorphType>(), query, options.MatchDiacritics);
            }
        }

        return (queryable, sortingHandled);
    }

    private ValueTask<IQueryable<Entry>> ApplySorting(IQueryable<Entry> queryable, QueryOptions options, string? query = null)
    {
        if (options.Order.WritingSystem == default)
            throw new ArgumentException("Sorting writing system must be specified", nameof(options));

        var result = options.Order.Field switch
        {
            SortField.SearchRelevance => queryable.ApplyRoughBestMatchOrder(dbContext.GetTable<MorphType>(), options.Order, query, options.MatchDiacritics),
            SortField.Headword => queryable.ApplyHeadwordOrder(dbContext.GetTable<MorphType>(), options.Order),
            _ => throw new ArgumentOutOfRangeException(nameof(options), "sort field unknown " + options.Order.Field)
        };
        return new ValueTask<IQueryable<Entry>>(result);
    }

    public async Task<Entry?> GetEntry(Guid id)
    {
        var entry = await dbContext.Database.InReadTransaction(async () =>
        {
            var entry = await AsyncExtensions.SingleOrDefaultAsync(Entries, e => e.Id == id);
            if (entry is not null) await LoadEntryChildren([entry]);
            return entry;
        });
        if (entry is not null)
        {
            var sortWs = await GetWritingSystem(WritingSystemId.Default, WritingSystemType.Vernacular);
            var complexFormComparer = ComplexFormComparer(sortWs);
            entry.Finalize(complexFormComparer);
        }

        return entry;
    }

    public async Task<Entry[]> GetEntriesByIds(IReadOnlyCollection<Guid> ids)
    {
        var entries = await dbContext.Database.InReadTransaction(async () =>
        {
            var loaded = await AsyncExtensions.ToListAsync(Entries.Where(e => ids.Contains(e.Id)));
            await LoadEntryChildren(loaded);
            return loaded;
        });
        var complexFormComparer = ComplexFormComparer(await GetWritingSystem(WritingSystemId.Default, WritingSystemType.Vernacular));
        foreach (var entry in entries) entry.Finalize(complexFormComparer);
        return [..entries];
    }

    // Not LoadWith on the entry query: linq2db copies the whole filtered and sorted entry query into each LoadWith
    // child query, so every new filter/sort/search shape took 1-2 s to build. These queries have one shape each.
    private async Task LoadEntryChildren(IReadOnlyCollection<Entry> entries)
    {
        //one id parameter per entry, so at most MaxSqliteParameters
        var ids = entries.Select(e => e.Id).ToArray();
        var senses = (await AsyncExtensions.ToListAsync(dbContext.Senses.ToLinqToDB()
            .LoadWith(s => s.ExampleSentences)
            .LoadWith(s => s.PartOfSpeech)
            .Where(s => ids.Contains(s.EntryId)))).ToLookup(s => s.EntryId);
        var components = (await AsyncExtensions.ToListAsync(dbContext.ComplexFormComponents.ToLinqToDB()
            .Where(c => ids.Contains(c.ComplexFormEntryId)))).ToLookup(c => c.ComplexFormEntryId);
        var complexForms = (await AsyncExtensions.ToListAsync(dbContext.ComplexFormComponents.ToLinqToDB()
            .Where(c => ids.Contains(c.ComponentEntryId)))).ToLookup(c => c.ComponentEntryId);
        foreach (var entry in entries)
        {
            entry.Senses = [..senses[entry.Id]];
            entry.Components = [..components[entry.Id]];
            entry.ComplexForms = [..complexForms[entry.Id]];
        }
    }

    public async Task<Sense?> GetSense(Guid senseId)
    {
        var sense = await AsyncExtensions.SingleOrDefaultAsync(Senses.LoadWith(s => s.PartOfSpeech)
                .LoadWith(s => s.ExampleSentences)
                .AsQueryable(), e => e.Id == senseId);
        sense?.Finalize();
        return sense;
    }

    // true for deleted entities too: they leave the projected tables but keep their snapshots
    public async Task<bool> EverExisted(Guid entityId)
    {
        return await EntityFrameworkQueryableExtensions.AnyAsync(dbContext.Set<ObjectSnapshot>(), s => s.EntityId == entityId);
    }

    // pictures live in the sense's jsonb column, so finding the owner means searching every sense's pictures
    public async Task<Sense?> GetPictureOwner(Guid pictureId)
    {
        var id = pictureId.ToString();
        var sense = await AsyncExtensions.FirstOrDefaultAsync(dbContext.Senses.ToLinqToDB()
            .Where(s => Json.Query(s.Pictures).Any(p => Json.Value(p, p => p.Id.ToString()) == id)));
        sense?.Finalize();
        return sense;
    }

    public async Task<ExampleSentence?> GetExampleSentence(Guid id)
    {
        var exampleSentence = await AsyncExtensions.SingleOrDefaultAsync(ExampleSentences
                .AsQueryable(), e => e.Id == id);
        exampleSentence?.Finalize();
        return exampleSentence;
    }

    public async Task<int> GetEntryIndex(Guid entryId, string? query = null, IndexQueryOptions? options = null)
    {
        var (queryable, _) = await PrepareIndexQuery(query, options);

        // The list asks for the selected entry's index after every search, and it's often filtered out.
        // Checking that first is far cheaper than listing every sorted id.
        var matches = await queryable.Where(e => e.Id == entryId).Select(e => e.Id).ToListAsyncEF();
        if (matches.Count == 0) return -1;
        // ROW_NUMBER() is no faster (the sort is the cost) and SQLite numbers rows before sorting.
        // Counting rows that sort before the entry would skip the sort for headword order: #3140.
        var sortedIds = await queryable.Select(e => e.Id).ToListAsyncEF();
        return sortedIds.IndexOf(entryId);
    }

    public async Task<EntryLetter[]> GetEntryLetters(string? query = null, IndexQueryOptions? options = null)
    {
        if (options is not null && options.Order.Field != SortField.Headword) return [];
        var (queryable, order) = await PrepareIndexQuery(query, options);
        var writingSystem = await GetWritingSystem(order.WritingSystem, WritingSystemType.Vernacular)
            ?? throw NotFoundException.ForWs(order.WritingSystem, WritingSystemType.Vernacular);
        var headwords = await queryable.Select(e => e.Headword(order.WritingSystem)).ToListAsyncEF();
        return LetterFinder.FindLetters(headwords, collatorProvider.GetCollator(writingSystem), order.Ascending);
    }

    public async Task<GlossRow[]> GetGlossRows(string? query, GlossRowOptions options)
    {
        var rows = (await SortedGlossRows(query, options)).Select(r => new { EntryId = r.Entry.Id, SenseId = (Guid?)r.Sense!.Id });
        if (options.Offset > 0) rows = rows.Skip(options.Offset);
        if (options.Count != QueryOptions.QueryAll) rows = rows.Take(options.Count);
        await EnsureConnectionOpen();
        return await dbContext.Database.InReadTransaction(async () =>
        {
            var page = await AsyncExtensions.ToListAsync(rows);
            var entries = (await GetEntriesByIds([..page.Select(r => r.EntryId).Distinct()])).ToDictionary(e => e.Id);
            return page.Select(r => new GlossRow(entries[r.EntryId], r.SenseId)).ToArray();
        });
    }

    public async Task<GlossRowCount> CountGlossRows(string? query, GlossRowOptions options)
    {
        var rows = await FilteredSenseRows(query, options);
        if (options.CountLimit is { } limit) rows = rows.Take(limit);
        // one query, so a change in between can't make the two disagree
        var counts = await AsyncExtensions.FirstOrDefaultAsync(rows.GroupBy(_ => 1)
            .Select(g => new { All = g.Count(), WithGloss = g.Count(r => r.Gloss != "") }));
        return new GlossRowCount(counts?.All ?? 0, counts?.WithGloss ?? 0);
    }

    public async Task<int> GetGlossRowIndex(Guid entryId, Guid? senseId, string? query, GlossRowOptions options)
    {
        var rows = (await SortedGlossRows(query, options)).Select(r => new { EntryId = r.Entry.Id, SenseId = (Guid?)r.Sense!.Id });
        await EnsureConnectionOpen();
        // like GetEntryIndex: a row that is filtered out is found out without the sort
        if (!await AsyncExtensions.AnyAsync(rows, r => r.EntryId == entryId && (senseId == null || r.SenseId == senseId))) return -1;
        var sorted = await AsyncExtensions.ToListAsync(rows);
        return sorted.FindIndex(r => r.EntryId == entryId && (senseId is null || r.SenseId == senseId));
    }

    public async Task<EntryLetter[]> GetGlossLetters(string? query, GlossRowOptions options)
    {
        var writingSystem = await GetGlossWritingSystem(options);
        var glosses = (await SortedGlossRows(query, options)).Where(r => r.Gloss != "").Select(r => r.Gloss);
        await EnsureConnectionOpen();
        return LetterFinder.FindLetters(await AsyncExtensions.ToListAsync(glosses), collatorProvider.GetCollator(writingSystem), ascending: true);
    }

    private async Task<WritingSystem> GetGlossWritingSystem(GlossRowOptions options)
    {
        return await GetWritingSystem(options.WritingSystem, WritingSystemType.Analysis)
            ?? throw NotFoundException.ForWs(options.WritingSystem, WritingSystemType.Analysis);
    }

    private async Task<IQueryable<SenseRow>> FilteredSenseRows(string? query, GlossRowOptions options)
    {
        var ws = (await GetGlossWritingSystem(options)).WsId;
        // the rows leave out the core matches themselves, since only some meanings of a word may be one
        var fields = options.SearchFields & ~ExtraSearchFields.ExcludeCoreMatches;
        var (entries, _) = await FilterEntries(Entries, query, options with { Filter = null, SearchFields = fields });
        var rows =
            from entry in entries
            from sense in dbContext.Senses.ToLinqToDB().LeftJoin(s => s.EntryId == entry.Id)
            select new SenseRow
            {
                Entry = entry,
                Sense = sense,
                Senses = EntryQueryHelpers.QueryOnlyThisSense(sense),
                Gloss = Json.Value(sense.Gloss, ms => ms[ws]) ?? "",
            };
        if (!string.IsNullOrEmpty(query)) rows = SearchSenseRows(rows, query, options);
        if (string.IsNullOrEmpty(options.Filter?.GridifyFilter)) return rows;

        var mapper = config.Value.SenseRowMapper;
        EntryFilter.ThrowIfInvalid(options.Filter.GridifyFilter, mapper);
        return rows.ApplyFiltering(options.Filter.GridifyFilter, mapper);
    }

    /// <summary>Keeps the rows where the word or the row's own sense matches. The entries are searched already.</summary>
    private IQueryable<SenseRow> SearchSenseRows(IQueryable<SenseRow> rows, string query, GlossRowOptions options)
    {
        var morphTypes = dbContext.GetTable<MorphType>();
        var matchDiacritics = options.MatchDiacritics;
        var fields = SearchQuery.SupportsExtraFields(query) ? options.SearchFields : options.SearchFields & ExtraSearchFields.ExcludeCoreMatches;
        var definition = fields.HasFlag(ExtraSearchFields.Definition);
        var examples = fields.HasFlag(ExtraSearchFields.Examples);
        var matches =
            from row in rows
            let morphType = morphTypes.FirstOrDefault(m => m.Kind == row.Entry.MorphType)
            select new
            {
                row,
                core = row.Entry.SearchHeadwords(morphType!.Prefix, morphType.Postfix, query, matchDiacritics)
                    || row.Entry.LexemeForm.SearchValue(query, matchDiacritics)
                    || row.Sense!.Gloss.SearchValue(query, matchDiacritics),
                extra = (definition && Json.AnyTextContains(row.Sense!.Definition, query, matchDiacritics))
                    || (examples && row.Sense!.ExampleSentences.Any(e =>
                        Json.AnyTextContains(e.Sentence, query, matchDiacritics)
                        || Json.AnyTranslationContains(Sql.Property<IList<Translation>>(e, nameof(ExampleSentence.Translations)), query, matchDiacritics))),
            };
        matches = fields.HasFlag(ExtraSearchFields.ExcludeCoreMatches) ? matches.Where(m => m.extra && !m.core)
            : fields == ExtraSearchFields.None ? matches.Where(m => m.core)
            : matches.Where(m => m.core || m.extra);
        return matches.Select(m => m.row);
    }

    private async Task<IQueryable<SenseRow>> SortedGlossRows(string? query, GlossRowOptions options)
    {
        var glossWs = (await GetGlossWritingSystem(options)).WsId;
        var headwordWs = (await GetWritingSystem(options.HeadwordWritingSystem, WritingSystemType.Vernacular))?.WsId
            ?? throw NotFoundException.ForWs(options.HeadwordWritingSystem, WritingSystemType.Vernacular);
        return (await FilteredSenseRows(query, options)).ApplyGlossOrder(dbContext.GetTable<MorphType>(), glossWs, headwordWs);
    }

    private async Task<(IQueryable<Entry> Queryable, SortOptions Order)> PrepareIndexQuery(string? query, IndexQueryOptions? options)
    {
        var queryOptions = new QueryOptions(
            options?.Order ?? QueryOptions.Default.Order,
            options?.Exemplar,
            QueryOptions.QueryAll,
            0,
            options?.Filter,
            options?.MatchDiacritics ?? false
        ) { SearchFields = options?.SearchFields ?? ExtraSearchFields.None };

        IQueryable<Entry> queryable;
        (queryable, queryOptions) = await FilterAndSortEntries(query, queryOptions);

        // Register writing-system collations on this connection before the sorted query runs; the
        // connection may have been opened before the writing systems existed (see EnsureConnectionOpen).
        await EnsureConnectionOpen();
        return (queryable, queryOptions.Order);
    }

    public Task<Publication?> GetMainPublication()
    {
        // Exactly one main publication is the only valid state; SingleOrDefault surfaces a >1 corruption rather than masking it.
        return AsyncExtensions.SingleOrDefaultAsync(Publications.Where(pub => pub.IsMain));
    }

    public async Task<Publication?> GetPublication(Guid publicationId)
    {
        var publication = await AsyncExtensions.SingleOrDefaultAsync(Publications
                .AsQueryable(), p => p.Id == publicationId);
        return publication;
    }

    public async Task<CustomView?> GetCustomView(Guid customViewId)
    {
        var customView = await AsyncExtensions.SingleOrDefaultAsync(CustomViews
            .AsQueryable(), cv => cv.Id == customViewId);
        return customView;
    }

    public async Task<Plugin?> GetPlugin(Guid pluginId)
    {
        return await AsyncExtensions.SingleOrDefaultAsync(Plugins, p => p.Id == pluginId);
    }

    public async Task<CommentThread?> GetCommentThread(Guid threadId)
    {
        return await AsyncExtensions.SingleOrDefaultAsync(CommentThreads.AsQueryable(), t => t.Id == threadId);
    }

    public async Task<UserComment?> GetUserComment(Guid commentId)
    {
        return await AsyncExtensions.SingleOrDefaultAsync(UserComments.AsQueryable(), c => c.Id == commentId);
    }
}
