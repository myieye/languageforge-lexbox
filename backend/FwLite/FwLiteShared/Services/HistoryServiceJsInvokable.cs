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
        return Task.Run(async () => await historyService.GetHistory(entityId).ToArrayAsync());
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
    public async Task<RestoredEntry> RestoreEntry(Guid entryId)
    {
        var restored = await Task.Run(() => restoreService.RestoreEntry(entryId));
        eventBus.PublishEntriesChanged(project,
        [
            entryId,
            .. restored.Entry.Components.Select(c => c.ComponentEntryId),
            .. restored.Entry.ComplexForms.Select(c => c.ComplexFormEntryId),
        ], []);
        backgroundSyncService.TriggerSync(project);
        return restored;
    }
}
