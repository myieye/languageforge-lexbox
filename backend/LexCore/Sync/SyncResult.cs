using System.Text.Json.Serialization;

namespace LexCore.Sync;

public record SyncResult(int CrdtChanges, int FwdataChanges);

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
