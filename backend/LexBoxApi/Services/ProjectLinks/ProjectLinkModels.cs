using System.ComponentModel.DataAnnotations;
using LexCore.Entities;

namespace LexBoxApi.Services.ProjectLinks;

public enum ProjectLinkAnswer
{
    /// <summary>The key isn't valid, the project is gone, or a newer link replaced this one.</summary>
    LinkNotFound,
    LoginRequired,
    CanJoin,
    Joined,
    AlreadyMember,
    /// <summary>Waits until a manager approves.</summary>
    Waiting,
    /// <summary>A manager didn't approve them.</summary>
    Declined,
    EmailNotVerified,
    TurnedOff,
    Expired,
    /// <summary>The person who made the link can't manage the project any more.</summary>
    MakerIsNoManager,
    /// <summary>A manager removed this person, so only a manager can add them again.</summary>
    RemovedByManager,
    Full,
    /// <summary>Has to wait a minute. Says nothing about the link.</summary>
    TooManyTries,
}

public record CreateProjectLinkInput
{
    [AllowedValues(ProjectRole.EditorLite, ProjectRole.Observer)]
    public ProjectRole Role { get; init; } = ProjectRole.EditorLite;
    [AllowedValues(1, 7, 30)]
    public int Days { get; init; } = 7;
    [AllowedValues(1, 10, 25, 100)]
    public int MaxPeople { get; init; } = 25;
    /// <summary>
    /// When left out, people need approval unless the project is known not to be confidential.
    /// </summary>
    public bool? RequiresApproval { get; init; }
}

public class TooManyProjectLinksException() : Exception("Too many project links were made in the last 24 hours");

/// <summary>What a manager sees.</summary>
public record ManagedProjectLink(
    Guid Id,
    string Key,
    ProjectRole Role,
    DateTimeOffset ExpiresAt,
    int MaxPeople,
    int Joined,
    int Waiting,
    bool RequiresApproval,
    bool TurnedOff,
    bool MakerIsNoManager)
{
    // the key must not end up in a log
    public override string ToString() => $"{nameof(ManagedProjectLink)} {Id}";
}

/// <summary>
/// Someone who waits for a manager's approval. People choose their name themselves, so a manager needs <see cref="Login"/>
/// to know who it is: their verified email address, or the username that an admin gave them.
/// </summary>
public record WaitingPerson(Guid UserId, string Name, string? Login, DateTimeOffset AskedAt);

/// <summary>
/// What someone sees who opens the link. The project is only named to people the link works for and to members,
/// and a confidential project only after logging in.
/// </summary>
public record ProjectLinkView(
    ProjectLinkAnswer Answer,
    Guid? LinkId = null,
    Guid? ProjectId = null,
    string? ProjectName = null,
    string? ProjectCode = null,
    string? InvitedBy = null,
    ProjectRole? Role = null,
    bool RequiresApproval = false);
