using Humanizer;
using LcmCrdt.Changes;
using Microsoft.Extensions.Options;
using SIL.Harmony;
using SIL.Harmony.Changes;
using SIL.Harmony.Config;
using SIL.Harmony.Core;
using SIL.Harmony.Db;
using LcmCrdt.Changes;
using LcmCrdt.Changes.Entries;
using LcmCrdt.Changes.Merging;
using LcmCrdt.Merging;
using LcmCrdt.Utils;
using LinqToDB;
using LinqToDB.EntityFrameworkCore;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using MiniLcm.Exceptions;
using LinqToDB.Async;
using SIL.Harmony.Entities;

namespace LcmCrdt;

public record ActivityAuthor(string? AuthorId, string? AuthorName, int CommitCount, DateTimeOffset FirstCommitDate);

public record ActivityChangeType(string Key, string Label, int CommitCount);

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum ActivitySort
{
    NewestFirst = 0,
    OldestFirst = 1,
    SyncedNewestFirst = 2,
    SyncedOldestFirst = 3,
}

public record ActivityQuery(
    string[]? AuthorFilterKeys = null,
    string[]? ChangeTypeKeys = null,
    ActivitySort Sort = ActivitySort.NewestFirst);

public static class ActivityFilterKeys
{
    public const string UnknownAuthor = "__unknown__";
    public const string AuthorNamePrefix = "name:";
}

/// <summary>
/// Resolved display info for one change, so the frontend can name what the change is about.
/// All parts are structured so the frontend composes (and localizes) the text. Unresolved parts are null.
/// <paramref name="Entry"/> is the entry the change ultimately belongs to (the entry itself, or the owner of a sense/example), for grouping a commit's changes;
/// <paramref name="Sense"/> is set only when the subject is a sense or an example (its parent sense);
/// <paramref name="ObjectName"/> names a subject that isn't an entry (part of speech, semantic domain, publication, etc.);
/// <paramref name="Target"/> is a referenced item named only by id (e.g. the assigned part of speech), what this was merged into, or the entry that a sense was moved out of;
/// <paramref name="HadNoEffect"/> is true for a merge, its undo or a new link that left everything as it was, because of what somebody else did meanwhile;
/// <paramref name="KeptFrom"/> is the merged entry because of which <see cref="LateEditsOfMerged"/> made this change by itself, if it is known which one.
/// </summary>
public record ActivityChangeInfo(
    ActivityEntryName? Entry,
    ActivitySenseName? Sense = null,
    string? ObjectName = null,
    ActivityTarget? Target = null,
    bool? HadNoEffect = null,
    ActivityEntryName? KeptFrom = null);

/// <param name="Headword">Without the homograph subscript. Null when unresolvable (then <paramref name="HomographNumber"/> is 0).</param>
public record ActivityEntryName(Guid Id, string? Headword, int HomographNumber);

/// <param name="Label">Gloss, else a definition snippet, else null.</param>
/// <param name="Number">1-based current position, only when the entry currently has more than one sense. Null for a deleted sense.</param>
public record ActivitySenseName(string? Label, int? Number);

/// <param name="HomographNumber">Greater than 0 only when the target names an entry (component links).</param>
public record ActivityTarget(string Text, int HomographNumber = 0);

public record ActivityChange(ChangeEntity<IChange> Entity, ActivityChangeInfo Info);

public record ProjectActivity(
    Guid CommitId,
    DateTimeOffset Timestamp,
    IReadOnlyList<ActivityChange> Changes,
    CommitMetadata Metadata)
{
    public string ChangeName => HistoryService.ChangesNameHelper(Changes);
}

/// <summary>The query-shaped activity row, before <see cref="ActivityChangeInfoResolver"/> turns it into a <see cref="ProjectActivity"/>.</summary>
internal record UnresolvedActivity(
    Guid CommitId,
    DateTimeOffset Timestamp,
    List<ChangeEntity<IChange>> Changes,
    CommitMetadata Metadata);

