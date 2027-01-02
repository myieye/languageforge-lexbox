using System.Collections.Concurrent;
using System.Text.Json;
using LexBoxApi;
using LexBoxApi.Auth;
using LexBoxApi.Config;
using LexBoxApi.Jobs;
using LexBoxApi.Services.Email;
using LexBoxApi.Services.ProjectLinks;
using LexCore.Entities;
using LexData;
using LexData.Configuration;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using Quartz;
using SIL.Harmony.Core;
using Testing.Fixtures;

namespace Testing.LexBoxApi.Services;

[Collection(nameof(TestingServicesFixture))]
[Trait("Category", "RequiresDb")]
public class ProjectLinkMailerTests(TestingServicesFixture testing) : IAsyncLifetime
{
    private static readonly ProjectLinkKeys Keys = new(Options.Create(JwtOptions.TestingOptions));
    private static readonly TimeSpan Soon = TimeSpan.FromSeconds(20);

    private readonly ServiceProvider _services = testing.ConfigureServices();
    private readonly List<Guid> _userIds = [];
    private readonly List<Guid> _projectIds = [];
    private readonly Guid _orgId = Guid.NewGuid();
    private readonly ConcurrentQueue<Mail> _mails = [];
    private readonly Mock<IEmailService> _emailService = new(MockBehavior.Strict);
    private LexBoxDbContext _db = null!;
    private Func<User, Task> _whileSending = _ => Task.CompletedTask;
    private Guid _projectId;
    private Guid _manager;

    private record Mail(Guid To, string ProjectName, string ProjectCode, int Count);

    public async Task InitializeAsync()
    {
        _db = NewDbContext();
        _emailService.Setup(s => s.SendPeopleWaitingEmail(It.IsAny<User>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<int>()))
            .Returns(async (User to, string name, string code, int count) =>
            {
                await _whileSending(to);
                _mails.Enqueue(new(to.Id, name, code, count));
            });
        _manager = await AddUser();
        _projectId = await AddProject();
    }

    public async Task DisposeAsync()
    {
        await _db.Set<ServerCommit>().Where(c => _projectIds.Contains(c.ProjectId)).ExecuteDeleteAsync();
        await _db.Projects.IgnoreQueryFilters().Where(p => _projectIds.Contains(p.Id)).ExecuteDeleteAsync();
        await _db.Orgs.Where(o => o.Id == _orgId).ExecuteDeleteAsync();
        await _db.Users.Where(u => _userIds.Contains(u.Id)).ExecuteDeleteAsync();
        await _db.DisposeAsync();
        await _services.DisposeAsync();
    }

    private LexBoxDbContext NewDbContext() => _services.GetRequiredService<IDbContextFactory<LexBoxDbContext>>().CreateDbContext();

    private static ProjectLinkService ServiceWith(LexBoxDbContext db) =>
        new(db, Keys, new ProjectLinkLimits(), Options.Create(new ProjectLinksConfig { Enabled = true }));

    private async Task<T> Request<T>(Func<ProjectLinkService, Task<T>> action)
    {
        await using var db = NewDbContext();
        return await action(ServiceWith(db));
    }

    // every server has its own connection
    private async Task RunJob()
    {
        await using var db = NewDbContext();
        await new ProjectLinkMailer(db, ServiceWith(db), _emailService.Object, Options.Create(new ProjectLinksConfig { Enabled = true }),
            NullLogger<ProjectLinkMailer>.Instance).MailManagers();
    }

    private async Task<Mail[]> MailsOfOneRun()
    {
        _mails.Clear();
        await RunJob();
        return [.._mails];
    }

    private async Task<Guid> AddUser(Action<User>? change = null)
    {
        var id = Guid.NewGuid();
        var user = new User
        {
            Id = id, Name = $"visit evil.example {id:N}", Email = $"{id:N}@example.test", EmailVerified = true, CanCreateProjects = false, IsAdmin = false,
            PasswordHash = "", Salt = ""
        };
        change?.Invoke(user);
        _db.Add(user);
        await _db.SaveChangesAsync();
        _db.ChangeTracker.Clear();
        _userIds.Add(id);
        return id;
    }

