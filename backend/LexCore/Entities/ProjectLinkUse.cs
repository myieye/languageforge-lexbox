namespace LexCore.Entities;

/// <summary>
/// What one person did with a link. Someone who joins again keeps their row.
/// </summary>
public class ProjectLinkUse : EntityBase
{
    public required Guid LinkId { get; init; }
    public required Guid UserId { get; init; }
    public required ProjectLinkUseStatus Status { get; set; }
}

public enum ProjectLinkUseStatus
{
    Unknown = 0,
    /// <summary>
    /// Opened the link while logged in, so that they can still join after verifying their email address in another browser.
    /// Doesn't take a place.
    /// </summary>
    Opened = 1,
    Waiting = 2,
    Joined = 3,
    /// <summary>
    /// A manager didn't approve them. They can ask again with a new link.
    /// </summary>
    Declined = 4,
}
