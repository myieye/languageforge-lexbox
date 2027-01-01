using LcmCrdt;

namespace FwLiteShared.Events;

/// <summary>
/// The current user or their role on the project changed (e.g. refreshed from the server during sync).
/// </summary>
public class ProjectRoleChangedEvent(UserProjectRole role, string? lastUserId) : IFwEvent
{
    public FwEventType Type => FwEventType.ProjectRoleChanged;
    public bool IsGlobal => false;
    public UserProjectRole Role { get; init; } = role;
    public string? LastUserId { get; init; } = lastUserId;
}
