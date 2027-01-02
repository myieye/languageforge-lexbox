namespace FwLiteShared.Events;

/// <summary>
/// The project's copy on this device was deleted, maybe while it's open in another window.
/// </summary>
public class ProjectDeletedEvent : IFwEvent
{
    public FwEventType Type => FwEventType.ProjectDeleted;
    public bool IsGlobal => false;
}
