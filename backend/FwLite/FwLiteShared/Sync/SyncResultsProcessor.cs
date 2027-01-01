using FwLiteShared.Events;
using LcmCrdt;
using LcmCrdt.Changes;
using LcmCrdt.Changes.Comments;
using LcmCrdt.Changes.Merging;
using LcmCrdt.Data;
using LcmCrdt.Merging;
using Microsoft.Extensions.Logging;
using MiniLcm.Models;
using SIL.Harmony;
using SIL.Harmony.Changes;

namespace FwLiteShared.Sync;

/// <summary>
/// What every sync does with the commits it received, whichever remote they came from (Lexbox, a local sync
/// host, or a joiner): mark incoming user comments unread and tell the UI which entries changed.
/// </summary>
public class SyncResultsProcessor(
    DataModel dataModel,
    HistoryService historyService,
    CurrentProjectService currentProjectService,
    CurrentAuthorService currentAuthorService,
    ProjectEventBus changeEventBus,
    LocalCommentReadStatusService commentReadStatusService,
    LateEditsOfMerged lateEditsOfMerged,
    ILogger<SyncResultsProcessor> logger)
{
    /// <summary>
    /// Writes what somebody typed in a merged word into the word it was merged into, see <see cref="LateEditsOfMerged"/>, and tells the user.
    /// Syncs again if there was anything, and looks again at what that brought.
    /// </summary>
    /// <returns>what all syncs did; not synced if something couldn't be sent</returns>
    public async Task<SyncResults> TakeLateEditsAlong(ISyncable remote, SyncResults syncResults, bool isLexbox = false)
    {
        var latest = syncResults;
        // Every round needs another merge that arrives during the sync before it
        for (var round = 0; round < 3; round++)
        {
            var late = new LateEditsTaken([], []);
            try
            {
                late = await lateEditsOfMerged.TakeAlong(latest.MissingFromLocal, latest.MissingFromRemote, withUndated: isLexbox && round == 0);
                if (late.Edits.Length > 0) changeEventBus.PublishEvent(currentProjectService.Project, new LateEditsOfMergedEvent(late.Edits));
                if (late.ChangedEntryIds.Length == 0) return syncResults;
                logger.LogInformation("Took late edits of merged entries along to {Count} entries", late.ChangedEntryIds.Length);
                changeEventBus.PublishEntriesChanged(currentProjectService.Project, late.ChangedEntryIds, []);
                latest = await dataModel.SyncWith(remote);
                syncResults = new SyncResults([.. syncResults.MissingFromLocal, .. latest.MissingFromLocal],
                    [.. syncResults.MissingFromRemote, .. latest.MissingFromRemote], latest.IsSynced);
                if (!latest.IsSynced) return syncResults;
            }
            catch (Exception e)
            {
                logger.LogError(e, "Failed to take late edits of merged entries along, continuing");
                return late.ChangedEntryIds.Length == 0 ? syncResults : syncResults with { IsSynced = false };
            }
        }
        return syncResults;
    }

    /// <summary>
    /// Tells the UI which entries changed, and whether any custom fields, user comments or comment threads did.
    /// </summary>
    public async Task SendNotifications(SyncResults syncResults)
    {
        // First, so that the UI knows the fields when it gets the texts in them
        SendCustomFieldNotifications(syncResults);
        await SendEntryNotifications(syncResults);
        SendCommentNotifications(syncResults);
    }

    private async Task SendEntryNotifications(SyncResults syncResults)
    {
        try
        {
            var deletedEntryIds = syncResults.MissingFromLocal
                .SelectMany(c => c.ChangeEntities, (_, change) => change.Change)
                .OfType<DeleteChange<Entry>>()
                .Select(c => c.EntityId)
                .ToHashSet();
            // A merge deletes the entry too, but does nothing in some cases, and can be undone in the same sync.
            // One that arrives can also turn one that was made here into nothing, and so can a delete. Nothing that arrives names those two entries.
            var merged = syncResults.MissingFromLocal
                .SelectMany(c => c.ChangeEntities, (_, change) => change.Change)
                .OfType<MergeChange<Entry>>()
                .ToArray();
            var affected = await historyService.GetEntriesMergedWith([.. merged.SelectMany(m => new[] { m.EntityId, m.IntoId }), .. deletedEntryIds]);
            affected.UnionWith(merged.SelectMany(m => new[] { m.EntityId, m.IntoId }));
            foreach (var entryId in affected.ToArray())
            {
                if ((await dataModel.GetLatest<Entry>(entryId))?.DeletedAt is null) continue;
                affected.Remove(entryId);
                if (merged.Any(m => m.EntityId == entryId)) deletedEntryIds.Add(entryId);
            }

            var changedEntryIds = new List<Guid>();
            await foreach (var entryId in syncResults.MissingFromLocal
                               .SelectMany(c => c.Snapshots, (commit, snapshot) => snapshot.Entity)
                               .ToAsyncEnumerable()
                               .SelectMany(e => GetEntryId(e.DbObject as IObjectWithId))
                               .Concat(syncResults.MissingFromLocal.ToAsyncEnumerable().SelectMany(MovedFromEntryIds))
                               .Concat(affected.Select(id => (Guid?)id).ToAsyncEnumerable())
                               .Distinct())
            {
                if (entryId is null || deletedEntryIds.Contains(entryId.Value)) continue;
                changedEntryIds.Add(entryId.Value);
            }

            // they belong to no single entry, so then the event can come without ids
            var reversalEntriesChanged = syncResults.MissingFromLocal.SelectMany(c => c.Snapshots).Any(s => s.Entity.DbObject is ReversalEntry);
            if (changedEntryIds.Count == 0 && deletedEntryIds.Count == 0 && !reversalEntriesChanged) return;
            changeEventBus.PublishEntriesChanged(currentProjectService.Project, [.. changedEntryIds], [.. deletedEntryIds]);
        }
        catch (Exception e)
        {
            logger.LogError(e, "Failed to send notifications, continuing");
        }
    }

    private void SendCustomFieldNotifications(SyncResults syncResults)
    {
        if (SyncResultsHaveCustomFieldChanges(syncResults))
            changeEventBus.PublishCustomFieldsChanged(currentProjectService.Project);
    }

    public static bool SyncResultsHaveCustomFieldChanges(SyncResults syncResults)
    {
        return syncResults.MissingFromLocal
            .SelectMany(c => c.ChangeEntities, (_, change) => change.Change)
            .Any(change => change.EntityType == typeof(CustomFieldDefinition));
    }

    private void SendCommentNotifications(SyncResults syncResults)
    {
        try
        {
            // Coarse: any synced comment/thread change (or one that shifted local unread status) is enough to
            // tell the frontend to re-query. Detection is pure over the pulled commits, so no DB hit or await.
            if (!SyncResultsHaveCommentChanges(syncResults)) return;
            changeEventBus.PublishCommentsChanged(currentProjectService.Project);
        }
        catch (Exception e)
        {
            logger.LogError(e, "Failed to send comment notifications, continuing");
        }
    }

    public static bool SyncResultsHaveCommentChanges(SyncResults syncResults)
    {
        return syncResults.MissingFromLocal
            .SelectMany(c => c.ChangeEntities, (_, change) => change.Change)
            .Any(change => change is CreateCommentThreadChange
                or CreateUserCommentChange
                or EditUserCommentChange
                or SetCommentThreadStatusChange
                or DeleteChange<UserComment>
                or DeleteChange<CommentThread>
                // these take comments along
                or MergeChange<Entry>
                or MergeChange<Sense>
                or UndoMergeChange<Entry>
                or UndoMergeChange<Sense>);
    }

    public async Task ApplyCommentReadStatus(SyncResults syncResults)
    {
        var currentUserId = currentAuthorService.GetCurrentAuthor().Id;
        await commentReadStatusService.MarkCommentsUnread(GetUnreadCommentsFromSyncResults(syncResults, currentUserId));
        var (deletedCommentIds, deletedThreadIds) = GetDeletedCommentsFromSyncResults(syncResults);
        await commentReadStatusService.RemoveUnreadComments(deletedCommentIds);
        foreach (var threadId in deletedThreadIds)
        {
            await commentReadStatusService.MarkThreadRead(threadId);
        }
    }

    public static IEnumerable<(Guid CommentId, Guid CommentThreadId)> GetUnreadCommentsFromSyncResults(SyncResults syncResults, string? currentUserId)
    {
        return syncResults.MissingFromLocal
            .SelectMany(c => c.ChangeEntities, (_, change) => change.Change)
            .OfType<CreateUserCommentChange>()
            //with no current user (not signed in) nothing is "ours", so every synced comment is unread
            .Where(change => currentUserId is null || change.AuthorId != currentUserId)
            .Select(change => (CommentId: change.EntityId, change.CommentThreadId));
    }

    public static (IEnumerable<Guid> CommentIds, IEnumerable<Guid> ThreadIds) GetDeletedCommentsFromSyncResults(
        SyncResults syncResults)
    {
        var changes = syncResults.MissingFromLocal
            .SelectMany(c => c.ChangeEntities, (_, change) => change.Change);
        var commentIds = changes.OfType<DeleteChange<UserComment>>().Select(change => change.EntityId);
        var threadIds = changes.OfType<DeleteChange<CommentThread>>().Select(change => change.EntityId);
        return (commentIds, threadIds);
    }

    // A snapshot only names the new parent, so a moved sense or example's old entry is read from before the move.
    private async IAsyncEnumerable<Guid?> MovedFromEntryIds(Commit commit)
    {
        foreach (var change in commit.ChangeEntities.Select(c => c.Change))
        {
            switch (change)
            {
                case MoveSenseToEntryChange move:
                    yield return (await dataModel.GetBeforeCommit<Sense>(commit.Id, move.EntityId))?.EntryId;
                    // The links to it went along, without a change of their own
                    await foreach (var component in dataModel.QueryLatest<ComplexFormComponent>(q => q.Where(c => c.ComponentSenseId == move.EntityId)))
                        yield return component.ComplexFormEntryId;
                    await foreach (var variant in dataModel.QueryLatest<Variant>(q => q.Where(v => v.MainSenseId == move.EntityId)))
                        yield return variant.VariantEntryId;
                    break;
                case UndoMergeChange<Entry> undo:
                    // What it moved can have gone on from there with another merge
                    HashSet<Guid> visited = [undo.EntityId];
                    for (var id = undo.EntityId; await dataModel.GetBeforeCommit<Entry>(commit.Id, id) is { Merged.IntoId: var intoId } && visited.Add(intoId); id = intoId) yield return intoId;
                    break;
                case MoveExampleSentenceToSenseChange move:
                    var example = await dataModel.GetBeforeCommit<ExampleSentence>(commit.Id, move.EntityId);
                    if (example is not null) yield return (await dataModel.GetLatest<Sense>(example.SenseId))?.EntryId;
                    break;
            }
        }
    }

    private async IAsyncEnumerable<Guid?> GetEntryId(IObjectWithId? entity)
    {
        switch (entity)
        {
            case Entry entry:
                yield return entry.Id;
                break;
            case Sense sense:
                yield return sense.EntryId;
                break;
            case ExampleSentence exampleSentence:
                yield return (await dataModel.GetLatest<Sense>(exampleSentence.SenseId))?.EntryId;
                break;
            case ComplexFormComponent complexFormComponent:
                yield return complexFormComponent.ComplexFormEntryId;
                yield return complexFormComponent.ComponentEntryId;
                break;
            case Variant variant:
                yield return variant.VariantEntryId;
                yield return variant.MainEntryId;
                break;
            default:
                break;
        }
    }
}