    private async Task<Guid> AddProject()
    {
        var id = Guid.NewGuid();
        _projectIds.Add(id);
        _db.Add(new Project
        {
            Id = id, Code = $"mails-{id:N}", Name = "A project with mails", IsConfidential = true, LastCommit = null, RetentionPolicy = RetentionPolicy.Dev,
            Type = ProjectType.FLEx, Organizations = [], Users = [new() { UserId = _manager, Role = ProjectRole.Manager }],
        });
        _db.Add(new ServerCommit(Guid.NewGuid())
        {
            ClientId = Guid.NewGuid(), HybridDateTime = new HybridDateTime(DateTimeOffset.UtcNow, 0), ProjectId = id, ChangeEntities = []
        });
        await _db.SaveChangesAsync();
        _db.ChangeTracker.Clear();
        return id;
    }

    private async Task AddMember(Guid userId, ProjectRole role)
    {
        _db.Add(new ProjectUsers { ProjectId = _projectId, UserId = userId, Role = role });
        await _db.SaveChangesAsync();
        _db.ChangeTracker.Clear();
    }

    private async Task AddOrgWithAdmin(Guid admin)
    {
        _db.Add(new Organization
        {
            Id = _orgId, Name = $"Org {_orgId:N}", Members = [new() { UserId = admin, Role = OrgRole.Admin, OrgId = _orgId }], Projects = []
        });
        _db.Add(new OrgProjects { OrgId = _orgId, ProjectId = _projectId });
        await _db.SaveChangesAsync();
        _db.ChangeTracker.Clear();
    }

    private Task<ManagedProjectLink> CreateLink(Guid? by = null, Guid? project = null)
        => Request(s => s.CreateLink(project ?? _projectId, by ?? _manager, new() { RequiresApproval = true }));

    private async Task<Guid> Ask(ManagedProjectLink link, TimeSpan? ago = null)
    {
        var user = await AddUser();
        (await Request(s => s.Join(link.Key, user))).Should().Be(ProjectLinkAnswer.Waiting);
        await SetAsked(user, ago ?? ProjectLinkMailer.TimeToAnswer);
        return user;
    }

    private async Task SetAsked(Guid user, TimeSpan ago) => await _db.ProjectLinkUses.Where(u => u.UserId == user)
        .ExecuteUpdateAsync(u => u.SetProperty(x => x.UpdatedDate, DateTimeOffset.UtcNow - ago));

    private async Task LetADayPass()
    {
        await _db.ProjectLinks.Where(l => l.ProjectId == _projectId).ExecuteUpdateAsync(l => l.SetProperty(x => x.ManagersMailedAt, x => x.ManagersMailedAt!.Value.AddDays(-1)));
        await _db.ProjectLinkUses.Where(u => _userIds.Contains(u.UserId)).ExecuteUpdateAsync(u => u.SetProperty(x => x.UpdatedDate, x => x.UpdatedDate.AddDays(-1)));
    }

    private string ProjectCode => $"mails-{_projectId:N}";

    [Fact]
    public async Task ManagersGetOneMailForEveryoneWhoWaits()
    {
        var link = await CreateLink();
        for (var i = 0; i < 5; i++) await Ask(link);
        var second = await AddUser();
        await AddMember(second, ProjectRole.Manager);
        await AddMember(await AddUser(), ProjectRole.Editor);

        var mails = await MailsOfOneRun();

        mails.Should().BeEquivalentTo([
            new Mail(_manager, "A project with mails", ProjectCode, 5),
            new Mail(second, "A project with mails", ProjectCode, 5)
        ]);
        (await MailsOfOneRun()).Should().BeEmpty();
    }

    [Fact]
    public async Task AMailHasNoKeyAndNothingThatTheWaitingPersonWrote()
    {
        var link = await CreateLink();
        await Ask(link);
        await RunJob();
        var sent = _mails.Should().ContainSingle().Subject;

        var content = JsonSerializer.Serialize(new PeopleWaitingEmail("Manager", sent.ProjectName, sent.ProjectCode, sent.Count));

        content.Should().NotContain(link.Key).And.NotContain(link.Id.ToString()).And.NotContain("evil").And.NotContain("example.test");
    }

