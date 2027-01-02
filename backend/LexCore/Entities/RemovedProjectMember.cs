namespace LexCore.Entities;

/// <summary>
/// Someone a manager removed from a project. A project link doesn't let them back in, only a manager can.
/// </summary>
public class RemovedProjectMember : EntityBase
{
    public required Guid ProjectId { get; init; }
    public required Guid UserId { get; init; }
}