public record ChangeContext(
    Guid CommitId,
    int ChangeIndex,
    string ChangeName,
    IObjectWithId? Snapshot,
    IObjectWithId? PreviousSnapshot,
    ICollection<Entry> AffectedEntries,
    IObjectWithId? CurrentSnapshot = null)
{
    public ChangeContext(ChangeEntity<IChange> change, IObjectWithId? snapshot, IObjectWithId? previousSnapshot, ICollection<Entry> affectedEntries, IObjectWithId? currentSnapshot = null)
        : this(change.CommitId, change.Index, HistoryService.ChangeNameHelper(change.Change), snapshot, previousSnapshot, affectedEntries, currentSnapshot)
    {
    }
    /// <summary>What else the change did, each like a change of its own: see <see cref="MergeOutcomes.GetOthers"/>. Null if nothing</summary>
    public ChangeContext[]? Others { get; init; }
    /// <inheritdoc cref="ActivityChangeInfo"/>
    public bool? HadNoEffect { get; init; }
    public string EntityType => (Snapshot ?? PreviousSnapshot)?.GetType().Name ?? "Unknown";
}

public record HistoryLineItem(
    Guid CommitId,
    CommitMetadata Metadata,
    Guid EntityId,
    DateTimeOffset Timestamp,
    Guid? SnapshotId,
    int changeIndex,
    ChangeEntity<IChange> change,
    string ChangeName,
    IObjectWithId? Entity)
{
    public HistoryLineItem(
        Commit commit,
        Guid entityId,
        DateTimeOffset timestamp,
        Guid? snapshotId,
        int changeIndex,
        ChangeEntity<IChange> change,
        IObjectBase? entity) : this(commit.Id,
        commit.Metadata,
        entityId,
        timestamp,
        snapshotId,
        changeIndex,
        change,
        HistoryService.ChangeNameHelper(change.Change),
        (IObjectWithId?)entity?.DbObject)
    {
    }
}

public class HistoryService(DataModel dataModel, Microsoft.EntityFrameworkCore.IDbContextFactory<LcmCrdtDbContext> dbContextFactory, IMiniLcmApi miniLcmApi, IOptions<HarmonyConfig> harmonyConfig)
{

    public async Task<ActivityAuthor[]> ListActivityAuthors()
    {
        await using ICrdtDbContext dbContext = await dbContextFactory.CreateDbContextAsync();
        var authors = await dbContext.Commits
            .GroupBy(c => new
            {
                AuthorId = Json.Value(c.Metadata, m => m.AuthorId),
                AuthorName = Json.Value(c.Metadata, m => m.AuthorName),
            })
            .Select(g => new ActivityAuthor(g.Key.AuthorId, g.Key.AuthorName, g.Count(), g.Min(c => c.HybridDateTime.DateTime)))
            .ToListAsyncLinqToDB();
        return [.. authors.OrderBy(a => a.AuthorName ?? "").ThenBy(a => a.AuthorId ?? "")];
    }

    public async Task<ActivityChangeType[]> ListActivityChangeTypes()
    {
        await using ICrdtDbContext dbContext = await dbContextFactory.CreateDbContextAsync();
        var changeCounts = await dbContext.Set<ChangeEntity<IChange>>()
            .GroupBy(c => new
            {
                ChangeTypeKey = Sql.Expr<string>("json_extract({0}, '$.\"$type\"')", c.Change)
            })
            .Select(g => new KeyValuePair<string, int>(g.Key.ChangeTypeKey, g.Count()))
            .ToDictionaryAsyncLinqToDB(p => p.Key, p => p.Value);

        var registeredTypes = harmonyConfig.Value.ChangeTypes
            .Select(c => new ActivityChangeType(
                c.Discriminator,
                ChangeTypeLabel(c.Type),
                changeCounts.GetValueOrDefault(c.Discriminator)))
            .Where(t => t.CommitCount > 0)
            .OrderBy(t => t.Label)
            .ToArray();

        return registeredTypes;
    }