    [Fact]
    public async Task TwoServersAtOnceSendOneMail()
    {
        await Ask(await CreateLink());
        var sending = new TaskCompletionSource();
        var goOn = new TaskCompletionSource();
        _whileSending = async _ =>
        {
            sending.TrySetResult();
            await goOn.Task;
        };

        var first = Task.Run(RunJob);
        await sending.Task.WaitAsync(Soon);
        await RunJob().WaitAsync(Soon); // doesn't wait for the first one either
        goOn.SetResult();
        await first.WaitAsync(Soon);
        await RunJob();

        _mails.Should().ContainSingle();
    }

    [Fact]
    public async Task ManyServersAtOnceSendOneMailPerProject()
    {
        await Ask(await CreateLink());
        var other = await AddProject();
        await Ask(await CreateLink(project: other));

        await Task.WhenAll(Enumerable.Range(0, 10).Select(_ => Task.Run(RunJob))).WaitAsync(Soon);

        _mails.Select(m => m.ProjectCode).Should().BeEquivalentTo(ProjectCode, $"mails-{other:N}");
    }

    [Fact]
    public async Task AServerThatStopsWhileSendingDoesNotStopTheNextOne()
    {
        await Ask(await CreateLink());
        await using (var db = NewDbContext())
        {
            await db.Database.OpenConnectionAsync();
            var server = (await db.Database.SqlQuery<int>($"SELECT pg_backend_pid()").ToListAsync()).Single();
            // the mail gets lost together with the server and its connection
            _emailService.Setup(s => s.SendPeopleWaitingEmail(It.IsAny<User>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<int>()))
                .Returns(async () =>
                {
                    await _db.Database.ExecuteSqlAsync($"SELECT pg_terminate_backend({server})");
                    throw new IOException("stopped");
                });
            var stopped = new ProjectLinkMailer(db, ServiceWith(db), _emailService.Object,
                Options.Create(new ProjectLinksConfig { Enabled = true }), NullLogger<ProjectLinkMailer>.Instance);
            await FluentActions.Awaiting(() => stopped.MailManagers()).Should().ThrowAsync<Exception>();
        }

        var sent = 0;
        _emailService.Setup(s => s.SendPeopleWaitingEmail(It.IsAny<User>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<int>()))
            .Returns(() =>
            {
                sent++;
                return Task.CompletedTask;
            });
        await RunJob();
        sent.Should().Be(1);
    }

    [Fact]
    public async Task TriesAgainWhenNobodyCouldBeMailed()
    {
        await Ask(await CreateLink());
        _whileSending = _ => throw new HttpRequestException("no mail server");
        (await MailsOfOneRun()).Should().BeEmpty();

        _whileSending = _ => Task.CompletedTask;
        (await MailsOfOneRun()).Should().ContainSingle();
    }

    [Fact]
    public async Task OneManagerWhoCannotBeMailedDoesNotBringTheOthersAMailEveryTime()
    {
        var broken = await AddUser();
        await AddMember(broken, ProjectRole.Manager);
        await Ask(await CreateLink());
        _whileSending = to => to.Id == broken ? throw new FormatException("bad address") : Task.CompletedTask;

        (await MailsOfOneRun()).Should().ContainSingle().Which.To.Should().Be(_manager);
        (await MailsOfOneRun()).Should().BeEmpty();
    }

    [Fact]
    public async Task AtMostOneMailADayAndOnlyWhenSomeoneNewWaits()
    {
        var link = await CreateLink();
        await Ask(link);
        (await MailsOfOneRun()).Should().ContainSingle();

        await Ask(link);
        (await MailsOfOneRun()).Should().BeEmpty();
        await LetADayPass();
        (await MailsOfOneRun()).Should().ContainSingle().Which.Count.Should().Be(2);

        await LetADayPass();
        await LetADayPass();
        (await MailsOfOneRun()).Should().BeEmpty();
        await Ask(link);
        (await MailsOfOneRun()).Should().ContainSingle().Which.Count.Should().Be(3);
    }

    [Fact]
    public async Task ALinkThatEndsBeforeTheNextMailBringsOneSooner()
    {
        var link = await Request(s => s.CreateLink(_projectId, _manager, new() { RequiresApproval = true, Days = 1 }));
        await Ask(link);
        (await MailsOfOneRun()).Should().ContainSingle();
        await Ask(link);
        (await MailsOfOneRun()).Should().BeEmpty();

        await SetMailed(ProjectLinkMailer.TimeBetweenLastMails);

        (await MailsOfOneRun()).Should().BeEmpty("the link still works when a day has passed");
        await _db.ProjectLinks.Where(l => l.Id == link.Id).ExecuteUpdateAsync(l => l.SetProperty(x => x.ExpiresAt, DateTimeOffset.UtcNow.AddHours(17)));
        (await MailsOfOneRun()).Should().ContainSingle().Which.Count.Should().Be(2);
        (await MailsOfOneRun()).Should().BeEmpty();
    }

