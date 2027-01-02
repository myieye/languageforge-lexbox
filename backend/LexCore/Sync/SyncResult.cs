using System.Text.Json.Serialization;

namespace LexCore.Sync;

/// <param name="RefusedMerges">
/// Merges made in FieldWorks Lite that FieldWorks refused. What was merged comes back in FieldWorks Lite with the next sync.
/// 0 if the server is from before this was counted.
/// </param>
public record SyncResult(int CrdtChanges, int FwdataChanges, int RefusedMerges = 0);

[JsonConverter(typeof(JsonStringEnumConverter<SyncStatus>))]
public enum SyncStatus
{
    Success,
    NotLoggedIn,
    NoServer,
    Offline,
    UnknownError,
    /// <summary>Lexbox confirmed that the user can't open the project: they left or were removed, or it was deleted</summary>
    NoAccess
}
