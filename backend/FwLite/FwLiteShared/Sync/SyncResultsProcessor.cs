using FwLiteShared.Events;
using LcmCrdt;
using LcmCrdt.Changes;
using LcmCrdt.Changes.Comments;
using LcmCrdt.Changes.Merging;
using LcmCrdt.Data;
using LcmCrdt.Merging;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using MiniLcm.Models;
using SIL.Harmony;
using SIL.Harmony.Changes;
using SIL.Harmony.Core;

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
    SyncRepository syncRepository,
    EntryRestoreService entryRestoreService,
    LateEditsOfMerged lateEditsOfMerged,
    ILogger<SyncResultsProcessor> logger)
{
    /// <summary>
    /// Syncs, and leaves the results of a successful sync to the caller. If only sending our commits fails, Harmony has
    /// already stored the ones it received but throws, and no later sync brings them again. So they're processed here
    /// before the error goes on to the caller.
    /// </summary>
    public async Task<SyncResults> SyncWith(ISyncable remote, bool skipNotifications = false)
    {
        currentProjectService.ThrowIfUpgradeFailed();
        var recorder = new SyncRecorder(remote, syncRepository, MarkCommentsUnreadAhead);
        try
        {
            return await dataModel.SyncWith(recorder);
        }
        // An AggregateException or any other error means that receiving failed too
        catch (Exception e) when (recorder.SendErrors.Contains(e, ReferenceEqualityComparer.Instance))
        {
            var received = new SyncResults(recorder.Received, [], false);
            try
            {
                await ApplyCommentReadStatus(received);
            }
            catch (Exception readStatusError)
            {
                logger.LogError(readStatusError, "Failed to mark received comments unread after a sync that couldn't send");
            }
            if (!skipNotifications) await SendNotifications(received);
            throw;
        }
    }

    private class SyncRecorder(ISyncable remote, SyncRepository syncRepository, Func<Commit[], Task> beforeStoring) : ISyncable
    {
        public Commit[] Received { get; private set; } = [];
        /// <summary>A push that failed is sent again in other ways, and each can fail</summary>
        public List<Exception> SendErrors { get; } = [];

        public async Task<ChangesResult<Commit>> GetChanges(SyncState otherHeads)
        {
            var changes = await remote.GetChanges(otherHeads);
            // Processing a commit again would mark a comment that has been read as unread
            Received = await syncRepository.WithoutKnownCommits(changes.MissingFromClient);
            await beforeStoring(Received);
            return changes;
        }

        public async Task<Commit[]> AddRangeFromSync(IEnumerable<Commit> commits)
        {
            try
            {
                return await remote.AddRangeFromSync(commits);
            }
            catch (Exception e)
            {
                SendErrors.Add(e);
                throw;
            }
        }

        public Task<SyncState> GetSyncState() => remote.GetSyncState();
        public Task<SyncResults> SyncWith(ISyncable remoteModel) => throw new NotSupportedException();
        public Task SyncMany(ISyncable[] remotes) => throw new NotSupportedException();
        public ValueTask<bool> ShouldSync() => remote.ShouldSync();
    }

    /// <summary>
    /// Brings back what a restore missed because it only arrived now, see <see cref="EntryRestoreService.RestoreLateParts"/>.
    /// Syncs a second time if there was anything, because it has to reach the others too.
    /// </summary>
    /// <param name="remote">null when the other side started the sync, and fetches it with its next one</param>
    /// <param name="syncedCommits">what the first sync sent and received</param>
    /// <returns>what both syncs did; not synced if what came back couldn't be sent</returns>
    public async Task<SyncResults> RestoreLateParts(ISyncable? remote, SyncResults syncResults, IReadOnlyCollection<Commit> syncedCommits)
    {
        Guid[] entryIds = [];
        try
        {
            entryIds = await entryRestoreService.RestoreLateParts(syncedCommits);
            if (entryIds.Length == 0) return syncResults;
            logger.LogInformation("Brought back late parts of {Count} restored entries", entryIds.Length);
            changeEventBus.PublishEntriesChanged(currentProjectService.Project, entryIds, []);
            if (remote is null) return syncResults;
            var second = await SyncWith(remote);
            return new SyncResults([.. syncResults.MissingFromLocal, .. second.MissingFromLocal],
                [.. syncResults.MissingFromRemote, .. second.MissingFromRemote], second.IsSynced);
        }
        catch (Exception e)
        {
            logger.LogError(e, "Failed to bring back late parts of restored entries, continuing");
            return entryIds.Length == 0 ? syncResults : syncResults with { IsSynced = false };
        }
    }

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
                latest = await SyncWith(remote);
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
    /// Tells the UI which entries changed, and whether any writing systems, custom fields, user comments or comment threads did.
    /// </summary>
    public async Task SendNotifications(SyncResults syncResults)
    {
        // First: entries can have text in a new writing system or custom field
        SendWritingSystemNotifications(syncResults);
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

            // Somebody restored these since, here or with another change that arrives. The tables only have what isn't deleted
            var ids = deletedEntryIds.ToArray();
            await foreach (var restoredId in dataModel.QueryLatest<Entry, Guid>(entries => entries.Where(e => EF.Parameter(ids).Contains(e.Id)).Select(e => e.Id)))
            {
                deletedEntryIds.Remove(restoredId);
                affected.Add(restoredId);
            }

            var changedEntryIds = new List<Guid>();
            await foreach (var entryId in syncResults.MissingFromLocal
                               .SelectMany(c => c.Snapshots, (commit, snapshot) => snapshot.Entity.DbObject)
                               .OfType<IObjectWithId>()
                               .ToAsyncEnumerable()
                               .Concat(ChangedAgainHere(syncResults.MissingFromLocal))
                               // comments aren't part of what an entry shows, they have their own notification
                               .Where(o => o is not (CommentThread or UserComment))
                               .Concat(syncResults.MissingFromLocal.ToAsyncEnumerable().SelectMany(BeforeMoves))
                               .SelectMany(dataModel.GetEntryIds)
                               .Concat(affected.ToAsyncEnumerable())
                               .Distinct())
            {
                if (!deletedEntryIds.Contains(entryId)) changedEntryIds.Add(entryId);
            }

            // they belong to no single entry, so then the event can come without ids
            var reversalEntriesChanged = syncResults.MissingFromLocal.SelectMany(c => c.ChangeEntities).Any(c => c.Change.EntityType == typeof(ReversalEntry));
            if (changedEntryIds.Count == 0 && deletedEntryIds.Count == 0 && !reversalEntriesChanged) return;
            changeEventBus.PublishEntriesChanged(currentProjectService.Project, [.. changedEntryIds], [.. deletedEntryIds]);
        }
        catch (Exception e)
        {
            logger.LogError(e, "Failed to send notifications, continuing");
        }
    }

    private void SendWritingSystemNotifications(SyncResults syncResults)
    {
        try
        {
            if (!SyncResultsHaveWritingSystemChanges(syncResults)) return;
            changeEventBus.PublishEvent(currentProjectService.Project, new WritingSystemsChangedEvent());
        }
        catch (Exception e)
        {
            logger.LogError(e, "Failed to send writing system notifications, continuing");
        }
    }

    public static bool SyncResultsHaveWritingSystemChanges(SyncResults syncResults)
    {
        return syncResults.MissingFromLocal
            .SelectMany(c => c.ChangeEntities, (_, change) => change.Change)
            .Any(change => change.EntityType == typeof(WritingSystem));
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
        await MarkCommentsUnread(syncResults);
        var (deletedCommentIds, deletedThreadIds) = GetDeletedCommentsFromSyncResults(syncResults);
        await commentReadStatusService.RemoveUnreadComments(deletedCommentIds);
        foreach (var threadId in deletedThreadIds)
        {
            await commentReadStatusService.MarkThreadRead(threadId);
        }
    }

    /// <summary>
    /// Call it with commits that are about to be stored. If the app is stopped before <see cref="ApplyCommentReadStatus"/>, no later sync
    /// brings them again, and nobody would hear of their comments. An unread comment that isn't stored doesn't show up anywhere.
    /// </summary>
    public async Task MarkCommentsUnreadAhead(Commit[] received)
    {
        try
        {
            await MarkCommentsUnread(new SyncResults(received, [], false));
        }
        catch (Exception e)
        {
            logger.LogError(e, "Failed to mark comments unread before storing them, continuing");
        }
    }

    private async Task MarkCommentsUnread(SyncResults syncResults)
    {
        var unreadComments = GetUnreadCommentsFromSyncResults(syncResults, currentAuthorService.CurrentAuthorIds()).ToArray();
        if (unreadComments.Length > 0 && !await IsDownload(syncResults))
            await commentReadStatusService.MarkCommentsUnread(unreadComments);
    }

    /// <summary>
    /// True if this sync brought the project's first commit, so its whole history. Comments from before that aren't news.
    /// Not told by the caller, because a download that failed is completed by an ordinary sync.
    /// </summary>
    /// <remarks>Whether or not the received commits are stored yet</remarks>
    private async Task<bool> IsDownload(SyncResults syncResults)
    {
        var first = await syncRepository.GetFirstCommitWithChanges();
        return first is null || syncResults.MissingFromLocal.Any(c => c.Id == first.Id || (c.ChangeEntities.Count > 0 && c.CompareKey.CompareTo(first.CompareKey) < 0));
    }

    public static IEnumerable<(Guid CommentId, Guid CommentThreadId)> GetUnreadCommentsFromSyncResults(SyncResults syncResults, string[] ownAuthorIds)
    {
        return syncResults.MissingFromLocal
            .SelectMany(c => c.ChangeEntities, (_, change) => change.Change)
            .OfType<CreateUserCommentChange>()
            .Where(change => !ownAuthorIds.Contains(change.AuthorId))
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

    /// <summary>
    /// What this device changed later than everything that arrived for it. Those commits have no snapshot of it, but it did change.
    /// </summary>
    private async IAsyncEnumerable<IObjectWithId> ChangedAgainHere(Commit[] commits)
    {
        var withSnapshot = commits.SelectMany(c => c.Snapshots, (_, snapshot) => snapshot.EntityId).ToHashSet();
        foreach (var id in commits.SelectMany(c => c.ChangeEntities, (_, change) => change.EntityId).Distinct())
        {
            if (withSnapshot.Contains(id)) continue;
            // Not every object is one of ours: a file is Harmony's
            var changed = await dataModel.GetLatest<object>(id) as IObjectWithId;
            if (changed is not null) yield return changed;
            // It was merged here since, and what arrived went along
            HashSet<Guid> visited = [id];
            while (changed is IMergeable { DeletedAt: not null, Merged: { } merged } && visited.Add(merged.IntoId))
            {
                changed = await dataModel.GetLatest<IObjectWithId>(merged.IntoId);
                if (changed is not null) yield return changed;
            }
        }
    }

    // A snapshot only names the new parent, so a moved sense or example's old entry is read from before the move.
    private async IAsyncEnumerable<IObjectWithId> BeforeMoves(Commit commit)
    {
        foreach (var change in commit.ChangeEntities.Select(c => c.Change))
        {
            if (change is MoveSenseToEntryChange or MoveExampleSentenceToSenseChange
                && await dataModel.GetBeforeCommit<IObjectWithId>(commit.Id, change.EntityId) is { } before)
                yield return before;
            // What it moved can have gone on from there with another merge
            if (change is UndoMergeChange<Entry>)
            {
                HashSet<Guid> visited = [change.EntityId];
                for (var id = change.EntityId; await dataModel.GetBeforeCommit<Entry>(commit.Id, id) is { Merged.IntoId: var intoId } && visited.Add(intoId); id = intoId)
                {
                    if (await dataModel.GetLatest<Entry>(intoId) is { } into) yield return into;
                }
            }
            // The links to it went along, without a change of their own
            if (change is not MoveSenseToEntryChange) continue;
            await foreach (var component in dataModel.QueryLatest<ComplexFormComponent>(q => q.Where(c => c.ComponentSenseId == change.EntityId)))
                yield return component;
            await foreach (var variant in dataModel.QueryLatest<Variant>(q => q.Where(v => v.MainSenseId == change.EntityId)))
                yield return variant;
        }
    }
}
