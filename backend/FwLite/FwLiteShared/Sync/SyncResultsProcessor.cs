using FwLiteShared.Events;
using LcmCrdt;
using LcmCrdt.Changes;
using LcmCrdt.Changes.Comments;
using LcmCrdt.Data;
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
    CurrentProjectService currentProjectService,
    CurrentAuthorService currentAuthorService,
    ProjectEventBus changeEventBus,
    LocalCommentReadStatusService commentReadStatusService,
    SyncRepository syncRepository,
    ILogger<SyncResultsProcessor> logger)
{
    /// <summary>
    /// Syncs, and leaves the results of a successful sync to the caller. If only sending our commits fails, Harmony has
    /// already stored the ones it received but throws, and no later sync brings them again. So they're processed here
    /// before the error goes on to the caller.
    /// </summary>
    public async Task<SyncResults> SyncWith(ISyncable remote, bool skipNotifications = false)
    {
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
    /// Tells the UI which entries changed, and whether any user comments or comment threads did.
    /// </summary>
    public async Task SendNotifications(SyncResults syncResults)
    {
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

            var changedEntryIds = new List<Guid>();
            await foreach (var entryId in syncResults.MissingFromLocal
                               .SelectMany(c => c.Snapshots, (commit, snapshot) => snapshot.Entity)
                               .ToAsyncEnumerable()
                               .SelectMany(e => GetEntryId(e.DbObject as IObjectWithId))
                               .Concat(syncResults.MissingFromLocal.ToAsyncEnumerable().SelectMany(MovedFromEntryIds))
                               .Distinct())
            {
                if (entryId is null || deletedEntryIds.Contains(entryId.Value)) continue;
                changedEntryIds.Add(entryId.Value);
            }

            if (changedEntryIds.Count == 0 && deletedEntryIds.Count == 0) return;
            changeEventBus.PublishEntriesChanged(currentProjectService.Project, [.. changedEntryIds], [.. deletedEntryIds]);
        }
        catch (Exception e)
        {
            logger.LogError(e, "Failed to send notifications, continuing");
        }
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
                or DeleteChange<CommentThread>);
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
        var currentUserId = currentAuthorService.GetCurrentAuthor().Id;
        await commentReadStatusService.MarkCommentsUnread(GetUnreadCommentsFromSyncResults(syncResults, currentUserId));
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
            default:
                break;
        }
    }
}
