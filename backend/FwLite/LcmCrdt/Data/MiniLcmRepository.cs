using LcmCrdt.Changes;
using System.Globalization;
using System.Data;
using Gridify;
using LcmCrdt.Changes.Entries;
using LcmCrdt.FullTextSearch;
using LcmCrdt.MiniLcmImp;
using LcmCrdt.Merging;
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
    EntrySearchService? entrySearchService = null
) : IAsyncDisposable, IDisposable
{
    public EntrySearchService? SearchService { get; } = entrySearchService;

    // The same collation as the entry list
    private IComparer<string> TextComparer(WritingSystem? writingSystem) =>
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

    public async Task<AddEntryComponentChange> CreateComplexFormComponentChange(
        ComplexFormComponent complexFormComponent,
        BetweenPosition? between = null)
    {
        complexFormComponent.Order = await OrderPicker.PickOrder(
            dbContext.ComplexFormComponents.Where(c => c.ComplexFormEntryId == complexFormComponent.ComplexFormEntryId),
            between);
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

    public async Task<Variant?> FindVariant(Variant variant)
    {
        // A sense is enough to find the link: it may have moved to another entry since
        return await AsyncExtensions.SingleOrDefaultAsync(Variants, v => v.VariantEntryId == variant.VariantEntryId
            && v.LinkedEntryId == variant.LinkedEntryId && v.MainSenseId == variant.MainSenseId);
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
        var complexFormComparer = TextComparer(await GetWritingSystem(default, WritingSystemType.Vernacular));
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
    public async Task<ILookup<Guid, (Commit Commit, IChange Change)>> GetEntryChanges(IEnumerable<Guid> entryIds)
    {
        var changes = new List<ChangeEntity<IChange>>();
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
        var components = (await AsyncExtensions.ToListAsync(dbContext.ComplexFormComponents.ToLinqToDB()
            .Where(c => ids.Contains(c.ComplexFormEntryId)))).ToLookup(c => c.ComplexFormEntryId);
        var complexForms = (await AsyncExtensions.ToListAsync(dbContext.ComplexFormComponents.ToLinqToDB()
            .Where(c => ids.Contains(c.ComponentEntryId)))).ToLookup(c => c.ComponentEntryId);
        var variantOf = (await AsyncExtensions.ToListAsync(Variants
            .Where(v => ids.Contains(v.VariantEntryId)))).ToLookup(v => v.VariantEntryId);
        //two queries, so each uses an index
        var variants = (await AsyncExtensions.ToListAsync(Variants.Where(v => ids.Contains(v.LinkedEntryId!.Value))))
            .Concat(await AsyncExtensions.ToListAsync(Variants.Where(v => ids.Contains(EntryQueryHelpers.QueryMainSense(v)!.EntryId))))
            .ToLookup(v => v.MainEntryId);
        foreach (var entry in entries)
        {
            entry.Senses = [..senses[entry.Id]];
            entry.Components = [..components[entry.Id]];
            entry.ComplexForms = [..complexForms[entry.Id]];
            entry.VariantOf = [..variantOf[entry.Id]];
            entry.Variants = [..variants[entry.Id]];
        }
    }

    public async Task<EntryContents> GetContents(params Guid[] entryIds)
    {
        // Also the variants that are hidden, because they point at a sense of their own
        var allVariants = dbContext.Variants;
        return await dbContext.Database.InReadTransaction(async () =>
        {
            var senses = await AsyncExtensions.ToArrayAsync(dbContext.Senses.ToLinqToDB().Where(s => entryIds.Contains(s.EntryId)));
            var senseIds = senses.Select(s => s.Id).ToArray();
            Guid[] ids = [.. entryIds, .. senseIds];
            return new EntryContents(
                await AsyncExtensions.ToArrayAsync(Entries.Where(e => entryIds.Contains(e.Id))),
                senses,
                await AsyncExtensions.ToArrayAsync(dbContext.ExampleSentences.ToLinqToDB().Where(e => senseIds.Contains(e.SenseId))),
                await AsyncExtensions.ToArrayAsync(dbContext.ComplexFormComponents.ToLinqToDB().Where(c =>
                    entryIds.Contains(c.ComplexFormEntryId) || entryIds.Contains(c.ComponentEntryId) || senseIds.Contains(c.ComponentSenseId!.Value))),
                await AsyncExtensions.ToArrayAsync(allVariants.Where(v =>
                    entryIds.Contains(v.VariantEntryId) || entryIds.Contains(v.LinkedEntryId!.Value) || senseIds.Contains(v.MainSenseId!.Value))),
                await AsyncExtensions.ToArrayAsync(dbContext.CommentThreads.ToLinqToDB().Where(t => ids.Contains(t.SubjectId))));
        });
    }

    public async Task<Guid[]> GetThreadIds(IReadOnlyCollection<Guid> subjectIds) =>
        await AsyncExtensions.ToArrayAsync(dbContext.CommentThreads.ToLinqToDB().Where(t => subjectIds.Contains(t.SubjectId)).Select(t => t.Id));

    public async Task<Guid[]> GetEntryAndSenseIds() => await AsyncExtensions.ToArrayAsync(
        dbContext.Entries.ToLinqToDB().Select(e => e.Id).Concat(dbContext.Senses.ToLinqToDB().Select(s => s.Id)));

    public async Task<Guid[]> GetComponentIdsOfSenses(IReadOnlyCollection<Guid> senseIds) =>
        await AsyncExtensions.ToArrayAsync(ComplexFormComponents.Where(c => senseIds.Contains(c.ComponentSenseId!.Value)).Select(c => c.Id));

    /// <summary>The entries or senses that were ever merged into this one</summary>
    public async Task<Guid[]> GetMergedInto(Guid id) =>
        (await EntityFrameworkQueryableExtensions.ToArrayAsync(dbContext.Set<ChangeEntity<IChange>>().Where(c => c.EntityId == id)))
        .Select(c => c.Change switch
        {
            TakeMergedChange<Entry> entry => entry.FromId,
            TakeMergedChange<Sense> sense => sense.FromId,
            _ => (Guid?)null
        }).OfType<Guid>().Distinct().ToArray();

    /// <summary>
    /// The semantic domains, publications and complex form types that somebody gave to this entry or sense and nobody took away later.
    /// What a merge brought isn't one of them. Of an add that hasn't arrived on this device yet, nothing is known.
    /// </summary>
    public async Task<HashSet<Guid>> GetGivenIds(Guid id)
    {
        var changes = await EntityFrameworkQueryableExtensions.ToArrayAsync(
            from change in dbContext.Set<ChangeEntity<IChange>>()
            join commit in dbContext.Set<SIL.Harmony.Commit>() on change.CommitId equals commit.Id
            where change.EntityId == id
            select new { change.Change, change.Index, commit.HybridDateTime.DateTime, commit.HybridDateTime.Counter, commit.Id });
        HashSet<Guid> given = [];
        foreach (var change in changes.OrderBy(c => c.DateTime).ThenBy(c => c.Counter).ThenBy(c => c.Id).ThenBy(c => c.Index))
        {
            switch (change.Change)
            {
                case CreateSenseChange create: given.UnionWith(create.SemanticDomains?.Select(d => d.Id) ?? []); break;
                case AddSemanticDomainChange add: given.Add(add.SemanticDomain.Id); break;
                case AddPublicationChange add: given.Add(add.Publication.Id); break;
                case AddComplexFormTypeChange add: given.Add(add.ComplexFormType.Id); break;
                case RemoveSemanticDomainChange remove: given.Remove(remove.SemanticDomainId); break;
                case RemovePublicationChange remove: given.Remove(remove.PublicationId); break;
                case RemoveComplexFormTypeChange remove: given.Remove(remove.ComplexFormTypeId); break;
                case ReplaceSemanticDomainChange replace: given.Remove(replace.OldSemanticDomainId); given.Add(replace.SemanticDomain.Id); break;
                case ReplacePublicationChange replace: given.Remove(replace.OldPublicationId); given.Add(replace.NewPublication.Id); break;
            }
        }
        return given;
    }

    public async Task<Guid[]> GetChangedIds(Guid commitId) =>
        await EntityFrameworkQueryableExtensions.ToArrayAsync(
            dbContext.Set<ChangeEntity<IChange>>().Where(c => c.CommitId == commitId).Select(c => c.EntityId).Distinct());

    public async Task<Guid[]> GetCustomFieldsSetBy(Guid commitId, Guid entityId) =>
        [.. (await EntityFrameworkQueryableExtensions.ToArrayAsync(dbContext.Set<ChangeEntity<IChange>>().Where(c => c.CommitId == commitId && c.EntityId == entityId)))
            .Select(c => c.Change).OfType<ISetCustomFieldTextChange>().Select(c => c.FieldId).Distinct()];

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
