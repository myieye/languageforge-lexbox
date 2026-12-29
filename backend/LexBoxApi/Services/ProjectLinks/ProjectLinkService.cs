using System.ComponentModel.DataAnnotations;
using System.Data;
using LexBoxApi.Config;
using LexCore.Entities;
using LexCore.Exceptions;
using LexData;
using LexData.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Options;

namespace LexBoxApi.Services.ProjectLinks;

/// <summary>
/// Links that let people join a project by themselves.
/// Everything that decides who gets in locks the project's row first and then reads the database again, so the limits
/// also hold when many people join at once. Those reads must not track: EF would hand back the values it loaded
/// before the lock.
/// </summary>
public class ProjectLinkService(
    LexBoxDbContext dbContext,
    ProjectLinkKeys keys,
    IOptions<ProjectLinksConfig> config)
{
    private const int MaxWaitingPeople = 100;

    private bool Enabled => config.Value.Enabled;

    public async Task<ManagedProjectLink?> GetLink(Guid projectId, Guid managerId)
    {
        AssertEnabled();
        await AssertCanManage(projectId, managerId);
        return await FindManagedLink(projectId);
    }

    /// <summary>
    /// Makes a new link. An earlier link of the project stops working for good.
    /// </summary>
    public async Task<ManagedProjectLink> CreateLink(Guid projectId, Guid managerId, CreateProjectLinkInput input)
    {
        AssertEnabled();
        Validator.ValidateObject(input, new ValidationContext(input), validateAllProperties: true);

        await using var transaction = await LockProject(projectId) ?? throw NotFoundException.ForType<Project>();
        await AssertCanManage(projectId, managerId);
        if (!await dbContext.CrdtCommits(projectId).AnyAsync())
            throw new ValidationException("The project isn't set up for FieldWorks Lite");
        var isConfidential = await dbContext.Projects.AsNoTracking()
            .Where(p => p.Id == projectId).Select(p => p.IsConfidential).SingleAsync();

        var now = DateTimeOffset.UtcNow;
        await dbContext.ProjectLinks.Where(l => l.ProjectId == projectId && l.ReplacedAt == null)
            .ExecuteUpdateAsync(l => l.SetProperty(x => x.ReplacedAt, now).SetProperty(x => x.UpdatedDate, now));
        dbContext.ProjectLinks.Add(new ProjectLink
        {
            Id = Guid.NewGuid(),
            ProjectId = projectId,
            CreatedById = managerId,
            Role = input.Role,
            ExpiresAt = now.AddDays(input.Days),
            MaxPeople = input.MaxPeople,
            RequiresApproval = input.RequiresApproval ?? isConfidential != false,
        });
        await dbContext.SaveChangesAsync();
        await transaction.CommitAsync();
        return (await FindManagedLink(projectId))!;
    }

    public async Task<ManagedProjectLink> TurnLink(Guid projectId, Guid managerId, bool on)
    {
        AssertEnabled();
        await using var transaction = await LockProject(projectId) ?? throw NotFoundException.ForType<Project>();
        await AssertCanManage(projectId, managerId);
        var now = DateTimeOffset.UtcNow;
        await dbContext.ProjectLinks.Where(l => l.ProjectId == projectId && l.ReplacedAt == null)
            .ExecuteUpdateAsync(l => l.SetProperty(x => x.TurnedOffAt, on ? null : now).SetProperty(x => x.UpdatedDate, now));
        await transaction.CommitAsync();
        return await FindManagedLink(projectId) ?? throw NotFoundException.ForType<ProjectLink>();
    }

    /// <summary>
    /// Shows what the link offers. Never joins, but remembers that this person opened the link,
    /// so that they can still join after they verified their email address in another browser.
    /// </summary>
    public async Task<ProjectLinkView> OpenLink(string? key, Guid? userId)
    {
        if (!Enabled || keys.ReadLinkId(key) is not { } linkId) return new(ProjectLinkAnswer.LinkNotFound);
        var view = await View(linkId, userId);
        if (view.Answer is ProjectLinkAnswer.CanJoin or ProjectLinkAnswer.EmailNotVerified)
        {
            await dbContext.Database.ExecuteSqlAsync($"""
                INSERT INTO "ProjectLinkUses" ("LinkId", "UserId", "Status")
                VALUES ({linkId}, {userId}, {(int)ProjectLinkUseStatus.Opened})
                ON CONFLICT ("LinkId", "UserId") DO NOTHING
                """);
        }

        return view;
    }

    /// <summary>
    /// The links this person opened and can still join with.
    /// </summary>
    public async Task<List<ProjectLinkView>> GetOpenedLinks(Guid userId)
    {
        if (!Enabled) return [];
        var linkIds = await dbContext.ProjectLinkUses.AsNoTracking()
            .Where(u => u.UserId == userId && u.Status == ProjectLinkUseStatus.Opened)
            .OrderByDescending(u => u.CreatedDate)
            .Join(dbContext.ProjectLinks.Where(l => l.ReplacedAt == null && l.TurnedOffAt == null && l.ExpiresAt > DateTimeOffset.UtcNow),
                u => u.LinkId, l => l.Id, (u, l) => l.Id)
            .Take(10)
            .ToListAsync();
        List<ProjectLinkView> views = [];
        foreach (var linkId in linkIds)
        {
            var view = await View(linkId, userId);
            if (view.Answer is ProjectLinkAnswer.CanJoin or ProjectLinkAnswer.EmailNotVerified) views.Add(view);
        }

        return views;
    }

    public async Task<ProjectLinkAnswer> Join(string? key, Guid userId)
    {
        if (!Enabled || keys.ReadLinkId(key) is not { } linkId) return ProjectLinkAnswer.LinkNotFound;
        return await Join(linkId, userId);
    }

    /// <summary>
    /// Joins without the key. Only for people who opened the link with its key before.
    /// </summary>
    public async Task<ProjectLinkAnswer> JoinOpenedLink(Guid linkId, Guid userId)
    {
        if (!Enabled) return ProjectLinkAnswer.LinkNotFound;
        var opened = await dbContext.ProjectLinkUses.AnyAsync(u => u.LinkId == linkId && u.UserId == userId);
        return opened ? await Join(linkId, userId) : ProjectLinkAnswer.LinkNotFound;
    }

    private async Task<ProjectLinkAnswer> Join(Guid linkId, Guid userId)
    {
        var projectId = await dbContext.ProjectLinks.Where(l => l.Id == linkId).Select(l => l.ProjectId).SingleOrDefaultAsync();
        // rolls back unless it's committed
        await using var transaction = await LockProject(projectId);
        if (transaction is null) return ProjectLinkAnswer.LinkNotFound;

        var link = await FindLink(linkId);
        if (link is null) return ProjectLinkAnswer.LinkNotFound;
        var answer = await Check(link, userId);
        if (answer != ProjectLinkAnswer.CanJoin) return answer;

        if (link.RequiresApproval)
        {
            await SaveUse(linkId, userId, ProjectLinkUseStatus.Waiting);
            await transaction.CommitAsync();
            return ProjectLinkAnswer.Waiting;
        }

        await SaveUse(linkId, userId, ProjectLinkUseStatus.Joined);
        var added = await dbContext.Database.ExecuteSqlAsync($"""
            INSERT INTO "ProjectUsers" ("Id", "UserId", "ProjectId", "Role")
            VALUES ({Guid.NewGuid()}, {userId}, {projectId}, {(int)link.Role})
            ON CONFLICT ("UserId", "ProjectId") DO NOTHING
            """);
        // a manager added them at the same moment
        if (added == 0) return ProjectLinkAnswer.AlreadyMember;

        var now = DateTimeOffset.UtcNow;
        await dbContext.Users.Where(u => u.Id == userId).ExecuteUpdateAsync(u => u.SetProperty(x => x.UpdatedDate, now));
        await dbContext.Projects.Where(p => p.Id == projectId).ExecuteUpdateAsync(p => p.SetProperty(x => x.UpdatedDate, now));
        await transaction.CommitAsync();
        return ProjectLinkAnswer.Joined;
    }

    /// <summary>
    /// Removes a member and remembers it, so that a link doesn't let them back in.
    /// </summary>
    public async Task RemoveMember(Guid projectId, Guid userId)
    {
        await using var transaction = await LockProject(projectId);
        if (transaction is null) return;
        var removed = await dbContext.ProjectUsers.Where(pu => pu.ProjectId == projectId && pu.UserId == userId)
            .ExecuteDeleteAsync();
        if (removed > 0)
        {
            await dbContext.Database.ExecuteSqlAsync($"""
                INSERT INTO "RemovedProjectMembers" ("ProjectId", "UserId") VALUES ({projectId}, {userId})
                ON CONFLICT ("ProjectId", "UserId") DO NOTHING
                """);
        }

        await transaction.CommitAsync();
    }

    /// <summary>
    /// Call this before a manager adds people and commit after saving them, so that nobody joins through a link in between.
    /// </summary>
    public async Task<IDbContextTransaction> BeginAddingMembers(Guid projectId)
    {
        return await LockProject(projectId) ?? throw NotFoundException.ForType<Project>();
    }

    /// <summary>
    /// Call this when a manager adds people, so that they count as ordinary members again.
    /// </summary>
    public async Task ForgetRemoval(Guid projectId, params Guid[] userIds)
    {
        await dbContext.RemovedProjectMembers.Where(r => r.ProjectId == projectId && userIds.Contains(r.UserId))
            .ExecuteDeleteAsync();
    }

    /// <summary>
    /// Whether this person can join, without changing anything.
    /// </summary>
    private async Task<ProjectLinkAnswer> Check(ProjectLink link, Guid? userId)
    {
        var user = userId is null ? null : await dbContext.Users.AsNoTracking().SingleOrDefaultAsync(u => u.Id == userId);
        if (user?.CanLogin() is not true) user = null;

        // members are told so even when the link doesn't work any more
        if (user is not null && await dbContext.ProjectUsers.AnyAsync(pu => pu.ProjectId == link.ProjectId && pu.UserId == user.Id))
            return ProjectLinkAnswer.AlreadyMember;

        if (link.ReplacedAt is not null) return ProjectLinkAnswer.LinkNotFound;
        if (link.TurnedOffAt is not null) return ProjectLinkAnswer.TurnedOff;
        if (link.ExpiresAt <= DateTimeOffset.UtcNow) return ProjectLinkAnswer.Expired;
        if (!await CanManage(link.ProjectId, link.CreatedById)) return ProjectLinkAnswer.MakerIsNoManager;

        if (user is null) return ProjectLinkAnswer.LoginRequired;
        if (await dbContext.RemovedProjectMembers.AnyAsync(r => r.ProjectId == link.ProjectId && r.UserId == user.Id))
            return ProjectLinkAnswer.RemovedByManager;
        if (!HasVerifiedEmail(user, link.Role)) return ProjectLinkAnswer.EmailNotVerified;

        // someone who joined before and left still has their place
        var others = dbContext.ProjectLinkUses.Where(u => u.LinkId == link.Id && u.UserId != user.Id);
        if (await others.CountAsync(u => u.Status == ProjectLinkUseStatus.Joined) >= link.MaxPeople) return ProjectLinkAnswer.Full;

        if (link.RequiresApproval)
        {
            if (await dbContext.ProjectLinkUses.AnyAsync(u => u.LinkId == link.Id && u.UserId == user.Id && u.Status == ProjectLinkUseStatus.Waiting))
                return ProjectLinkAnswer.Waiting;
            if (await others.CountAsync(u => u.Status == ProjectLinkUseStatus.Waiting) >= MaxWaitingPeople) return ProjectLinkAnswer.Full;
        }

        return ProjectLinkAnswer.CanJoin;
    }

    private async Task<ProjectLinkView> View(Guid linkId, Guid? userId)
    {
        var link = await FindLink(linkId);
        if (link is null) return new(ProjectLinkAnswer.LinkNotFound);
        var answer = await Check(link, userId);
        if (answer is not (ProjectLinkAnswer.LoginRequired or ProjectLinkAnswer.CanJoin or ProjectLinkAnswer.AlreadyMember
            or ProjectLinkAnswer.Waiting or ProjectLinkAnswer.EmailNotVerified))
            return new(answer);

        var project = await dbContext.Projects.AsNoTracking().Where(p => p.Id == link.ProjectId)
            .Select(p => new { p.Name, p.Code, p.IsConfidential }).SingleOrDefaultAsync();
        if (project is null) return new(ProjectLinkAnswer.LinkNotFound);
        // when nobody said whether the project is confidential, it is treated as if it were
        if (answer == ProjectLinkAnswer.LoginRequired && project.IsConfidential != false) return new(answer);

        var invitedBy = await dbContext.Users.Where(u => u.Id == link.CreatedById).Select(u => u.Name).SingleOrDefaultAsync();
        return new(answer, link.Id, link.ProjectId, project.Name, project.Code, invitedBy, link.Role, link.RequiresApproval);
    }

    private async Task<ProjectLink?> FindLink(Guid linkId)
    {
        return await dbContext.ProjectLinks.AsNoTracking().SingleOrDefaultAsync(l => l.Id == linkId);
    }

    private async Task<ManagedProjectLink?> FindManagedLink(Guid projectId)
    {
        var link = await dbContext.ProjectLinks.AsNoTracking()
            .SingleOrDefaultAsync(l => l.ProjectId == projectId && l.ReplacedAt == null);
        if (link is null) return null;
        var uses = dbContext.ProjectLinkUses.Where(u => u.LinkId == link.Id);
        return new ManagedProjectLink(link.Id,
            keys.Create(link.Id),
            link.Role,
            link.ExpiresAt,
            link.MaxPeople,
            Joined: await uses.CountAsync(u => u.Status == ProjectLinkUseStatus.Joined),
            Waiting: await uses.CountAsync(u => u.Status == ProjectLinkUseStatus.Waiting),
            link.RequiresApproval,
            TurnedOff: link.TurnedOffAt is not null,
            MakerIsNoManager: !await CanManage(projectId, link.CreatedById));
    }

    private async Task SaveUse(Guid linkId, Guid userId, ProjectLinkUseStatus status)
    {
        await dbContext.Database.ExecuteSqlAsync($"""
            INSERT INTO "ProjectLinkUses" ("LinkId", "UserId", "Status") VALUES ({linkId}, {userId}, {(int)status})
            ON CONFLICT ("LinkId", "UserId") DO UPDATE SET "Status" = excluded."Status", "UpdatedDate" = now()
            """);
    }

    /// <summary>
    /// Project managers, admins of an organization that owns the project, and site admins.
    /// </summary>
    private async Task<bool> CanManage(Guid projectId, Guid userId)
    {
        return await dbContext.Users.AnyAsync(u => u.Id == userId && !u.Locked && (u.IsAdmin
            || dbContext.ProjectUsers.Any(pu => pu.ProjectId == projectId && pu.UserId == userId && pu.Role == ProjectRole.Manager)
            || dbContext.OrgProjects.Any(op => op.ProjectId == projectId
                && dbContext.OrgMembers.Any(om => om.OrgId == op.OrgId && om.UserId == userId && om.Role == OrgRole.Admin))));
    }

    private async Task AssertCanManage(Guid projectId, Guid userId)
    {
        if (!await CanManage(projectId, userId)) throw new UnauthorizedAccessException();
    }

    private static bool HasVerifiedEmail(User user, ProjectRole role)
    {
        try
        {
            user.AssertHasVerifiedEmailForRole(role);
            return true;
        }
        catch (Exception e) when (e is ProjectMembersMustBeVerified or ProjectMembersMustBeVerifiedForRole)
        {
            return false;
        }
    }

    /// <summary>
    /// Starts a transaction that holds the project's row, or returns null when there is no such project.
    /// NO KEY, because saving a word's change only needs the project to exist, and must not wait for this.
    /// </summary>
    private async Task<IDbContextTransaction?> LockProject(Guid projectId)
    {
        // read committed, so that every query after the lock sees what others committed while we waited
        var transaction = await dbContext.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var locked = await dbContext.Database.SqlQuery<Guid>($"""
            SELECT "Id" FROM "Projects" WHERE "Id" = {projectId} AND "DeletedDate" IS NULL FOR NO KEY UPDATE
            """).ToListAsync();
        if (locked.Count > 0) return transaction;
        await transaction.DisposeAsync();
        return null;
    }

    private void AssertEnabled()
    {
        if (!Enabled) throw NotFoundException.ForType<ProjectLink>();
    }
}
