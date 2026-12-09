using System.Runtime.CompilerServices;
using System.Text.Json;
using LexCore.Entities;
using LexCore.Sync;
using LexData;
using Microsoft.EntityFrameworkCore;
using SIL.Harmony.Core;

namespace LexBoxApi.Services;

/// <summary>
/// Removes the changes only a project manager may push: ones that add, edit or delete a plugin, or that change which bytes
/// a plugin's file resource serves. FW Lite checks the plugin rule too, but the server can't trust a client to.
/// Every commit is still stored under its id. Harmony can't refuse one commit, refusing the push would block every later
/// push from that device, and leaving a commit out would make the device resend that client's whole history each sync.
/// The cost: a manager demoted while offline keeps their plugin on that device only, and a manager's plugin that another
/// user's device passes on by local sync, before the manager pushes it, never reaches the server.
/// </summary>
public class PluginChangeFilter(IDbContextFactory<LexBoxDbContext> dbContextFactory, ILogger<PluginChangeFilter> logger)
{
    // Harmony's RemoteResource change types
    internal const string ResourceUploaded = "uploaded:RemoteResource";
    internal const string ResourceCreated = "create:remote-resource";
    internal const string ResourceDeleted = "delete:RemoteResource";

    public IAsyncEnumerable<ServerCommit> RemovePluginChanges(IAsyncEnumerable<ServerCommit> commits,
        Guid projectId,
        Guid pusherId,
        CancellationToken token = default)
    {
        // a context of their own: these run while the commits stream into a COPY on the request's connection
        return RemovePluginChanges(commits,
            // the caller checked the pusher's token, which can predate a promotion
            async () =>
            {
                await using var dbContext = await dbContextFactory.CreateDbContextAsync(token);
                return await dbContext.ProjectUsers.AnyAsync(
                    u => u.ProjectId == projectId && u.UserId == pusherId && u.Role == ProjectRole.Manager, token);
            },
            async () =>
            {
                await using var dbContext = await dbContextFactory.CreateDbContextAsync(token);
                return await dbContext.PluginFileIds(projectId, token);
            },
            (commit, change) => logger.LogWarning(
                "Removed a {ChangeType} change from commit {CommitId} in project {ProjectId}: {UserId} can't manage the project",
                change.Change.Type, commit.Id, projectId, pusherId),
            token);
    }

    internal static async IAsyncEnumerable<ServerCommit> RemovePluginChanges(IAsyncEnumerable<ServerCommit> commits,
        Func<Task<bool>> pusherManagesProject,
        Func<Task<HashSet<Guid>>> pluginFileIds,
        Action<ServerCommit, ChangeEntity<ServerJsonChange>> onRemoved,
        [EnumeratorCancellation] CancellationToken token = default)
    {
        bool? pusherIsManager = null;
        HashSet<Guid>? pluginFiles = null;
        await foreach (var commit in commits.WithCancellation(token))
        {
            if (pusherIsManager is not true)
            {
                var refused = new List<ChangeEntity<ServerJsonChange>>();
                foreach (var change in commit.ChangeEntities)
                {
                    if (IsRefused(change)
                        || (change.Change.Type == ResourceDeleted && (pluginFiles ??= await pluginFileIds()).Contains(change.EntityId)))
                    {
                        refused.Add(change);
                    }
                }
                if (refused.Count > 0 && !(pusherIsManager ??= await pusherManagesProject()))
                {
                    foreach (var change in refused)
                    {
                        commit.ChangeEntities.Remove(change);
                        onRemoved(commit, change);
                    }
                }
            }
            yield return commit;
        }
    }

    private static bool IsRefused(ChangeEntity<ServerJsonChange> change)
    {
        var type = change.Change.Type;
        if (PluginChangeTypes.All.Contains(type)) return true;
        // Harmony finds the entity a change applies to by this EntityId, but a created entity takes the id in the change
        if (Values(change.Change, "entityId").Any(id => !IsId(id, change.EntityId))) return true;
        // a plugin's MediaUri names its resource, and clients download whatever file the resource's RemoteId names
        if (type is ResourceUploaded or ResourceCreated)
        {
            var remoteIds = Values(change.Change, "remoteId").ToList();
            return remoteIds.Count == 0 || remoteIds.Any(id => !IsId(id, change.EntityId));
        }
        return false;
    }

    // clients read changes case-insensitively, so a key may come in any case, or more than once
    private static IEnumerable<string?> Values(ServerJsonChange change, string key)
    {
        return (change.ExtensionData ?? [])
            .Where(p => p.Key.Equals(key, StringComparison.OrdinalIgnoreCase))
            .Select(p => p.Value.ValueKind == JsonValueKind.String ? p.Value.GetString() : null);
    }

    private static bool IsId(string? value, Guid id) => Guid.TryParse(value, out var parsed) && parsed == id;
}
