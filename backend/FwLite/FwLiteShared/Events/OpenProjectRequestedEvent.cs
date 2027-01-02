using FwLiteShared.Projects;

namespace FwLiteShared.Events;

/// <summary>Someone followed a link to a project. What they asked for is in <see cref="OpenProjectService.PendingRequest"/>.</summary>
public record OpenProjectRequestedEvent : IFwEvent
{
    public FwEventType Type => FwEventType.OpenProjectRequested;
    public bool IsGlobal => true;
}
