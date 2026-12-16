using FwLiteShared.Auth;

namespace FwLiteShared.Sync;

/// <param name="LocalChanges">Changes that are only on this device. Null if they couldn't be counted.</param>
/// <param name="OldestLocalChange">When the oldest of those changes was made.</param>
public record SyncHealth(LoginState Login, int? LocalChanges, DateTimeOffset? OldestLocalChange);
