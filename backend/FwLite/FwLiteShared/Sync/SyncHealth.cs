using System.Collections.Concurrent;
using FwLiteShared.Auth;

namespace FwLiteShared.Sync;

/// <param name="LocalChanges">Changes that are only on this device. Null if they couldn't be counted.</param>
/// <param name="LastSyncDate">The last successful sync with the server, as far as this device knows.</param>
public record SyncHealth(LoginState Login, int? LocalChanges, DateTimeOffset? LastSyncDate);

/// <summary>
/// Successful syncs in this app session. Commit sync dates only move when a sync sends or receives commits,
/// so on their own they'd make a project look stale whenever the team is quiet.
/// </summary>
public class LastSyncTracker
{
    private readonly ConcurrentDictionary<Guid, DateTimeOffset> _lastSync = new();

    public void Record(Guid projectId, DateTimeOffset date) => _lastSync[projectId] = date;

    public DateTimeOffset? Get(Guid projectId) => _lastSync.TryGetValue(projectId, out var date) ? date : null;
}