    private async Task SetMailed(TimeSpan ago) => await _db.ProjectLinks.Where(l => l.ProjectId == _projectId)
        .ExecuteUpdateAsync(l => l.SetProperty(x => x.ManagersMailedAt, DateTimeOffset.UtcNow - ago));

    [Fact]
    public async Task ANewLinkDoesNotBringAnotherMailTheSameDay()
    {
        await Ask(await CreateLink());
        (await MailsOfOneRun()).Should().ContainSingle();

        await Ask(await CreateLink());
        (await MailsOfOneRun()).Should().BeEmpty();

        await LetADayPass();
        (await MailsOfOneRun()).Should().ContainSingle().Which.Count.Should().Be(1);
    }

    [Fact]
    public async Task SomeoneWhoAskedWhileTheLastMailWentOutIsInTheNextOne()
    {
        var link = await CreateLink();
        await Ask(link);
        await RunJob();
        // asked before the mail, but saved after it was counted
        await Ask(link, ago: TimeSpan.FromMinutes(2));

        await LetADayPass();

        (await MailsOfOneRun()).Should().ContainSingle().Which.Count.Should().Be(2);
    }

    [Fact]
    public async Task ManagersHaveAFewMinutesToAnswerFirst()
    {
        var link = await CreateLink();
        var approved = await Ask(link, ago: TimeSpan.Zero);
        var declined = await Ask(link, ago: TimeSpan.Zero);
        var added = await Ask(link, ago: TimeSpan.Zero);
        var gone = await Ask(link, ago: TimeSpan.Zero);
        (await MailsOfOneRun()).Should().BeEmpty();

        (await Request(s => s.Approve(_projectId, _manager, link.Id, approved))).Should().Be(ProjectLinkAnswer.Joined);
        await Request(async s =>
        {
            await s.Decline(_projectId, _manager, link.Id, declined);
            return true;
        });
        await AddMember(added, ProjectRole.Editor);
        await _db.Users.Where(u => u.Id == gone).ExecuteDeleteAsync();
        foreach (var user in new[] { approved, declined, added }) await SetAsked(user, ProjectLinkMailer.TimeToAnswer);

        (await MailsOfOneRun()).Should().BeEmpty();
    }

    [Theory]
    [InlineData("off")]
    [InlineData("expired")]
    [InlineData("replaced")]
    [InlineData("maker")]
    [InlineData("deleted")]
    [InlineData("full")]
    public async Task NoMailWhenTheLinkStoppedWorkingMeanwhile(string how)
    {
        var maker = await AddUser();
        await AddMember(maker, ProjectRole.Manager);
        var link = await Request(s => s.CreateLink(_projectId, maker, new() { RequiresApproval = true, MaxPeople = 1 }));
        var first = await Ask(link);
        await Ask(link);
        var links = _db.ProjectLinks.Where(l => l.Id == link.Id);
        switch (how)
        {
            case "off": await Request(s => s.TurnLink(_projectId, _manager, link.Id, false)); break;
            case "expired": await links.ExecuteUpdateAsync(l => l.SetProperty(x => x.ExpiresAt, DateTimeOffset.UtcNow)); break;
            case "replaced": await CreateLink(); break;
            case "full": await Request(s => s.Approve(_projectId, _manager, link.Id, first)); break;
            case "maker":
                await _db.ProjectUsers.Where(pu => pu.UserId == maker).ExecuteUpdateAsync(pu => pu.SetProperty(x => x.Role, ProjectRole.Editor));
                break;
            case "deleted":
                await _db.Projects.Where(p => p.Id == _projectId).ExecuteUpdateAsync(p => p.SetProperty(x => x.DeletedDate, DateTimeOffset.UtcNow));
                break;
        }

        (await MailsOfOneRun()).Should().BeEmpty();

        if (how != "off") return;
        await Request(s => s.TurnLink(_projectId, _manager, link.Id, true));
        (await MailsOfOneRun()).Should().HaveCount(2);
    }