    // Returns a materialized page rather than streaming: ActivityChangeInfoResolver batch-loads labels
    // across all changes in the page at once.
    public async Task<ProjectActivity[]> ProjectActivity(int skip = 0, int take = 100, ActivityQuery? query = null)
    {
        query ??= new ActivityQuery();
        await using ICrdtDbContext dbContext = await dbContextFactory.CreateDbContextAsync();
        var commits = ApplyActivityFilters(dbContext.Commits, query);
        commits = ApplyActivitySort(commits, query.Sort);
        var queryable =
            from commit in commits.Skip(skip).Take(take)
            select new UnresolvedActivity(commit.Id,
                commit.HybridDateTime.DateTime,
                commit.ChangeEntities.ToList(),
                commit.Metadata);

        var activities = await queryable.ToLinqToDB().ToArrayAsyncLinqToDB();
        var writingSystems = await miniLcmApi.GetWritingSystems();
        var resolved = await ActivityChangeInfoResolver.ResolveAsync(dbContext, activities, writingSystems, await KeptFrom(activities), await MovedFrom(activities));
        // An import adds thousands of links in a few commits. Those that are still there need no look at the history
        var linkIds = resolved.SelectMany(a => a.Changes).Where(c => IsNewLink(c.Entity)).Select(c => c.Entity.EntityId).ToHashSet();
        HashSet<Guid> liveLinks = linkIds.Count == 0 ? [] :
        [
            .. await dbContext.Set<Variant>().Where(v => linkIds.Contains(v.Id)).Select(v => v.Id).ToArrayAsyncLinqToDB(),
            .. await dbContext.Set<ComplexFormComponent>().Where(c => linkIds.Contains(c.Id)).Select(c => c.Id).ToArrayAsyncLinqToDB(),
        ];
        return await Task.WhenAll(resolved.Select(async activity => activity with { Changes = await Task.WhenAll(activity.Changes.Select(WithOutcome)) }));

        async Task<ActivityChange> WithOutcome(ActivityChange change) =>
            !(IsNewLink(change.Entity) && liveLinks.Contains(change.Entity.EntityId))
            && await MergeOutcomes.HadNoEffect(dataModel, change.Entity) ? change with { Info = change.Info with { HadNoEffect = true } } : change;

        static bool IsNewLink(ChangeEntity<IChange> change) => change.Change is AddVariantChange or AddEntryComponentChange;
    }

    private const int MaxMovesToName = 100;

    /// <summary>The entry that each moved sense was in before. Each takes a look at the history, so a sync that moved very many only names the first.</summary>
    private async Task<Dictionary<(Guid CommitId, Guid EntityId), Guid>> MovedFrom(IEnumerable<UnresolvedActivity> activities)
    {
        Dictionary<(Guid, Guid), Guid> movedFrom = [];
        foreach (var (commitId, move) in activities.SelectMany(a => a.Changes, (a, c) => (a.CommitId, Move: c.Change as MoveSenseToEntryChange))
            .Where(m => m.Move is not null).Take(MaxMovesToName))
        {
            if (await dataModel.GetBeforeCommit<Sense>(commitId, move!.EntityId) is { EntryId: var entryId } && entryId != move.EntryId)
                movedFrom[(commitId, move.EntityId)] = entryId;
        }
        return movedFrom;
    }

