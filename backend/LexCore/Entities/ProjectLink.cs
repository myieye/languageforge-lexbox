namespace LexCore.Entities;

/// <summary>
/// A link that lets people join a project by themselves. A project has at most one that hasn't been replaced.
/// </summary>
public class ProjectLink : EntityBase
{
    public required Guid ProjectId { get; init; }
    public Project? Project { get; init; }
    /// <summary>
    /// The link only works while this person can manage the project.
    /// </summary>
    public required Guid CreatedById { get; init; }
    public User? CreatedBy { get; init; }
    public required ProjectRole Role { get; init; }
    public required DateTimeOffset ExpiresAt { get; init; }
    public required int MaxPeople { get; init; }
    /// <summary>
    /// People wait until a manager approves them.
    /// </summary>
    public required bool RequiresApproval { get; init; }
    /// <summary>
    /// Turning a link off can be undone.
    /// </summary>
    public DateTimeOffset? TurnedOffAt { get; set; }
    /// <summary>
    /// Making a new link ends the old one for good.
    /// </summary>
    public DateTimeOffset? ReplacedAt { get; set; }
    /// <summary>
    /// When managers were last mailed about people who wait.
    /// </summary>
    public DateTimeOffset? ManagersMailedAt { get; set; }
}
