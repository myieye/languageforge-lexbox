using LexBoxApi.Config;
using LexBoxApi.Services.Email;
using LexCore.Entities;
using LexData;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace LexBoxApi.Services.ProjectLinks;

/// <summary>
/// Tells managers that people wait for their approval: at most one mail a day about each project, a few on the last day of
/// its link, and only when someone new waits. The mail only says how many wait, because people choose their own names.
/// </summary>
public class ProjectLinkMailer(
    LexBoxDbContext dbContext,
    ProjectLinkService projectLinks,
    IEmailService emailService,
    IOptions<ProjectLinksConfig> config,
    ILogger<ProjectLinkMailer> logger)
{
    /// <summary>
    /// Leaves a manager who is looking at the project time to answer. It also makes up for someone who asked while the
    /// last mail went out: until then nobody could see them.
    /// </summary>
    public static readonly TimeSpan TimeToAnswer = TimeSpan.FromMinutes(10);
    public static readonly TimeSpan TimeBetweenMails = TimeSpan.FromDays(1);
    /// <summary>
    /// When the link would end before the next mail. After that nobody can be approved.
    /// </summary>
    public static readonly TimeSpan TimeBetweenLastMails = TimeSpan.FromHours(6);

    // any number that no other lock of this database uses
    private const long LockId = 0x50726F6A4C696E6B;

    public async Task MailManagers(CancellationToken cancellationToken = default)
    {
        if (!config.Value.Enabled) return;

        // the lock belongs to the connection, so it also ends when this server stops halfway
        await dbContext.Database.OpenConnectionAsync(cancellationToken);
        try
        {
            if (!await TryLock(cancellationToken)) return; // another server is sending
            try
            {
                foreach (var linkId in await FindLinksToMailAbout(cancellationToken))
                {
                    try
                    {
                        await MailManagers(linkId, cancellationToken);
                    }
                    catch (Exception e) when (e is not OperationCanceledException)
                    {
                        logger.LogError(e, "Failed to mail the managers about people waiting for project link {LinkId}", linkId);
                    }
                }
            }
            finally
            {
                await dbContext.Database.ExecuteSqlAsync($"SELECT pg_advisory_unlock({LockId})", CancellationToken.None);
            }
        }
        finally
        {
            await dbContext.Database.CloseConnectionAsync();
        }
    }

    private async Task<bool> TryLock(CancellationToken cancellationToken)
    {
        return (await dbContext.Database.SqlQuery<bool>($"SELECT pg_try_advisory_lock({LockId})").ToListAsync(cancellationToken)).Single();
    }

    private async Task<List<Guid>> FindLinksToMailAbout(CancellationToken cancellationToken)
    {
        return await LinksToMailAbout(DateTimeOffset.UtcNow).Select(l => l.Id).ToListAsync(cancellationToken);
    }

    /// <summary>
    /// Links with which a manager can approve people now, where someone waits whom no mail has counted yet.
    /// </summary>
    private IQueryable<ProjectLink> LinksToMailAbout(DateTimeOffset now)
    {
        var askedBefore = now - TimeToAnswer;
        var aDayAgo = now - TimeBetweenMails;
        var someHoursAgo = now - TimeBetweenLastMails;
        return dbContext.ProjectLinks.AsNoTracking()
            .Where(l => l.ReplacedAt == null && l.TurnedOffAt == null && l.ExpiresAt > now)
            .Where(l => dbContext.ProjectLinkUses.Count(u => u.LinkId == l.Id && u.Status == ProjectLinkUseStatus.Joined) < l.MaxPeople)
            // earlier links count too, or every new link would bring another mail
            .Where(l => !dbContext.ProjectLinks.Any(other => other.ProjectId == l.ProjectId && other.ManagersMailedAt > aDayAgo
                && (other.ManagersMailedAt > someHoursAgo || l.ExpiresAt >= other.ManagersMailedAt.Value + TimeBetweenMails)))
            .Where(l => dbContext.ProjectLinkUses.Any(u => u.LinkId == l.Id && u.Status == ProjectLinkUseStatus.Waiting
                && u.UpdatedDate <= askedBefore
                && (l.ManagersMailedAt == null || u.UpdatedDate > l.ManagersMailedAt.Value - TimeToAnswer)
                && !dbContext.ProjectUsers.Any(pu => pu.ProjectId == l.ProjectId && pu.UserId == u.UserId)));
    }

    private async Task MailManagers(Guid linkId, CancellationToken cancellationToken)
    {
        // again, because sending the mails before this one may have taken a while
        var now = DateTimeOffset.UtcNow;
        var link = await LinksToMailAbout(now).Include(l => l.Project).SingleOrDefaultAsync(l => l.Id == linkId, cancellationToken);
        if (link?.Project is not { } project || !await projectLinks.CanManage(link.ProjectId, link.CreatedById)) return;

        var waiting = await projectLinks.WaitingUses(link.ProjectId).CountAsync(u => u.LinkId == linkId, cancellationToken);
        var mailed = 0;
        foreach (var manager in await FindManagers(link, cancellationToken))
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                await emailService.SendPeopleWaitingEmail(manager, project.Name, project.Code, waiting);
                mailed++;
            }
            catch (Exception e)
            {
                logger.LogError(e, "Failed to mail manager {UserId} about people waiting for project link {LinkId}", manager.Id, linkId);
            }
        }

        // Only after sending, so that a server that stops halfway causes a second mail and not a missing one.
        // When nobody could be mailed the next run tries again. When someone was, the others would get it twice.
        if (mailed == 0) return;
        await dbContext.ProjectLinks.Where(l => l.Id == linkId)
            .ExecuteUpdateAsync(l => l.SetProperty(x => x.ManagersMailedAt, now), CancellationToken.None);
    }

    /// <summary>
    /// The project's managers and the person who made the link. Admins of an organization that owns the project only when
    /// that leaves nobody, because they may have hundreds of projects.
    /// </summary>
    private async Task<List<User>> FindManagers(ProjectLink link, CancellationToken cancellationToken)
    {
        var withAddress = dbContext.Users.AsNoTracking().Where(u => !u.Locked && u.EmailVerified && u.Email != null);
        var managers = await withAddress
            .Where(u => u.Id == link.CreatedById
                || dbContext.ProjectUsers.Any(pu => pu.ProjectId == link.ProjectId && pu.UserId == u.Id && pu.Role == ProjectRole.Manager))
            .ToListAsync(cancellationToken);
        if (managers.Count > 0) return managers;
        return await withAddress
            .Where(u => dbContext.OrgProjects.Any(op => op.ProjectId == link.ProjectId
                && dbContext.OrgMembers.Any(om => om.OrgId == op.OrgId && om.UserId == u.Id && om.Role == OrgRole.Admin)))
            .ToListAsync(cancellationToken);
    }
}