    /// <summary>
    /// By commit and what it edited: the entry whose merge was the reason for a commit of <see cref="LateEditsOfMerged"/>.
    /// Nothing where the remaining one got its own text back beside that of another, and several had been merged: nobody knows which one that was.
    /// </summary>
    private async Task<Dictionary<(Guid CommitId, Guid EntityId), Guid>> KeptFrom(IEnumerable<UnresolvedActivity> activities)
    {
        Dictionary<(Guid, Guid), Guid> keptFrom = [];
        foreach (var activity in activities.Where(a => a.Metadata[CommitHelpers.TakenAlongProp] is not null))
        foreach (var entityId in activity.Changes.Select(c => c.EntityId).Distinct())
        {
            if (await dataModel.GetAtCommit<object>(activity.CommitId, entityId) is not IMergeable { MergedHere: { } mergedHere } into) continue;
            var fromId = activity.Metadata.TakenAlongFrom();
            if (fromId == entityId) fromId = null;
            if ((fromId ?? (mergedHere is [var only] ? only : null)) is not { } mergedId) continue;
            if (into is Entry) keptFrom[(activity.CommitId, entityId)] = mergedId;
            // A sense can also be combined with another one of the same entry
            else if (into is Sense sense && (await dataModel.GetLatest<Sense>(mergedId))?.EntryId is { } entryId && entryId != sense.EntryId) keptFrom[(activity.CommitId, entityId)] = entryId;
        }
        return keptFrom;
    }

    private static IQueryable<Commit> ApplyActivityFilters(IQueryable<Commit> commits, ActivityQuery query)
    {
        if (query.AuthorFilterKeys is { Length: 0 })
        {
            return commits.ToLinqToDB().Where(_ => false);
        }

        if (query.AuthorFilterKeys is { Length: > 0 })
        {
            var authorIds = new List<string>();
            var authorNames = new List<string>();
            var includeUnknown = false;
            foreach (var key in query.AuthorFilterKeys)
            {
                if (key == ActivityFilterKeys.UnknownAuthor)
                    includeUnknown = true;
                else if (key.StartsWith(ActivityFilterKeys.AuthorNamePrefix, StringComparison.Ordinal))
                    authorNames.Add(key[ActivityFilterKeys.AuthorNamePrefix.Length..]);
                else
                    authorIds.Add(key);
            }

            commits = commits.ToLinqToDB().Where(c =>
                (includeUnknown
                 && (Json.Value(c.Metadata, m => m.AuthorId) ?? "") == ""
                 && (Json.Value(c.Metadata, m => m.AuthorName) ?? "") == "")
                || authorIds.Contains(Json.Value(c.Metadata, m => m.AuthorId) ?? "")
                || authorNames.Contains(Json.Value(c.Metadata, m => m.AuthorName) ?? ""));
        }

        if (query.ChangeTypeKeys is { Length: 0 })
        {
            return commits.ToLinqToDB().Where(_ => false);
        }

        if (query.ChangeTypeKeys is { Length: > 0 })
        {
            var changeTypeKeys = query.ChangeTypeKeys;
            commits = commits.ToLinqToDB().Where(c => c.ChangeEntities
                .Any(ce => changeTypeKeys.Contains(Sql.Expr<string>("json_extract({0}, '$.\"$type\"')", ce.Change)))
            );
        }

        return commits;
    }

    private static IQueryable<Commit> ApplyActivitySort(IQueryable<Commit> commits, ActivitySort sort)
    {
        return sort switch
        {
            ActivitySort.OldestFirst => commits.DefaultOrder(),
            ActivitySort.SyncedNewestFirst => commits.ToLinqToDB()
                .OrderByDescending(c => Sql.Expr<int>(
                    "CASE WHEN json_extract({0}, '$.ExtraMetadata.SyncDate') IS NULL THEN 1 ELSE 0 END", c.Metadata))
                .ThenByDescending(c => Sql.Expr<string>(
                    "json_extract({0}, '$.ExtraMetadata.SyncDate')", c.Metadata))
                .ThenByDescending(c => c.HybridDateTime.DateTime)
                .ThenByDescending(c => c.HybridDateTime.Counter)
                .ThenByDescending(c => c.Id),
            ActivitySort.SyncedOldestFirst => commits.ToLinqToDB()
                .OrderBy(c => Sql.Expr<int>(
                    "CASE WHEN json_extract({0}, '$.ExtraMetadata.SyncDate') IS NULL THEN 1 ELSE 0 END", c.Metadata))
                .ThenBy(c => Sql.Expr<string>(
                    "json_extract({0}, '$.ExtraMetadata.SyncDate')", c.Metadata))
                .ThenBy(c => c.HybridDateTime.DateTime)
                .ThenBy(c => c.HybridDateTime.Counter)
                .ThenBy(c => c.Id),
            _ => commits.DefaultOrderDescending(),
        };
    }

