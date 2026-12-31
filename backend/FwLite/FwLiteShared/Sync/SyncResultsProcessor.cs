using FwLiteShared.Events;
using LcmCrdt;
using LcmCrdt.Changes;
using LcmCrdt.Changes.Comments;
using LcmCrdt.Data;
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
    CurrentProjectService currentProjectService,
    CurrentAuthorService currentAuthorService,
    ProjectEventBus changeEventBus,
    LocalCommentReadStatusService commentReadStatusService,
    EntryRestoreService entryRestoreService,
    ILogger<SyncResultsProcessor> logger)
{
    /// <summary>
    /// Brings back what a restore missed because it only arrived now, see <see cref="EntryRestoreService.RestoreLateParts"/>.
    /// Syncs a second time if there was anything, because it has to reach the others too.
    /// </summary>
    /// <param name="remote">null when the other side started the sync, and fetches it with its next one</param>
    /// <param name="syncedCommits">null for all that have no Lexbox sync date yet</param>
    /// <returns>what both syncs did; not synced if what came back couldn't be sent</returns>
    public async Task<SyncResults> RestoreLateParts(ISyncable? remote, SyncResults syncResults, IReadOnlyCollection<Commit>? syncedCommits)
    {
        Guid[] entryIds = [];
        try
        {
            entryIds = await entryRestoreService.RestoreLateParts(syncedCommits);
            if (entryIds.Length == 0) return syncResults;
            logger.LogInformation("Brought back late parts of {Count} restored entries", entryIds.Length);
            changeEventBus.PublishEntriesChanged(currentProjectService.Project, entryIds, []);
            if (remote is null) return syncResults;
            var second = await dataModel.SyncWith(remote);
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
                or DeleteChange<CommentThread>);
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
