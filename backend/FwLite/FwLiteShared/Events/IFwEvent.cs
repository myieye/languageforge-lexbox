using System.Text.Json.Serialization;

namespace FwLiteShared.Events;

[JsonPolymorphic]
[JsonDerivedType(typeof(EntriesChangedEvent), nameof(EntriesChangedEvent))]
[JsonDerivedType(typeof(CommentsChangedEvent), nameof(CommentsChangedEvent))]
[JsonDerivedType(typeof(PartsOfSpeechChangedEvent), nameof(PartsOfSpeechChangedEvent))]
[JsonDerivedType(typeof(CustomFieldsChangedEvent), nameof(CustomFieldsChangedEvent))]
[JsonDerivedType(typeof(ProjectEvent), nameof(ProjectEvent))]
[JsonDerivedType(typeof(AuthenticationChangedEvent), nameof(AuthenticationChangedEvent))]
[JsonDerivedType(typeof(SyncEvent), nameof(SyncEvent))]
[JsonDerivedType(typeof(AppUpdateEvent), nameof(AppUpdateEvent))]
[JsonDerivedType(typeof(AppUpdateProgressEvent), nameof(AppUpdateProgressEvent))]
[JsonDerivedType(typeof(UserNotificationEvent), nameof(UserNotificationEvent))]
[JsonDerivedType(typeof(ProjectRoleChangedEvent), nameof(ProjectRoleChangedEvent))]
[JsonDerivedType(typeof(ProjectDeletedEvent), nameof(ProjectDeletedEvent))]
[JsonDerivedType(typeof(WritingSystemsChangedEvent), nameof(WritingSystemsChangedEvent))]
[JsonDerivedType(typeof(OpenProjectRequestedEvent), nameof(OpenProjectRequestedEvent))]
[JsonDerivedType(typeof(LateEditsOfMergedEvent), nameof(LateEditsOfMergedEvent))]
public interface IFwEvent
{
    FwEventType Type { get; }
    bool IsGlobal { get; }
}


[JsonConverter(typeof(JsonStringEnumConverter))]
public enum FwEventType
{
    EntriesChanged,
    CommentsChanged,
    PartsOfSpeechChanged,
    CustomFieldsChanged,
    AuthenticationChanged,
    ProjectEvent,
    Sync,
    AppUpdate,
    AppUpdateProgress,
    UserNotification,
    ProjectRoleChanged,
    ProjectDeleted,
    WritingSystemsChanged,
    OpenProjectRequested,
    LateEditsOfMerged,
}