    public static string ChangeTypeLabel(Type changeType)
    {
        if (changeType.IsGenericType && changeType.Name.Contains("JsonPatch", StringComparison.Ordinal))
            return $"Edit{changeType.GetGenericArguments()[0].Name}".Humanize();
        if (changeType.IsGenericType && changeType.GetGenericTypeDefinition() == typeof(DeleteChange<>))
            return $"Delete{changeType.GetGenericArguments()[0].Name}".Humanize();
        if (changeType.IsGenericType && changeType.GetGenericTypeDefinition() == typeof(DeleteWithMergedChange<>))
            return $"Delete{changeType.GetGenericArguments()[0].Name}WithWhatWasMergedIntoIt".Humanize();
        if (changeType.IsGenericType && changeType.GetGenericTypeDefinition() == typeof(MergeChange<>))
            return $"Merge{changeType.GetGenericArguments()[0].Name}".Humanize();
        if (changeType.IsGenericType && changeType.GetGenericTypeDefinition() == typeof(UndoMergeChange<>))
            return $"UndoMergeOf{changeType.GetGenericArguments()[0].Name}".Humanize();
        if (changeType.IsGenericType && changeType.Name.StartsWith("SetOrderChange", StringComparison.Ordinal))
            return $"Reorder{changeType.GetGenericArguments()[0].Name}".Humanize();
        if (changeType.IsGenericType && changeType.GetGenericTypeDefinition() == typeof(SetCustomFieldTextChange<>))
            return $"Edit{changeType.GetGenericArguments()[0].Name}CustomField".Humanize();
        var changeName = changeType.Name.Humanize();
        return Regex.Replace(changeName, " Change$", "", RegexOptions.IgnoreCase);
    }

    public async Task<ObjectSnapshot?> GetSnapshot(Guid snapshotId)
    {
        await using ICrdtDbContext dbContext = await dbContextFactory.CreateDbContextAsync();
        return await dbContext.Snapshots.SingleOrDefaultAsync(s => s.Id == snapshotId);
    }

    public async Task<IObjectWithId> GetObject(Guid commitId, Guid entityId)
    {
        return await dataModel.GetAtCommit<IObjectWithId>(commitId, entityId);
    }

    public async Task<IObjectWithId> GetObject(DateTime timestamp, Guid entityId)
    {
        //todo requires the timestamp to be exact, otherwise the change made on that timestamp will not be included
        //consider using a commitId and looking up the timestamp, but then we should be exact to the commit which we aren't right now.
        return await dataModel.GetAtTime<IObjectWithId>(new DateTimeOffset(timestamp), entityId);
    }

