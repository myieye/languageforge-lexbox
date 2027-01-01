using FwLiteShared.Events;
using FwLiteShared.Sync;
using LcmCrdt;
using Microsoft.JSInterop;
using MiniLcm.Models;
using SIL.Harmony.Db;

namespace FwLiteShared.Services;

public class HistoryServiceJsInvokable(
    HistoryService historyService,
    EntryRestoreService restoreService,
    VersionRestoreService versionRestoreService,
    IBackgroundSyncService backgroundSyncService,
    ProjectEventBus eventBus,
    IProjectIdentifier project)
{
    [JSInvokable]
    public Task<IObjectWithId> GetObject(Guid commitId, Guid entityId)
    {
        return Task.Run(() => historyService.GetObject(commitId, entityId));
    }

    [JSInvokable]
    public Task<ProjectActivity[]> ProjectActivity(
        int skip,
        int take,
        string[]? authorFilterKeys = null,
        string[]? changeTypeKeys = null,
        ActivitySort sort = ActivitySort.NewestFirst)
    {
        return Task.Run(() => historyService.ProjectActivity(skip, take,
            new ActivityQuery(authorFilterKeys, changeTypeKeys, sort)));
    }

    [JSInvokable]
    public Task<ProjectActivity[]> ChangesSinceReview(Guid entryId)
    {
        return Task.Run(() => historyService.ChangesSinceReview(entryId));
    }

    [JSInvokable]
    public Task<ActivityAuthor[]> ListActivityAuthors()
    {
        return Task.Run(historyService.ListActivityAuthors);
    }

    [JSInvokable]
    public Task<ActivityChangeType[]> ListActivityChangeTypes()
    {
        return Task.Run(historyService.ListActivityChangeTypes);
    }

    [JSInvokable]
    public Task<ObjectSnapshot?> GetSnapshot(Guid snapshotId)
    {
        return Task.Run(() => historyService.GetSnapshot(snapshotId));
    }

    [JSInvokable]
    public Task<HistoryLineItem[]> GetHistory(Guid entityId)
    {
        return Task.Run(() => historyService.GetHistory(entityId));
    }

    [JSInvokable]
    public Task<ChangeContext> LoadChangeContext(Guid commitId, int changeIndex)
    {
        return Task.Run(async () => await historyService.LoadChangeContext(commitId, changeIndex));
    }

    /// <returns>null when the entry isn't deleted, or was never here</returns>
    [JSInvokable]
    public Task<DeletedEntry?> GetDeletedEntry(Guid entryId)
    {
        return Task.Run(() => restoreService.GetDeletedEntry(entryId));
    }

    [JSInvokable]
    public Task<DeletedParts> GetDeletedParts(Guid entryId)
    {
        return Task.Run(() => restoreService.GetDeletedParts(entryId));
    }

    [JSInvokable]
    public Task<RestoredEntry> RestoreEntry(Guid entryId) => Restore(changedEntryIds => restoreService.RestoreEntry(entryId, changedEntryIds));

    /// <param name="partId">a sense or an example sentence</param>
    [JSInvokable]
    public Task<RestoredEntry> RestorePart(Guid partId) => Restore(changedEntryIds => restoreService.RestorePart(partId, changedEntryIds));

    private async Task<RestoredEntry> Restore(Func<ICollection<Guid>, Task<RestoredEntry>> restore)
    {
        var changedEntryIds = new HashSet<Guid>();
        var restored = await Task.Run(() => restore(changedEntryIds));
        eventBus.PublishEntriesChanged(project, [.. changedEntryIds, restored.Entry.Id], []);
        backgroundSyncService.TriggerSync(project);
        return restored;
    }

    [JSInvokable]
    public Task<VersionRestores> GetVersionRestores(Guid commitId, Guid objectId)
    {
        return Task.Run(() => versionRestoreService.GetVersionRestores(commitId, objectId));
    }

    /// <returns>false when nothing was written, because the object has changed since <see cref="GetVersionRestores"/></returns>
    [JSInvokable]
    public async Task<bool> RestoreVersion(Guid commitId, Guid objectId, bool undo, Guid currentSnapshotId)
    {
        var changedEntryIds = new HashSet<Guid>();
        var restored = await Task.Run(() => versionRestoreService.RestoreVersion(commitId, objectId, undo, currentSnapshotId, changedEntryIds));
        if (!restored) return false;
        if (await Task.Run(() => historyService.GetOwningEntryId(objectId)) is { } entryId) eventBus.PublishEntriesChanged(project, [.. changedEntryIds, entryId], []);
        backgroundSyncService.TriggerSync(project);
        return true;
    }
}
