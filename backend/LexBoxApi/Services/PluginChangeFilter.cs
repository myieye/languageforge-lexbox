using System.Runtime.CompilerServices;
using LexCore.Sync;
using SIL.Harmony.Core;

namespace LexBoxApi.Services;

/// <summary>
/// Keeps plugin changes out of commits pushed by someone who can't manage the project. FW Lite checks this too, but the
/// server can't trust a client to. Harmony can't refuse one commit, and refusing the push would block every later push
/// from that device, so nothing is refused:
/// <list type="bullet">
/// <item>A commit the pusher wrote (a manager demoted while offline) is stored without its plugin changes, so the
/// device's sync state still matches ours. The plugin stays on that device.</item>
/// <item>A commit the pusher passes on for someone else (received by local sync) is left out whole, so its author can
/// still push it. The pusher's device resends it each sync until then.</item>
/// </list>
/// </summary>
public static class PluginChangeFilter
{
    public static async IAsyncEnumerable<ServerCommit> RemovePluginChanges(IAsyncEnumerable<ServerCommit> commits,
        Guid projectId,
        Guid pusherId,
        ILogger logger,
        [EnumeratorCancellation] CancellationToken token = default)
    {
        await foreach (var commit in commits.WithCancellation(token))
        {
            if (!commit.ChangeEntities.Any(IsPluginChange))
            {
                yield return commit;
            }
            else if (Guid.TryParse(commit.Metadata.AuthorId, out var authorId) && authorId == pusherId)
            {
                commit.ChangeEntities.RemoveAll(IsPluginChange);
                logger.LogWarning("Removed plugin changes from commit {CommitId} in project {ProjectId}: its author {UserId} can't manage the project",
                    commit.Id, projectId, pusherId);
                yield return commit;
            }
            else
            {
                logger.LogWarning("Left out commit {CommitId} in project {ProjectId}: it has plugin changes and {UserId}, who passed it on, can't manage the project",
                    commit.Id, projectId, pusherId);
            }
        }
    }

    private static bool IsPluginChange(ChangeEntity<ServerJsonChange> change) => PluginChangeTypes.All.Contains(change.Change.Type);
}