    public async IAsyncEnumerable<HistoryLineItem> GetHistory(Guid entityId)
    {
        await using ICrdtDbContext dbContext = await dbContextFactory.CreateDbContextAsync();
        var changeEntities = dbContext.Set<ChangeEntity<IChange>>();
        var mergedInto = entityId.ToString();
        var query =
            from commit in dbContext.Commits.DefaultOrder()
            from snapshot in dbContext.Snapshots.LeftJoin(
                s => s.CommitId == commit.Id && s.EntityId == entityId)
            // not what only a change of something else did to it, e.g. a link whose sense moved
            from change in changeEntities.InnerJoin(c =>
                c.CommitId == commit.Id && (c.EntityId == entityId
                    // The history of the one that stays is where people look for a merge and its undo, which are changes of the one that goes
                    || Sql.Expr<string>("json_extract({0}, '$.IntoId')", c.Change) == mergedInto
                    // The merge of two entries combines senses too
                    || Sql.Expr<int>("instr(json_extract({0}, '$.CombinedSenses'), {1})", c.Change, mergedInto) > 0))
            select new HistoryLineItem(commit,
                entityId,
                commit.HybridDateTime.DateTime,
                snapshot.Id,
                change.Index,
                change,
                snapshot.Entity);
        await foreach (var historyLineItem in query.ToLinqToDB().AsAsyncEnumerable())
        {
            yield return historyLineItem;
        }
    }

    /// <summary>
    /// The entries that somebody merged with these, or with those, either way round. Also when that did nothing or was undone
    /// </summary>
    public async Task<HashSet<Guid>> GetEntriesMergedWith(IEnumerable<Guid> entryIds)
    {
        await using ICrdtDbContext dbContext = await dbContextFactory.CreateDbContextAsync();
        var merges = (await dbContext.Set<ChangeEntity<IChange>>()
                .Where(c => Sql.Expr<string>("json_extract({0}, '$.\"$type\"')", c.Change) == MergeChange<Entry>.TypeName)
                .Select(c => c.Change)
                .ToArrayAsyncLinqToDB())
            .OfType<MergeChange<Entry>>()
            .SelectMany(m => new[] { (From: m.EntityId, To: m.IntoId), (From: m.IntoId, To: m.EntityId) })
            .ToLookup(m => m.From, m => m.To);
        var ids = entryIds.ToHashSet();
        var found = new HashSet<Guid>();
        for (var next = new Stack<Guid>(ids); next.TryPop(out var id);)
        {
            foreach (var other in merges[id])
            {
                if (found.Add(other)) next.Push(other);
            }
        }
        found.ExceptWith(ids);
        return found;
    }

    public async Task<ChangeContext> LoadChangeContext(Guid commitId, int changeIndex)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync();
        ICrdtDbContext crdtDbContext = dbContext;
        var change = await crdtDbContext.Commits
            .Where(c => c.Id == commitId)
            .SelectMany(c => c.ChangeEntities)
            .Where(ce => ce.Index == changeIndex)
            .FirstOrDefaultAsync()
            ?? throw new InvalidOperationException($"Change {changeIndex} not found in commit {commitId}");

        // Opaque create: no snapshot, the entity was never materialized here. Opaque edit: the snapshot
        // predates the change being viewed, so it would mislead. Show nothing for both.
        if (change.Change is OpaqueChange)
            return new ChangeContext(change, null, null, []);

        // These branches are independent read-only lookups that each open their own
        // DbContext (via the repository factories), so run them concurrently.
        // Both reads resume from Harmony's nearest snapshot checkpoint, which it keeps at most
        // HarmonyConfig.MaxChangesBetweenSnapshotCheckpoints changes apart, so a pruned snapshot costs a short replay,
        // not one from the entity's last snapshot. A database written before checkpoints has none until its first new
        // commit (local or synced) regenerates its snapshots; until then these replay from the first commit.
        var snapshotTask = ResolveSnapshot(async () => await FindAtCommit(commitId, change.EntityId));
        // null when the entity didn't exist before this commit
        var previousSnapshotTask = ResolveSnapshot(async () => await dataModel.GetBeforeCommit<object>(commitId, change.EntityId));
        // the entity's latest state; a deleted entity comes back with DeletedAt set
        var currentSnapshotTask = ResolveSnapshot(async () => await dataModel.GetLatest<object>(change.EntityId));
        // A link to a sense that moved into the linking entry names it twice
        var affectedEntriesTask = GetAffectedEntryIds(change).Distinct()
            .Select(async (Guid entryId, CancellationToken _) => await GetCurrentOrLatestEntry(entryId))
            .OfType<Entry>()
            .ToArrayAsync()
            .AsTask();

