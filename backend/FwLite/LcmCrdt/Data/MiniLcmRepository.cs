using System.Globalization;
using System.Data;
using System.Text.Json;
using Gridify;
using LcmCrdt.Changes.Entries;
using LcmCrdt.Changes.Merging;
using LcmCrdt.FullTextSearch;
using LcmCrdt.MiniLcmImp;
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
using SIL.Harmony;
using MiniLcm.Validators;
using SIL.Harmony.Changes;
using SIL.Harmony.Core;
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
    ReviewQueries reviewQueries,
    EntrySearchService? entrySearchService = null
) : IAsyncDisposable, IDisposable
{
    public EntrySearchService? SearchService { get; } = entrySearchService;

    // Complex forms and reversal indexes sort with the same collation as the entry list
    internal IComparer<string> TextComparer(WritingSystem? writingSystem) =>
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
    /// <summary>Without links to a sense of the complex form itself, which appear when the sense moves there: FieldWorks shows none either</summary>
    public IQueryable<ComplexFormComponent> ComplexFormComponents => dbContext.ComplexFormComponents.Where(c => c.ComponentEntryId != c.ComplexFormEntryId);
    public IQueryable<ComplexFormType> ComplexFormTypes => dbContext.ComplexFormTypes;
    /// <summary>Without links to a sense of the variant itself, which appear when the sense moves there: FieldWorks shows none either</summary>
    public IQueryable<Variant> Variants => dbContext.Variants.Where(v => v.MainEntryId != v.VariantEntryId);
    public IQueryable<VariantType> VariantTypes => dbContext.VariantTypes;
    public IQueryable<CustomFieldDefinition> CustomFieldDefinitions => dbContext.CustomFieldDefinitions;
    public IQueryable<MorphType> MorphTypes => dbContext.MorphTypes;
    public IQueryable<Sense> Senses => dbContext.Senses;
    public IQueryable<ExampleSentence> ExampleSentences => dbContext.ExampleSentences;
    public IQueryable<WritingSystem> WritingSystems => dbContext.WritingSystems;
    public IQueryable<WritingSystem> WritingSystemsOrdered => dbContext.WritingSystemsOrdered;
    public IQueryable<SemanticDomain> SemanticDomains => dbContext.SemanticDomains;
    public IQueryable<PartOfSpeech> PartsOfSpeech => dbContext.PartsOfSpeech;
    public IQueryable<Publication> Publications => dbContext.Publications;
    public IQueryable<CustomView> CustomViews => dbContext.CustomViews;
    public IQueryable<ViewAssignment> ViewAssignments => dbContext.ViewAssignments;
    public IQueryable<Plugin> Plugins => dbContext.Plugins;
    public IQueryable<ReversalEntry> ReversalEntries => dbContext.ReversalEntries;
    public IQueryable<ReversalEntrySense> ReversalEntrySenses => dbContext.ReversalEntrySenses;
    public IQueryable<CommentThread> CommentThreads => dbContext.CommentThreads;
    public IQueryable<UserComment> UserComments => dbContext.UserComments;


    /// <summary>A deleted type still has its snapshots</summary>
    public async Task<bool> HadVariantTypes()
    {
        if (await EntityFrameworkQueryableExtensions.AnyAsync(VariantTypes)) return true;
        var standardTypes = CanonicalVariantTypes.All.Select(t => t.Id).ToArray();
        return await EntityFrameworkQueryableExtensions.AnyAsync(dbContext.Set<ObjectSnapshot>(), s => standardTypes.Contains(s.EntityId));
    }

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

    /// <summary>
    /// Sorts by the name in the first analysis writing system that has one, then by id.
    /// Row order isn't stable: it changes when snapshots are regenerated.
    /// </summary>
    public async Task<T[]> SortByName<T>(IQueryable<T> items, Func<T, MultiString> getName) where T : IObjectWithId
    {
        var analysis = await EntityFrameworkQueryableExtensions.ToArrayAsync(
            WritingSystemsOrdered.Where(ws => ws.Type == WritingSystemType.Analysis));
        var all = await EntityFrameworkQueryableExtensions.ToArrayAsync(items);
        return [.. all
            .OrderBy(item => BestName(getName(item)), TextComparer(analysis.FirstOrDefault()))
            .ThenBy(item => item.Id)];

        string BestName(MultiString name) => analysis
            .Select(ws => name.Values.TryGetValue(ws.WsId, out var text) ? text : null)
            .FirstOrDefault(text => !string.IsNullOrWhiteSpace(text)) ?? string.Empty;
    }

    /// <summary>Analysis first, which is what most reversal indexes are for</summary>
    public async Task<WritingSystem?> FindWritingSystem(WritingSystemId id)
    {
        return await GetWritingSystem(id, WritingSystemType.Analysis) ?? await GetWritingSystem(id, WritingSystemType.Vernacular);
    }

    public async Task<AddEntryComponentChange> CreateComplexFormComponentChange(ComplexFormComponent complexFormComponent)
    {
        complexFormComponent.Order = await OrderPicker.PickOrder(
            dbContext.ComplexFormComponents.Where(c => c.ComplexFormEntryId == complexFormComponent.ComplexFormEntryId));
        return new AddEntryComponentChange(complexFormComponent);
    }

    /// <summary>
    /// The database has no key for this reference (see <see cref="LcmCrdtKernel.ConfigureCrdt"/>), and a link to a sense that
    /// never existed would stop every sync with FieldWorks. A deleted sense is fine, its link is created deleted.
    /// </summary>
    public async Task EnsureComponentSenseIsKnown(ComplexFormComponent complexFormComponent)
    {
        if (complexFormComponent.ComponentSenseId is not { } senseId) return;
        if (!await ((ICrdtDbContext)dbContext).Snapshots.AnyAsyncEF(s => s.EntityId == senseId))
            throw NotFoundException.ForType<Sense>(senseId);
    }

    public async Task<ComplexFormComponent?> FindComplexFormComponent(ComplexFormComponent complexFormComponent)
    {
        // Also a hidden one, or the sync can't delete it
        var components = dbContext.ComplexFormComponents.Where(c => c.ComplexFormEntryId == complexFormComponent.ComplexFormEntryId);
        // A sense is enough to find the link: the caller can still have it under the entry the sense was in before
        return complexFormComponent.ComponentSenseId is { } senseId
            ? await AsyncExtensions.SingleOrDefaultAsync(components, c => c.ComponentSenseId == senseId)
            : await AsyncExtensions.SingleOrDefaultAsync(components, c => c.ComponentSenseId == null && c.ComponentEntryId == complexFormComponent.ComponentEntryId);
    }

    public async Task<ComplexFormComponent> FindComplexFormComponent(Guid objectId)
    {
        return (await AsyncExtensions.SingleOrDefaultAsync(ComplexFormComponents, c => c.Id == objectId)) ??
               throw NotFoundException.ForType<ComplexFormComponent>(objectId);
    }

    public async Task<Variant?> FindVariant(Variant variant)
    {
        // Also a hidden one, or the sync can't delete it
        var variants = dbContext.Variants.Where(v => v.VariantEntryId == variant.VariantEntryId);
        return variant.MainSenseId is { } senseId
            ? await AsyncExtensions.SingleOrDefaultAsync(variants, v => v.MainSenseId == senseId)
            : await AsyncExtensions.SingleOrDefaultAsync(variants, v => v.MainSenseId == null && v.MainEntryId == variant.MainEntryId);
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
        // The sort carries what it selects past every row before the page, and complete words are big
        var sortOnlyIds = options is { Offset: > 0, Count: not QueryOptions.QueryAll };
        var complexFormComparer = TextComparer(await GetWritingSystem(default, WritingSystemType.Vernacular));
        await EnsureConnectionOpen();//sometimes there can be a race condition where the collations arent setup
        //separate statements for the entries and their children, so one snapshot keeps the graph consistent for sync.
        //Held while the caller consumes the stream: in WAL mode that only delays checkpoints
        await using var readTransaction = await dbContext.Database.BeginReadTransaction();
        var chunks = sortOnlyIds
            ? LoadInOrder(await AsyncExtensions.ToListAsync(queryable.Select(e => e.Id)))
            : AsyncExtensions.AsAsyncEnumerable(queryable).Chunk(EntryChunkSize);
        await foreach (var chunk in chunks)
        {
            await LoadEntryChildren(chunk);
            foreach (var entry in chunk)
            {
                entry.Finalize(complexFormComparer);
                yield return entry;
            }
        }
    }

    private async IAsyncEnumerable<Entry[]> LoadInOrder(List<Guid> sortedIds)
    {
        foreach (var ids in sortedIds.Chunk(EntryChunkSize))
        {
            var entries = (await AsyncExtensions.ToListAsync(Entries.Where(e => ids.Contains(e.Id)))).ToDictionary(e => e.Id);
            yield return [.. ids.Select(id => entries[id])];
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
        QueryOptions options,
        bool onlyByHeadword = false)
    {
        options = await EnsureWritingSystemIsPopulated(options);

        var queryable = Entries;
        var (filteredQuery, sortingHandled) = await FilterEntries(queryable, query, options, options.Order);
        if (onlyByHeadword)
            filteredQuery = filteredQuery.ApplyOnlyHeadwordOrder(options.Order);
        else if (!sortingHandled)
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
            queryable = queryable.ApplyFiltering(await ResolveCustomFields(options.Filter.GridifyFilter), config.Value.Mapper);
        }

        if (options.NeedsReview)
        {
            var reviewed = await reviewQueries.GetReviewedEntryIds(dbContext);
            queryable = queryable.Where(e => Sql.Expr<bool>("{0} NOT IN (SELECT value FROM json_each({1}))", e.Id, reviewed));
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

    public Task<Guid?> GetNewestFieldWorksCommitId() => dbContext.Set<Commit>()
        .Where(c => c.ClientId == CommitHelpers.FieldWorksClientId)
        .DefaultOrderDescending()
        .Select(c => (Guid?)c.Id)
        .FirstOrDefaultAsyncEF();

    public Task<Guid?> GetNewestCommitId() => dbContext.Set<Commit>().DefaultOrderDescending().Select(c => (Guid?)c.Id).FirstOrDefaultAsyncEF();

    /// <summary>Those of the commits that exist, without their changes</summary>
    public async Task<Dictionary<Guid, Commit>> GetCommits(IEnumerable<Guid> ids)
    {
        var commits = new Dictionary<Guid, Commit>();
        foreach (var chunk in ids.Distinct().Chunk(500))
        {
            var found = await EntityFrameworkQueryableExtensions.ToArrayAsync(
                dbContext.Set<Commit>().AsNoTracking().Where(c => chunk.Contains(c.Id)));
            foreach (var commit in found) commits.Add(commit.Id, commit);
        }
        return commits;
    }

    /// <summary>All changes of the entries themselves, without their senses, in the order in which they apply</summary>
    /// <param name="mergesInto">of others into them, see <see cref="CrdtMergeApi.GetAppliedMergesInto"/></param>
    public async Task<ILookup<Guid, (Commit Commit, IChange Change)>> GetEntryChanges(IReadOnlyCollection<Guid> entryIds, IEnumerable<ChangeEntity<IChange>> mergesInto)
    {
        var changes = mergesInto.ToList();
        foreach (var chunk in entryIds.Chunk(500))
        {
            changes.AddRange(await EntityFrameworkQueryableExtensions.ToArrayAsync(
                dbContext.Set<ChangeEntity<IChange>>().AsNoTracking().Where(c => chunk.Contains(c.EntityId))));
        }
        var commits = await GetCommits(changes.Select(c => c.CommitId));
        return changes.OrderBy(c => commits[c.CommitId].CompareKey).ThenBy(c => c.Index)
            .ToLookup(c => c.EntityId, c => (commits[c.CommitId], c.Change));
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
            var complexFormComparer = TextComparer(sortWs);
            entry.Finalize(complexFormComparer);
        }

        return entry;
    }

    /// <inheritdoc cref="MovedIntoDeleted"/>
    public Task<MovedIntoDeleted> FindMovedIntoDeleted(IEnumerable<Guid> ids, IReadOnlyDictionary<Guid, Guid> leftInFieldWorks) => MovedIntoDeleted.Find(dbContext, ids, leftInFieldWorks);

    public async Task<Entry[]> GetEntriesByIds(IReadOnlyCollection<Guid> ids)
    {
        var entries = await dbContext.Database.InReadTransaction(async () =>
        {
            var loaded = await AsyncExtensions.ToListAsync(Entries.Where(e => ids.Contains(e.Id)));
            await LoadEntryChildren(loaded);
            return loaded;
        });
        var complexFormComparer = TextComparer(await GetWritingSystem(WritingSystemId.Default, WritingSystemType.Vernacular));
        foreach (var entry in entries) entry.Finalize(complexFormComparer);
        return [..entries];
    }

    public async Task<EntryOutline[]> GetEntryOutlines(int offset, int count)
    {
        return await dbContext.Database.InReadTransaction(async () =>
        {
            var page = Entries.OrderBy(e => e.Id).Skip(offset).Take(count);
            var entries = await AsyncExtensions.ToArrayAsync(page.Select(e => new { e.Id, e.LexemeForm, e.CitationForm, e.MorphType }));
            var pageIds = page.Select(e => e.Id);
            var senses = (await AsyncExtensions.ToArrayAsync(dbContext.Senses.ToLinqToDB()
                .Where(s => pageIds.Contains(s.EntryId))
                .Select(s => new { s.EntryId, s.Gloss, s.PartOfSpeechId }))).ToLookup(s => s.EntryId, s => new SenseOutline(s.Gloss, s.PartOfSpeechId));
            return entries.Select(e => new EntryOutline(e.Id, e.LexemeForm, e.CitationForm, e.MorphType, [.. senses[e.Id]])).ToArray();
        });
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
        var components = (await AsyncExtensions.ToListAsync(ComplexFormComponents.ToLinqToDB()
            .Where(c => ids.Contains(c.ComplexFormEntryId)))).ToLookup(c => c.ComplexFormEntryId);
        var complexForms = (await AsyncExtensions.ToListAsync(ComplexFormComponents.ToLinqToDB()
            .Where(c => ids.Contains(c.ComponentEntryId)))).ToLookup(c => c.ComponentEntryId);
        var variantOf = (await AsyncExtensions.ToListAsync(Variants.ToLinqToDB()
            .Where(v => ids.Contains(v.VariantEntryId)))).ToLookup(v => v.VariantEntryId);
        var variants = (await AsyncExtensions.ToListAsync(Variants.ToLinqToDB()
            .Where(v => ids.Contains(v.MainEntryId)))).ToLookup(v => v.MainEntryId);
        foreach (var entry in entries)
        {
            entry.Senses = [..senses[entry.Id]];
            entry.Components = [..components[entry.Id]];
            entry.ComplexForms = [..complexForms[entry.Id]];
            entry.VariantOf = [..variantOf[entry.Id]];
            entry.Variants = [..variants[entry.Id]];
        }
    }

    public async Task<Guid[]> GetEntryAndSenseIds() => await AsyncExtensions.ToArrayAsync(
        dbContext.Entries.ToLinqToDB().Select(e => e.Id).Concat(dbContext.Senses.ToLinqToDB().Select(s => s.Id)));

    public async Task<bool> IsCommitSynced(Guid commitId) =>
        (await EntityFrameworkQueryableExtensions.SingleOrDefaultAsync(((ICrdtDbContext)dbContext).Commits.AsNoTracking(), c => c.Id == commitId))?.SyncDate() is not null;

    /// <summary>For <see cref="MergeChange{T}.SeenCommits"/>. Another merge, or an undo, can have edits of them inside it</summary>
    public async Task<(Guid CommitId, int ModelVersion)[]> GetCommitsThatEdited(IEnumerable<Guid> entryAndSenseIds) =>
        [.. (await EntityFrameworkQueryableExtensions.ToArrayAsync(ChangesThatEdited(entryAndSenseIds).Select(c => new { c.CommitId, c.AuthoredModelVersion }).Distinct())).Select(c => (c.CommitId, c.AuthoredModelVersion))];

    /// <summary>Those of <see cref="GetCommitsThatEdited"/> that a newer app wrote</summary>
    public async Task<ChangeEntity<IChange>[]> GetEditsByNewerApps(IEnumerable<Guid> entryAndSenseIds, int modelVersion) =>
        await EntityFrameworkQueryableExtensions.ToArrayAsync(ChangesThatEdited(entryAndSenseIds).Where(c => c.AuthoredModelVersion > modelVersion));

    private IQueryable<ChangeEntity<IChange>> ChangesThatEdited(IEnumerable<Guid> entryAndSenseIds)
    {
        var ids = JsonSerializer.Serialize(entryAndSenseIds);
        return EntityFrameworkQueryableExtensions.AsNoTracking(dbContext.Set<ChangeEntity<IChange>>().FromSql($"""
            SELECT * FROM ChangeEntities
            WHERE EntityId IN (SELECT upper(value) FROM json_each({ids}))
            OR (Change LIKE '%Merge:%' AND EXISTS (SELECT 1 FROM json_each({ids}) WHERE instr(Change, value) > 0))
            """));
    }

    public async Task<MergeChange<Entry>> GetMerge(Guid entryId, Guid commitId) =>
        (await EntityFrameworkQueryableExtensions.ToArrayAsync(dbContext.Set<ChangeEntity<IChange>>().Where(c => c.CommitId == commitId && c.EntityId == entryId)))
        .Select(c => c.Change).OfType<MergeChange<Entry>>().First();

    /// <summary>The links of an entry that would close a loop through others when it is merged into another one. A link between the two just goes.</summary>
    public async Task<IObjectWithId[]> GetLinksThatCloseALoop(Guid sourceId, Guid targetId)
    {
        var links = (await AsyncExtensions.ToArrayAsync(ComplexFormComponents.Where(c => c.ComponentSenseId == null))).Select(c => (Link: (IObjectWithId)c, Ends: c.ToLink()))
            .Concat((await AsyncExtensions.ToArrayAsync(Variants.Where(v => v.MainSenseId == null))).Select(v => (Link: (IObjectWithId)v, Ends: v.ToLink()))).ToArray();
        var linksFrom = links.ToLookup(l => l.Ends.FromEntryId, l => l.Ends);
        List<IObjectWithId> closing = [];
        foreach (var (link, ends) in links)
        {
            var moved = ends.FromEntryId == sourceId ? ends with { FromEntryId = targetId } : ends.ToEntryId == sourceId ? ends with { ToEntryId = targetId } : default;
            if (moved != default && moved.FromEntryId != moved.ToEntryId
                && await LinkGraph.WouldCreateLoop(moved, id => linksFrom[id].ToAsyncEnumerable(), throughSenses: false)) closing.Add(link);
        }
        return [.. closing];
    }

    /// <summary>The other entries that the last commit of this one changed only by what followed from it, see <see cref="Changes.Dynamic.HomographReactions"/></summary>
    public async Task<Guid[]> GetEntriesChangedWith(Guid entryId)
    {
        var snapshots = dbContext.Set<ObjectSnapshot>();
        var commitId = await EntityFrameworkQueryableExtensions.FirstOrDefaultAsync(snapshots.Where(s => s.EntityId == entryId)
            .OrderByDescending(s => s.Commit.HybridDateTime.DateTime).ThenByDescending(s => s.Commit.HybridDateTime.Counter).ThenByDescending(s => s.CommitId)
            .Select(s => s.CommitId));
        var entries = await EntityFrameworkQueryableExtensions.ToArrayAsync(
            snapshots.Where(s => s.CommitId == commitId && s.TypeName == nameof(Entry) && s.EntityId != entryId).Select(s => s.EntityId));
        var authored = await EntityFrameworkQueryableExtensions.ToArrayAsync(
            dbContext.Set<ChangeEntity<IChange>>().Where(c => c.CommitId == commitId).Select(c => c.EntityId));
        return [.. entries.Except(authored)];
    }

    /// <summary>What the author of a commit chose for the results of its merges</summary>
    public async Task<IChange[]> GetEditsOfMerges(Guid commitId) =>
        [.. (await EntityFrameworkQueryableExtensions.ToArrayAsync(dbContext.Set<ChangeEntity<IChange>>().Where(c => c.CommitId == commitId)))
            .SelectMany(c => EditsOf(c.Change))];

    /// <summary>The merges of others into these entries, and their undos, applied or not. As if they were changes of these entries</summary>
    public async Task<ChangeEntity<IChange>[]> GetMergesInto(IReadOnlySet<Guid> entryIds)
    {
        string[] types = [MergeChange<Entry>.TypeName, UndoMergeChange<Entry>.TypeName];
        var merges = await AsyncExtensions.ToArrayAsync(dbContext.Set<ChangeEntity<IChange>>().ToLinqToDB()
            .Where(c => types.Contains(Sql.Expr<string>("json_extract({0}, '$.\"$type\"')", c.Change))));
        return [.. from c in merges
            let intoId = c.Change switch { MergeChange<Entry> merge => merge.IntoId, UndoMergeChange<Entry> undo => undo.IntoId, _ => null }
            where intoId is { } id && entryIds.Contains(id)
            select new ChangeEntity<IChange> { CommitId = c.CommitId, Index = c.Index, EntityId = intoId.Value, Change = c.Change }];
    }

    public static IChange[] EditsOf(IChange change) => change switch
    {
        MergeChange<Entry> merge => merge.Edits,
        MergeChange<Sense> merge => merge.Edits,
        UndoMergeChange<Entry> undo => undo.Edits,
        UndoMergeChange<Sense> undo => undo.Edits,
        _ => null
    } ?? [];

    public async Task<Guid?> GetSenseEntryId(Guid senseId)
    {
        return await AsyncExtensions.SingleOrDefaultAsync(Senses.Where(s => s.Id == senseId).Select(s => (Guid?)s.EntryId));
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

    /// <summary>
    /// Rejects ids that an entity has or had. A create with such an id doesn't make a new object: Harmony skips
    /// the create of a live entity but still applies its child creates, and brings a deleted entity back.
    /// </summary>
    public async Task ThrowIfInUse(IReadOnlyCollection<Guid> entityIds)
    {
        if (entityIds.Count == 0) return;
        var usedId = await EntityFrameworkQueryableExtensions.FirstOrDefaultAsync(dbContext.Set<ObjectSnapshot>()
            .Where(s => entityIds.Contains(s.EntityId))
            .Select(s => (Guid?)s.EntityId));
        if (usedId is { } id) throw DuplicateObjectException.ForId(id);
    }

    /// <returns>also those of deleted links</returns>
    public async Task<Guid[]> GetPastComponentIds(Guid complexFormEntryId)
    {
        return await EntityFrameworkQueryableExtensions.ToArrayAsync(dbContext.Set<ObjectSnapshot>()
            .Where(s => s.TypeName == nameof(ComplexFormComponent) && s.References.Contains(complexFormEntryId))
            .Select(s => s.EntityId)
            .Distinct());
    }

    public async Task<bool> WasRemoved(ComplexFormComponent component)
    {
        var changes = await EntityFrameworkQueryableExtensions.ToArrayAsync(EntityFrameworkQueryableExtensions.AsNoTracking(
            dbContext.Set<ChangeEntity<IChange>>().Where(c => c.EntityId == component.Id)));
        return changes.Any(c => c.Change is DeleteChange<ComplexFormComponent>);
    }

    public async Task<bool> BothEndsExist(ComplexFormComponent component)
    {
        return await AsyncExtensions.CountAsync(Entries, e => e.Id == component.ComplexFormEntryId || e.Id == component.ComponentEntryId) == 2;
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

    /// <summary>Or was: a sense that is restored since counts too</summary>
    public async Task<bool> IsPictureInDeletedSense(Guid pictureId)
    {
        var id = pictureId.ToString();
        return await AsyncExtensions.AnyAsync(((ICrdtDbContext)dbContext).Snapshots.ToLinqToDB().Where(s => s.TypeName == nameof(Sense) && s.EntityIsDeleted
            && Sql.Expr<int>("instr(lower({0}), {1})", s.Entity, id) > 0));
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
        // Words with the same headword have the same letter, so what else the list sorts by would only cost time
        var (queryable, order) = await PrepareIndexQuery(query, options, onlyByHeadword: true);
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
        return rows.ApplyFiltering(await ResolveCustomFields(options.Filter.GridifyFilter), mapper);
    }

    private async Task<string> ResolveCustomFields(string filter)
    {
        if (!CustomFieldFilter.IsUsedIn(filter)) return filter;
        return CustomFieldFilter.Resolve(filter, await AsyncExtensions.ToArrayAsync(CustomFieldDefinitions), field => field.Id.ToString());
    }

    /// <summary>Keeps the rows where the word or the row's own sense matches. The entries are searched already.</summary>
    private IQueryable<SenseRow> SearchSenseRows(IQueryable<SenseRow> rows, string query, GlossRowOptions options)
    {
        var morphTypes = dbContext.GetTable<MorphType>();
        var matchDiacritics = options.MatchDiacritics;
        var fields = SearchQuery.SupportsExtraFields(query) ? options.SearchFields : options.SearchFields & ExtraSearchFields.ExcludeCoreMatches;
        var definition = fields.HasFlag(ExtraSearchFields.Definition);
        var examples = fields.HasFlag(ExtraSearchFields.Examples);
        var notes = fields.HasFlag(ExtraSearchFields.Notes);
        var customFields = fields.HasFlag(ExtraSearchFields.CustomFields);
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
                        || Json.AnyTranslationContains(Sql.Property<IList<Translation>>(e, nameof(ExampleSentence.Translations)), query, matchDiacritics)))
                    || (notes && Json.AnyTextContains(row.Entry.Note, query, matchDiacritics))
                    || (customFields && (Json.AnyCustomTextContains(Sql.Property<CustomFieldValues>(row.Entry, nameof(Entry.CustomFields)), query, matchDiacritics)
                        || Json.AnyCustomTextContains(Sql.Property<CustomFieldValues>(row.Sense!, nameof(Sense.CustomFields)), query, matchDiacritics)
                        || row.Sense!.ExampleSentences.Any(e =>
                            Json.AnyCustomTextContains(Sql.Property<CustomFieldValues>(e, nameof(ExampleSentence.CustomFields)), query, matchDiacritics)))),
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

    private async Task<(IQueryable<Entry> Queryable, SortOptions Order)> PrepareIndexQuery(string? query, IndexQueryOptions? options, bool onlyByHeadword = false)
    {
        var queryOptions = new QueryOptions(
            options?.Order ?? QueryOptions.Default.Order,
            options?.Exemplar,
            QueryOptions.QueryAll,
            0,
            options?.Filter,
            options?.MatchDiacritics ?? false,
            options?.NeedsReview ?? false
        ) { SearchFields = options?.SearchFields ?? ExtraSearchFields.None };

        IQueryable<Entry> queryable;
        (queryable, queryOptions) = await FilterAndSortEntries(query, queryOptions, onlyByHeadword);

        // Register writing-system collations on this connection before the sorted query runs; the
        // connection may have been opened before the writing systems existed (see EnsureConnectionOpen).
        await EnsureConnectionOpen();
        return (queryable, queryOptions.Order);
    }

    public async Task<HashSet<Guid>> GetCustomFieldIds()
    {
        return [.. await AsyncExtensions.ToArrayAsync(CustomFieldDefinitions.Select(f => f.Id))];
    }

    /// <param name="newObjects">The objects that are about to be created, to look up what the deleted ones among them had</param>
    public async Task<KnownCustomFields> GetKnownCustomFields(params IEnumerable<IObjectWithId> newObjects)
    {
        var fieldIds = await GetCustomFieldIds();
        var beforeDelete = new Dictionary<Guid, CustomFieldValues>();
        if (fieldIds.Count == 0) return new(fieldIds, beforeDelete);
        foreach (var obj in newObjects)
        {
            if (obj is not IHasCustomFields { CustomFields: not null }) continue;
            var latest = await ((ICrdtDbContext)dbContext).Snapshots.AsNoTracking()
                .Where(s => s.EntityId == obj.Id)
                .OrderByDescending(s => s.Commit.HybridDateTime.DateTime)
                .ThenByDescending(s => s.Commit.HybridDateTime.Counter)
                .ThenByDescending(s => s.Commit.Id)
                .FirstOrDefaultAsyncEF();
            if (latest is { EntityIsDeleted: true, Entity.DbObject: IHasCustomFields { CustomFields: { } texts } }) beforeDelete[obj.Id] = texts;
        }
        return new(fieldIds, beforeDelete);
    }

    public async Task<WordLetters[]> GetWordLetters()
    {
        var counter = new LetterCounter();
        var words = AsyncExtensions.AsAsyncEnumerable(Entries.Select(e => new { e.LexemeForm, e.CitationForm }));
        await foreach (var word in words)
        {
            counter.AddWord(word.LexemeForm, word.CitationForm);
        }
        return counter.GetResult();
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
