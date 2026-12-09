using System.Collections.Concurrent;
using LcmCrdt.Changes;
using LcmCrdt.Data;
using LcmCrdt.Harmony;
using LcmCrdt.MediaServer;
using LinqToDB.Async;
using Microsoft.Extensions.Logging;
using MiniLcm.Exceptions;
using SIL.Harmony.Changes;

namespace LcmCrdt.MiniLcmImp;

public class CrdtPluginApi(
    MiniLcmRepositoryFactory repoFactory,
    HarmonyChangeWriter harmonyChangeWriter,
    CurrentProjectService projectService,
    LcmMediaService mediaService,
    ILogger<CrdtPluginApi> logger,
    TimeProvider timeProvider)
{
    public async IAsyncEnumerable<Plugin> GetPlugins()
    {
        await using var repo = await repoFactory.CreateRepoAsync();
        await foreach (var plugin in repo.Plugins.AsAsyncEnumerable())
        {
            yield return plugin;
        }
    }

    public async Task<Plugin?> GetPlugin(Guid id)
    {
        await using var repo = await repoFactory.CreateRepoAsync();
        return await repo.GetPlugin(id);
    }

    public async Task<Plugin> CreatePlugin(Plugin plugin)
    {
        AssertManagerRoleForPluginWrite();
        if (plugin.Id == Guid.Empty) plugin.Id = Guid.NewGuid();
        await harmonyChangeWriter.AddChange(new CreatePluginChange(plugin.Id, plugin));
        return await GetPlugin(plugin.Id) ?? throw NotFoundException.ForType<Plugin>(plugin.Id);
    }

    public async Task<Plugin> UpdatePlugin(Plugin plugin)
    {
        AssertManagerRoleForPluginWrite();
        await using var repo = await repoFactory.CreateRepoAsync();
        var id = plugin.Id;
        _ = await repo.GetPlugin(id) ?? throw NotFoundException.ForType<Plugin>(id);
        await harmonyChangeWriter.AddChange(new EditPluginChange(id, plugin));
        return await repo.GetPlugin(id) ?? throw NotFoundException.ForType<Plugin>(id);
    }

    public async Task DeletePlugin(Guid id)
    {
        AssertManagerRoleForPluginWrite();
        await using var repo = await repoFactory.CreateRepoAsync();
        _ = await repo.GetPlugin(id) ?? throw NotFoundException.ForType<Plugin>(id);
        await harmonyChangeWriter.AddChange(new DeleteChange<Plugin>(id));
    }

    public static readonly TimeSpan RetryFailedDownloadAfter = TimeSpan.FromMinutes(5);
    private static readonly ConcurrentDictionary<Guid, DateTimeOffset> FailedDownloads = new();

    /// <summary>
    /// Downloads the plugin files this device doesn't have, so a plugin works offline without having been opened
    /// online first. A file that fails is logged and skipped, and not retried for <see cref="RetryFailedDownloadAfter"/>:
    /// this runs after every sync, so after every edit.
    /// </summary>
    public async Task DownloadMissingFiles()
    {
        foreach (var plugin in await GetPlugins().ToArrayAsync())
        {
            var fileId = plugin.MediaUri.FileId;
            if (FailedDownloads.TryGetValue(fileId, out var failedAt)
                && timeProvider.GetUtcNow() - failedAt < RetryFailedDownloadAfter) continue;
            try
            {
                await mediaService.DownloadIfMissing(fileId);
                FailedDownloads.TryRemove(fileId, out _);
            }
            catch (Exception e)
            {
                FailedDownloads[fileId] = timeProvider.GetUtcNow();
                logger.LogWarning(e, "Failed to download the file of plugin {PluginId}", plugin.Id);
            }
        }
    }

    private void AssertManagerRoleForPluginWrite()
    {
        if (projectService.ProjectData.Role == UserProjectRole.Manager) return;
        throw new UnauthorizedAccessException(
            $"Only managers can manage plugins.");
    }
}