        await Task.WhenAll(snapshotTask, previousSnapshotTask, currentSnapshotTask, affectedEntriesTask);

        var context = new ChangeContext(change, await snapshotTask, await previousSnapshotTask, await affectedEntriesTask, await currentSnapshotTask);
        if (await MergeOutcomes.HadNoEffect(dataModel, change)) return context with { HadNoEffect = true };
        var otherIds = await MergeOutcomes.GetOthers(dataModel, change);
        if (otherIds.Length == 0) return context;
        var others = new List<ChangeContext>();
        await using var model = await dataModel.OpenAtCommit(commitId);
        foreach (var id in otherIds)
        {
            // It can be missing there, when the clock of the device that created it was ahead
            if ((await model.GetSnapshot(id))?.Entity.DbObject is not IObjectWithId after) continue;
            var before = await dataModel.GetBeforeCommit<object>(commitId, id) as IObjectWithId;
            // Combined with one that says the same
            if (after is Sense sense && before is Sense senseBefore && MergeOutcomes.HasSameContent(senseBefore, sense)) continue;
            await ResolveSensePartOfSpeech(after);
            await ResolveSensePartOfSpeech(before);
            var entries = await OwningEntryId(after.GetType(), id) is { } entryId && await GetCurrentOrLatestEntry(entryId) is { } owner ? new[] { owner } : [];
            others.Add(new ChangeContext(change, after, before, entries));
        }
        return others.Count == 0 ? context : context with { Others = [.. others] };
    }

    /// <summary>Null when it wasn't there: an edit can be older than the create, or here before it, see MissingEntityHandling in <see cref="LcmCrdtKernel"/></summary>
    private async Task<object?> FindAtCommit(Guid commitId, Guid entityId)
    {
        await using var model = await dataModel.OpenAtCommit(commitId);
        return (await model.GetSnapshot(entityId))?.Entity.DbObject;
    }

    // Some entity types like RemoteResource don't implement IObjectWithId, so cast safely.
    private async Task<IObjectWithId?> ResolveSnapshot(Func<Task<object?>> fetch)
    {
        var snapshot = await fetch() as IObjectWithId;
        await ResolveSensePartOfSpeech(snapshot);
        return snapshot;
    }

    // Older sense snapshots didn't store the part-of-speech object, only its id; resolve it so previews can show a label.
    private async Task ResolveSensePartOfSpeech(IObjectWithId? snapshot)
    {
        if (snapshot is Sense sense && sense.PartOfSpeechId != sense.PartOfSpeech?.Id)
        {
            sense.PartOfSpeech = sense.PartOfSpeechId.HasValue
                ? await dataModel.GetLatest<PartOfSpeech>(sense.PartOfSpeechId.Value)
                : null;
        }
    }

    /// <summary>Null when an edit arrived before the create</summary>
    private async Task<Entry?> GetCurrentOrLatestEntry(Guid entryId)
    {
        var entry = await miniLcmApi.GetEntry(entryId);
        if (entry is not null)
        {
            return entry;
        }

        // it was presumably deleted, so we'll fall back to the latest snapshot
        // (which does not include senses or any other references)
        return await dataModel.GetLatest<Entry>(entryId);
    }

    private async IAsyncEnumerable<Guid> GetAffectedEntryIds(ChangeEntity<IChange> changeEntity)
    {
        if (changeEntity.Change.EntityType == typeof(ComplexFormComponent))
        {
            var cfc = await dataModel.GetLatest<ComplexFormComponent>(changeEntity.EntityId)
                ?? throw NotFoundException.ForType<ComplexFormComponent>(changeEntity.EntityId);
            yield return cfc.ComplexFormEntryId;
            yield return cfc.ComponentEntryId;
        }
        else if (changeEntity.Change.EntityType == typeof(Variant))
        {
            var variant = await dataModel.GetLatest<Variant>(changeEntity.EntityId)
                ?? throw NotFoundException.ForType<Variant>(changeEntity.EntityId);
            yield return variant.VariantEntryId;
            yield return variant.MainEntryId;
        }
        else if (await OwningEntryId(changeEntity.Change.EntityType, changeEntity.EntityId) is { } entryId)
        {
            yield return entryId;
        }
    }

    // Must agree with ActivityChangeInfoResolver's Entry, which the activity list shows for the same change.
    private async Task<Guid?> OwningEntryId(Type? entityType, Guid entityId)
    {
        if (entityType == typeof(Entry)) return entityId;
        if (entityType == typeof(Sense))
        {
            var sense = await dataModel.GetLatest<Sense>(entityId) ?? throw NotFoundException.ForType<Sense>(entityId);
            return sense.EntryId;
        }
        if (entityType == typeof(ExampleSentence))
        {
            var example = await dataModel.GetLatest<ExampleSentence>(entityId) ?? throw NotFoundException.ForType<ExampleSentence>(entityId);
            return await OwningEntryId(typeof(Sense), example.SenseId);
        }
        if (entityType == typeof(CommentThread))
        {
            var thread = await dataModel.GetLatest<CommentThread>(entityId) ?? throw NotFoundException.ForType<CommentThread>(entityId);
            return thread.SubjectType switch
            {
                SubjectType.Entry => await OwningEntryId(typeof(Entry), thread.SubjectId),
                SubjectType.Sense => await OwningEntryId(typeof(Sense), thread.SubjectId),
                SubjectType.ExampleSentence => await OwningEntryId(typeof(ExampleSentence), thread.SubjectId),
                _ => null,
            };
        }
        if (entityType == typeof(UserComment))
        {
            var comment = await dataModel.GetLatest<UserComment>(entityId) ?? throw NotFoundException.ForType<UserComment>(entityId);
            return await OwningEntryId(typeof(CommentThread), comment.CommentThreadId);
        }
        return null;
    }

    public static string ChangesNameHelper(IReadOnlyList<ActivityChange> changes)
    {
        return changes switch
        {
            { Count: 0 } => "No changes",
            { Count: 1 } => ChangeNameHelper(changes[0].Entity.Change),
            { Count: > 10 } => $"{changes.Count} changes",
            { Count: var count } => $"{ChangeNameHelper(changes[0].Entity.Change)} (+{count - 1} other change{(count > 2 ? "s" : "")})",
        };
    }

    public static string ChangeNameHelper(IChange change)
    {
        // OpaqueChange is an unregistered change type (its EntityType is null), so we can't name it meaningfully.
        if (change is OpaqueChange) return "Unknown";
        var type = change.GetType();
        //todo call JsonPatchChange.Summarize() instead of this
        if (type.Name.Contains("JsonPatch")) return $"Edit{change.EntityType?.Name}".Humanize();
        else if (type.Name.StartsWith("DeleteChange`")) return $"Delete{change.EntityType?.Name}".Humanize();
        else if (type.Name.StartsWith("DeleteWithMergedChange`")) return $"Delete{change.EntityType?.Name}WithWhatWasMergedIntoIt".Humanize();
        else if (type.Name.StartsWith("SetOrderChange`")) return $"Reorder{change.EntityType?.Name}".Humanize();
        else if (change is ISetCustomFieldTextChange) return $"Edit{change.EntityType?.Name}CustomField".Humanize();
        else if (type.Name.StartsWith("MergeChange`")) return $"Merge{change.EntityType?.Name}".Humanize();
        else if (type.Name.StartsWith("UndoMergeChange`")) return $"UndoMergeOf{change.EntityType?.Name}".Humanize();
        var changeName = type.Name.Humanize();
        return Regex.Replace(changeName, " Change$", "", RegexOptions.IgnoreCase);
    }
}