    [Fact]
    public async Task ALinkThatIsTurnedOffWhileOtherMailsGoOutBringsNoMail()
    {
        var other = await AddProject();
        var links = new[] { await CreateLink(), await CreateLink(project: other) };
        foreach (var link in links) await Ask(link);
        // whichever project comes first, the link of the other one is turned off meanwhile
        _whileSending = async _ => await _db.ProjectLinks.Where(l => links.Select(x => x.Id).Contains(l.Id))
            .ExecuteUpdateAsync(l => l.SetProperty(x => x.TurnedOffAt, DateTimeOffset.UtcNow));

        (await MailsOfOneRun()).Should().ContainSingle();
    }

    [Fact]
    public async Task OnlyManagersWithAVerifiedAddressGetMails()
    {
        await AddMember(await AddUser(u => u.EmailVerified = false), ProjectRole.Manager);
        await AddMember(await AddUser(u => u.Locked = true), ProjectRole.Manager);
        await AddMember(await AddUser(u => { u.Email = null; u.Username = $"{u.Id:N}"; }), ProjectRole.Manager);
        await AddOrgWithAdmin(await AddUser());
        await AddUser(u => u.IsAdmin = true);
        await Ask(await CreateLink());

        (await MailsOfOneRun()).Select(m => m.To).Should().Equal(_manager);
    }

    [Fact]
    public async Task AnOrganizationAdminGetsMailsAboutTheirOwnLink()
    {
        var admin = await AddUser();
        await AddOrgWithAdmin(admin);
        await Ask(await CreateLink(by: admin));

        (await MailsOfOneRun()).Select(m => m.To).Should().BeEquivalentTo([_manager, admin]);
    }

    [Fact]
    public async Task OrganizationAdminsGetTheMailWhenNoManagerCan()
    {
        var admin = await AddUser();
        await AddOrgWithAdmin(admin);
        await Ask(await CreateLink());
        await _db.Users.Where(u => u.Id == _manager).ExecuteUpdateAsync(u => u.SetProperty(x => x.EmailVerified, false));

        (await MailsOfOneRun()).Select(m => m.To).Should().Equal(admin);
    }

    [Fact]
    public async Task TheSchedulerOnlyKnowsTheJobWhenLinksAreSwitchedOn()
    {
        await Ask(await CreateLink());

        await using (var off = StartServer(linksEnabled: false))
        {
            var scheduler = await off.GetRequiredService<ISchedulerFactory>().GetScheduler();
            (await scheduler.GetJobDetail(CleanupResetBackupJob.Key)).Should().NotBeNull();
            (await scheduler.GetJobDetail(ProjectLinkMailJob.Key)).Should().BeNull();
            await scheduler.Shutdown();
        }

        await using var on = StartServer(linksEnabled: true);
        var onScheduler = await on.GetRequiredService<ISchedulerFactory>().GetScheduler();
        (await onScheduler.GetTriggersOfJob(ProjectLinkMailJob.Key)).Should().ContainSingle();
        var mailed = new TaskCompletionSource();
        _whileSending = _ =>
        {
            mailed.TrySetResult();
            return Task.CompletedTask;
        };
        await onScheduler.Start();
        await onScheduler.TriggerJob(ProjectLinkMailJob.Key);
        await mailed.Task.WaitAsync(Soon);
        await onScheduler.Shutdown(waitForJobsToComplete: true);
    }

    private ServiceProvider StartServer(bool linksEnabled)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["DbConfig:LexBoxConnectionString"] = _services.GetRequiredService<IOptions<DbConfig>>().Value.LexBoxConnectionString,
            ["ProjectLinks:Enabled"] = linksEnabled.ToString(),
        }).Build();
        return testing.ConfigureServices(services =>
        {
            services.AddScoped(s => s.GetRequiredService<IDbContextFactory<LexBoxDbContext>>().CreateDbContext());
            services.AddSingleton(Options.Create(new ProjectLinksConfig { Enabled = linksEnabled }));
            services.AddSingleton(Keys);
            services.AddSingleton<ProjectLinkLimits>();
            services.AddScoped<ProjectLinkService>();
            services.AddScoped<ProjectLinkMailer>();
            services.AddSingleton(_emailService.Object);
            services.AddScheduledTasks(configuration);
        });
    }
}
