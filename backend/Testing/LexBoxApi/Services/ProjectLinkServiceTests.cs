using System.ComponentModel.DataAnnotations;
using LexBoxApi.Auth;
using LexBoxApi.Config;
using LexBoxApi.GraphQL;
using LexBoxApi.Models.Project;
using LexBoxApi.Services.Email;
using LexBoxApi.Services.ProjectLinks;
using LexCore.Entities;
using LexCore.Exceptions;
using LexCore.ServiceInterfaces;
using LexData;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Query;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Moq;
using SIL.Harmony.Core;
using Testing.Fixtures;
using static LexBoxApi.Services.ProjectLinks.ProjectLinkAnswer;

namespace Testing.LexBoxApi.Services;

[Collection(nameof(TestingServicesFixture))]
[Trait("Category", "RequiresDb")]
public class ProjectLinkServiceTests : IAsyncLifetime
{
    // each one needs a connection, and Postgres allows 100 for all tests together
    private const int PeopleAtOnce = 40;
    private static readonly ProjectLinkKeys Keys = new(Options.Create(JwtOptions.TestingOptions));

    private readonly ServiceProvider _services;
    private readonly LexBoxDbContext _db;
    private readonly List<Guid> _userIds = [];
    private readonly Guid _projectId = Guid.NewGuid();
    private readonly Guid _orgId = Guid.NewGuid();
    private Guid _manager;

    public ProjectLinkServiceTests(TestingServicesFixture testing)
    {
        _services = testing.ConfigureServices();
        _db = NewDbContext();
    }

    private LexBoxDbContext NewDbContext() => _services.GetRequiredService<IDbContextFactory<LexBoxDbContext>>().CreateDbContext();

    // every request has its own database context
    private async Task<T> Request<T>(Func<ProjectLinkService, Task<T>> action)
    {
        await using var db = NewDbContext();
        return await action(ServiceWith(db));
    }

    // slow, so that a slow test doesn't get tries back
    private readonly ProjectLinkLimits _limits = new(TimeSpan.FromDays(1));
    private ProjectLinkService ServiceWith(LexBoxDbContext db) => new(db, Keys, _limits, Options.Create(new ProjectLinksConfig { Enabled = true }));

    private Task<ManagedProjectLink> CreateLink(CreateProjectLinkInput? input = null, Guid? by = null)
        => Request(s => s.CreateLink(_projectId, by ?? _manager, input ?? new()));
    private async Task<ManagedProjectLink> Turn(ProjectLinkService service, bool on, Guid? by = null, Guid? linkId = null) => await service.TurnLink(_projectId,
        by ?? _manager,
        linkId ?? await CurrentLinkId(),
        on);
    private async Task<Guid> CurrentLinkId()
    {
        await using var db = NewDbContext();
        return await db.ProjectLinks.Where(l => l.ProjectId == _projectId && l.ReplacedAt == null).Select(l => l.Id).SingleOrDefaultAsync();
    }
    private Task<ProjectLinkAnswer> Join(ManagedProjectLink link, Guid user) => Request(s => s.Join(link.Key, user));
    private Task<ProjectLinkView> Open(ManagedProjectLink link, Guid? user) => Request(s => s.OpenLink(link.Key, user));
    private Task<bool> Remove(Guid user) => Request(async s =>
    {
        await s.RemoveMember(_projectId, user);
        return true;
    });

    private async Task<ProjectRole?> RoleOf(Guid user)
        => (await _db.ProjectUsers.AsNoTracking().SingleOrDefaultAsync(pu => pu.ProjectId == _projectId && pu.UserId == user))?.Role;

    public async Task InitializeAsync()
    {
        _manager = await AddUser();
        _db.Add(new Project
        {
            Id = _projectId,
            Code = $"links-{_projectId:N}",
            Name = "A project with links",
            IsConfidential = false,
            LastCommit = null,
            RetentionPolicy = RetentionPolicy.Dev,
            Type = ProjectType.FLEx,
            Organizations = [],
            Users = [new() { UserId = _manager, Role = ProjectRole.Manager }],
        });
        _db.Add(NewCommit());
        await _db.SaveChangesAsync();
        _db.ChangeTracker.Clear();
    }

    public async Task DisposeAsync()
    {
        await _db.Set<ServerCommit>().Where(c => c.ProjectId == _projectId).ExecuteDeleteAsync();
        await _db.Projects.IgnoreQueryFilters().Where(p => p.Id == _projectId).ExecuteDeleteAsync();
        await _db.Orgs.Where(o => o.Id == _orgId).ExecuteDeleteAsync();
        await _db.Users.Where(u => _userIds.Contains(u.Id)).ExecuteDeleteAsync();
        await _db.DisposeAsync();
        await _services.DisposeAsync();
    }

    private ServerCommit NewCommit() => new(Guid.NewGuid())
    {
        ClientId = Guid.NewGuid(),
        HybridDateTime = new HybridDateTime(DateTimeOffset.UtcNow, 0),
        ProjectId = _projectId,
        ChangeEntities = []
    };

    private async Task<Guid> AddUser(Action<User>? change = null) => (await AddUsers(1, change)).Single();

    private async Task<Guid[]> AddUsers(int count, Action<User>? change = null)
    {
        var users = Enumerable.Range(0, count).Select(_ =>
        {
            var id = Guid.NewGuid();
            var user = new User
            {
                Id = id,
                Name = $"Person {id:N}",
                Email = $"{id:N}@example.test",
                EmailVerified = true,
                CanCreateProjects = false,
                IsAdmin = false,
                PasswordHash = "",
                Salt = ""
            };
            change?.Invoke(user);
            return user;
        }).ToArray();
        _db.AddRange(users.AsEnumerable());
        await _db.SaveChangesAsync();
        _db.ChangeTracker.Clear();
        _userIds.AddRange(users.Select(u => u.Id));
        return [..users.Select(u => u.Id)];
    }

    private async Task SetExpired(ManagedProjectLink link)
        => await _db.ProjectLinks.Where(l => l.Id == link.Id)
            .ExecuteUpdateAsync(l => l.SetProperty(x => x.ExpiresAt, DateTimeOffset.UtcNow.AddSeconds(-1)));

    [Fact]
    public async Task JoinsWithTheRoleOfTheLink()
    {
        var link = await CreateLink(new() { Role = ProjectRole.Observer });
        var user = await AddUser();

        (await Join(link, user)).Should().Be(Joined);

        (await RoleOf(user)).Should().Be(ProjectRole.Observer);
        (await Request(s => s.GetLink(_projectId, _manager)))!.Joined.Should().Be(1);
    }

    [Fact]
    public async Task OpeningALinkNeverJoins()
    {
        var link = await CreateLink();
        var user = await AddUser();

        var view = await Open(link, user);

        view.Answer.Should().Be(CanJoin);
        view.ProjectName.Should().Be("A project with links");
        view.Role.Should().Be(ProjectRole.EditorLite);
        (await RoleOf(user)).Should().BeNull();
        (await Request(s => s.GetLink(_projectId, _manager)))!.Joined.Should().Be(0);
    }

    [Fact]
    public async Task AMemberIsToldSoAndNothingChanges()
    {
        var link = await CreateLink(new() { MaxPeople = 1 });
        (await Join(link, await AddUser())).Should().Be(Joined);
        await SetExpired(link);

        (await Join(link, _manager)).Should().Be(AlreadyMember);

        (await RoleOf(_manager)).Should().Be(ProjectRole.Manager);
        (await Request(s => s.GetLink(_projectId, _manager)))!.Joined.Should().Be(1);
        (await Open(link, _manager)).ProjectName.Should().NotBeNull();
    }

    [Fact]
    public async Task TurningALinkOffCanBeUndone()
    {
        var link = await CreateLink();
        var user = await AddUser();

        (await Request(s => Turn(s, false, _manager))).TurnedOff.Should().BeTrue();
        (await Join(link, user)).Should().Be(TurnedOff);
        (await Open(link, user)).Should().Be(new ProjectLinkView(TurnedOff), "the project isn't named");
        (await Request(s => Turn(s, true, _manager))).TurnedOff.Should().BeFalse();

        (await Join(link, user)).Should().Be(Joined);
    }

    [Fact]
    public async Task ANewLinkEndsTheOldOneForGood()
    {
        var oldLink = await CreateLink();
        var newLink = await CreateLink();
        var user = await AddUser();

        await Request(s => Turn(s, true, _manager));

        (await Join(oldLink, user)).Should().Be(LinkNotFound);
        (await Join(newLink, user)).Should().Be(Joined);
    }

    [Fact]
    public async Task AManagerWhoStillSeesTheOldLinkDoesNotTurnTheNewOneOff()
    {
        var oldLink = await CreateLink();
        var newLink = await CreateLink();

        await FluentActions.Awaiting(() => Request(s => Turn(s, false, linkId: oldLink.Id))).Should().ThrowAsync<NotFoundException>();

        (await Join(newLink, await AddUser())).Should().Be(Joined);
    }

    [Fact]
    public async Task AnExpiredLinkDoesNotWork()
    {
        var link = await CreateLink();
        await SetExpired(link);
        (await Join(link, await AddUser())).Should().Be(Expired);
    }

    [Fact]
    public async Task ALinkStopsWhenItsMakerIsNoManagerAnyMore()
    {
        var link = await CreateLink();
        await _db.ProjectUsers.Where(pu => pu.UserId == _manager)
            .ExecuteUpdateAsync(pu => pu.SetProperty(x => x.Role, ProjectRole.Editor));

        (await Join(link, await AddUser())).Should().Be(MakerIsNoManager);
        await FluentActions.Awaiting(() => CreateLink()).Should().ThrowAsync<UnauthorizedAccessException>();
    }

    [Fact]
    public async Task ALinkStopsWhenItsMakerIsLocked()
    {
        var link = await CreateLink();
        await _db.Users.Where(u => u.Id == _manager).ExecuteUpdateAsync(u => u.SetProperty(x => x.Locked, true));

        (await Join(link, await AddUser())).Should().Be(MakerIsNoManager);
        await FluentActions.Awaiting(() => CreateLink()).Should().ThrowAsync<UnauthorizedAccessException>();
    }

    [Fact]
    public async Task AnAdminOfAnOwningOrganizationCanMakeLinks()
    {
        var orgAdmin = await AddUser();
        var orgMember = await AddUser();
        _db.Add(new Organization { Id = _orgId, Name = $"Org {_orgId:N}", Members =
        [
            new() { UserId = orgAdmin, Role = OrgRole.Admin },
            new() { UserId = orgMember, Role = OrgRole.User },
        ], Projects = [] });
        _db.Add(new OrgProjects { OrgId = _orgId, ProjectId = _projectId });
        await _db.SaveChangesAsync();

        await FluentActions.Awaiting(() => CreateLink(by: orgMember)).Should().ThrowAsync<UnauthorizedAccessException>();
        var link = await CreateLink(by: orgAdmin);
        (await Join(link, await AddUser())).Should().Be(Joined);

        await _db.OrgProjects.Where(op => op.OrgId == _orgId).ExecuteDeleteAsync();
        (await Join(link, await AddUser())).Should().Be(MakerIsNoManager);
    }

    [Fact]
    public async Task ASiteAdminCanMakeLinks()
    {
        var link = await CreateLink(by: await AddUser(u => u.IsAdmin = true));
        (await Join(link, await AddUser())).Should().Be(Joined);
    }

    [Theory]
    [InlineData(ProjectRole.Editor)]
    [InlineData(ProjectRole.EditorLite)]
    public async Task OnlyManagersSeeAndChangeLinks(ProjectRole role)
    {
        await CreateLink();
        var member = await AddUser();
        await _db.Database.ExecuteSqlAsync($"""INSERT INTO "ProjectUsers" ("Id", "UserId", "ProjectId", "Role") VALUES ({Guid.NewGuid()}, {member}, {_projectId}, {(int)role})""");

        await FluentActions.Awaiting(() => Request(s => s.GetLink(_projectId, member))).Should().ThrowAsync<UnauthorizedAccessException>();
        await FluentActions.Awaiting(() => CreateLink(by: member)).Should().ThrowAsync<UnauthorizedAccessException>();
        await FluentActions.Awaiting(() => Request(s => Turn(s, false, member))).Should().ThrowAsync<UnauthorizedAccessException>();
        await FluentActions.Awaiting(() => GetWaiting(member)).Should().ThrowAsync<UnauthorizedAccessException>();
        await FluentActions.Awaiting(() => Approve(member, by: member)).Should().ThrowAsync<UnauthorizedAccessException>();
        await FluentActions.Awaiting(() => Decline(member, by: member)).Should().ThrowAsync<UnauthorizedAccessException>();
    }

    [Fact]
    public async Task SomeoneAManagerRemovedOnlyComesBackThroughAManager()
    {
        var link = await CreateLink();
        var user = await AddUser();
        (await Join(link, user)).Should().Be(Joined);

        await Remove(user);
        (await RoleOf(user)).Should().BeNull();
        (await Join(link, user)).Should().Be(RemovedByManager);

        await ProjectLinkService.ForgetRemoval(_db, _projectId, user);
        (await Join(link, user)).Should().Be(Joined);
    }

    [Fact]
    public async Task RemovingSomeoneWhoIsNoMemberIsNotRemembered()
    {
        var link = await CreateLink();
        var user = await AddUser();
        await Remove(user);
        (await Join(link, user)).Should().Be(Joined);
    }

    private Task<IQueryable<Project>> AddAsManager(LexBoxDbContext db, Guid user, ProjectRole role) => new ProjectMutations().AddProjectMember(
        Mock.Of<IPermissionService>(), null!, new AddProjectMemberInput(_projectId, null, user, role, false), db, Mock.Of<IEmailService>(), ServiceWith(db));

    [Fact]
    public async Task SomeoneAManagerAddsAgainCountsAsAnOrdinaryMember()
    {
        var link = await CreateLink();
        var user = await AddUser();
        (await Join(link, user)).Should().Be(Joined);
        await Remove(user);

        await using (var db = NewDbContext()) await AddAsManager(db, user, ProjectRole.Editor);

        (await RoleOf(user)).Should().Be(ProjectRole.Editor);
        await _db.ProjectUsers.Where(pu => pu.UserId == user).ExecuteDeleteAsync(); // they leave
        (await Join(link, user)).Should().Be(Joined);
    }

    [Fact]
    public async Task AManagerCanAddSomeoneWhileTheyPressJoin()
    {
        var link = await CreateLink(new() { MaxPeople = 100 });
        var users = await AddUsers(PeopleAtOnce / 2);

        var results = await Task.WhenAll(users.Select(async user =>
        {
            var joining = Task.Run(() => Join(link, user));
            var adding = Task.Run(async () =>
            {
                await using var db = NewDbContext();
                try
                {
                    await AddAsManager(db, user, ProjectRole.Editor);
                    return true;
                }
                catch (AlreadyExistsException)
                {
                    return false;
                }
            });
            return (User: user, Joined: await joining, Added: await adding);
        }));

        foreach (var result in results)
        {
            result.Joined.Should().Be(result.Added ? AlreadyMember : Joined);
            (await RoleOf(result.User)).Should().Be(result.Added ? ProjectRole.Editor : ProjectRole.EditorLite);
        }
    }

    [Fact]
    public async Task AnEmailAddressHasToBeVerified()
    {
        var link = await CreateLink(new() { MaxPeople = 1 });
        var user = await AddUser(u => u.EmailVerified = false);

        (await Open(link, user)).Answer.Should().Be(EmailNotVerified);
        (await Join(link, user)).Should().Be(EmailNotVerified);
        // they don't take the only place
        (await Join(link, await AddUser())).Should().Be(Joined);
    }

    [Fact]
    public async Task AnAccountMadeByAnAdminCanJoinWithoutAnEmailAddress()
    {
        var link = await CreateLink();
        var user = await AddUser(u =>
        {
            u.Email = null;
            u.EmailVerified = false;
            u.Username = $"user_{u.Id:N}";
            u.CreatedById = _manager;
        });
        (await Join(link, user)).Should().Be(Joined);
    }

    [Fact]
    public async Task ALinkCanBeFullButAPlaceIsKeptForSomeoneWhoLeft()
    {
        var link = await CreateLink(new() { MaxPeople = 1 });
        var user = await AddUser();
        (await Join(link, user)).Should().Be(Joined);
        (await Join(link, await AddUser())).Should().Be(Full);

        await _db.ProjectUsers.Where(pu => pu.UserId == user).ExecuteDeleteAsync();
        (await Join(link, await AddUser())).Should().Be(Full);
        (await Join(link, user)).Should().Be(Joined);
    }

    [Fact]
    public async Task PeopleWaitWhenAManagerApprovesEachOne()
    {
        var link = await CreateLink(new() { RequiresApproval = true });
        var user = await AddUser();

        (await Join(link, user)).Should().Be(Waiting);
        (await Join(link, user)).Should().Be(Waiting);

        (await RoleOf(user)).Should().BeNull();
        (await Request(s => s.GetLink(_projectId, _manager)))!.Should().Match<ManagedProjectLink>(l => l.Waiting == 1 && l.Joined == 0);
    }

    private Task<List<WaitingPerson>> GetWaiting(Guid? manager = null) => Request(s => s.GetWaitingPeople(_projectId, manager ?? _manager));
    private Task<ProjectLinkAnswer> Approve(Guid user, Guid? by = null, Guid? linkId = null)
        => Request(async s => await s.Approve(_projectId, by ?? _manager, linkId ?? await CurrentLinkId(), user));
    private Task<bool> Decline(Guid user, Guid? by = null, Guid? linkId = null) => Request(async s =>
    {
        await s.Decline(_projectId, by ?? _manager, linkId ?? await CurrentLinkId(), user);
        return true;
    });

    [Fact]
    public async Task AManagerApprovesSomeoneWhoWaits()
    {
        var link = await CreateLink(new() { RequiresApproval = true, Role = ProjectRole.Observer });
        var user = await AddUser();
        await Join(link, user);
        (await GetWaiting()).Should().ContainSingle().Which.Should()
            .Match<WaitingPerson>(w => w.UserId == user && w.Login == $"{user:N}@example.test");

        (await Approve(user)).Should().Be(Joined);

        (await RoleOf(user)).Should().Be(ProjectRole.Observer);
        (await GetWaiting()).Should().BeEmpty();
        (await Request(s => s.GetLink(_projectId, _manager)))!.Should().Match<ManagedProjectLink>(l => l.Waiting == 0 && l.Joined == 1);
        (await Approve(user)).Should().Be(AlreadyMember);
    }

    [Fact]
    public async Task SomeoneWhoWasApprovedKeepsTheirPlaceWhenTheyLeave()
    {
        var link = await CreateLink(new() { RequiresApproval = true, MaxPeople = 1 });
        var user = await AddUser();
        await Join(link, user);
        (await Approve(user)).Should().Be(Joined);
        await _db.ProjectUsers.Where(pu => pu.UserId == user).ExecuteDeleteAsync();

        (await Join(link, await AddUser())).Should().Be(Full);
        (await Open(link, user)).RequiresApproval.Should().BeFalse();
        (await Join(link, user)).Should().Be(Joined);
    }

    [Fact]
    public async Task SomeoneWhoIsDeclinedCanOnlyAskAgainWithANewLink()
    {
        var link = await CreateLink(new() { RequiresApproval = true });
        var user = await AddUser();
        await Join(link, user);

        await Decline(user);

        (await GetWaiting()).Should().BeEmpty();
        (await Join(link, user)).Should().Be(Declined);
        (await Open(link, user)).Should().Be(new ProjectLinkView(Declined), "the project isn't named");
        (await Request(s => s.JoinOpenedLink(link.Id, user))).Should().Be(Declined);
        (await Approve(user)).Should().Be(Declined);
        (await RoleOf(user)).Should().BeNull();
        (await Join(await CreateLink(new() { RequiresApproval = true }), user)).Should().Be(Waiting);
    }

    [Fact]
    public async Task ApprovingChecksEverythingAgain()
    {
        var link = await CreateLink(new() { RequiresApproval = true, MaxPeople = 1 });
        var users = await AddUsers(3);
        foreach (var user in users) await Join(link, user);
        async Task Change(Guid id, Action<UpdateSettersBuilder<User>> set) => await _db.Users.Where(u => u.Id == id).ExecuteUpdateAsync(set);

        (await Approve(await AddUser())).Should().Be(CanJoin, "they never asked");
        await Request(s => Turn(s, false, _manager));
        (await Approve(users[0])).Should().Be(TurnedOff);
        await Request(s => Turn(s, true, _manager));

        await Change(users[0], u => u.SetProperty(x => x.EmailVerified, false));
        (await Approve(users[0])).Should().Be(EmailNotVerified);
        (await GetWaiting()).Single(w => w.UserId == users[0]).Login.Should().BeNull("a manager only sees verified addresses");
        await Change(users[0], u => u.SetProperty(x => x.EmailVerified, true));
        await Change(users[0], u => u.SetProperty(x => x.Locked, true));
        (await Approve(users[0])).Should().Be(LoginRequired);

        await _db.Database.ExecuteSqlAsync($"""INSERT INTO "RemovedProjectMembers" ("ProjectId", "UserId") VALUES ({_projectId}, {users[1]})""");
        (await Approve(users[1])).Should().Be(RemovedByManager);

        (await Approve(users[2])).Should().Be(Joined);
        await Change(users[0], u => u.SetProperty(x => x.Locked, false));
        (await Approve(users[0])).Should().Be(Full);

        await SetExpired(link);
        (await Approve(users[0])).Should().Be(Expired);
        (await RoleOf(users[0])).Should().BeNull();
        (await RoleOf(users[1])).Should().BeNull();
    }

    [Fact]
    public async Task ANewLinkAlsoEndsTheWaiting()
    {
        var user = await AddUser();
        await Join(await CreateLink(new() { RequiresApproval = true }), user);

        await CreateLink(new() { RequiresApproval = false });

        (await GetWaiting()).Should().BeEmpty();
        (await Approve(user)).Should().Be(CanJoin);
        (await RoleOf(user)).Should().BeNull();
    }

    [Fact]
    public async Task AManagerOnlyAnswersPeopleWhoWaitForTheLinkTheySaw()
    {
        var seen = await CreateLink(new() { RequiresApproval = true, Role = ProjectRole.Observer });
        var user = await AddUser();
        await Join(seen, user);
        var newer = await CreateLink(new() { RequiresApproval = true, Role = ProjectRole.EditorLite });
        await Join(newer, user);

        (await Approve(user, linkId: seen.Id)).Should().Be(LinkNotFound);
        await Decline(user, linkId: seen.Id);

        (await RoleOf(user)).Should().BeNull();
        (await GetWaiting()).Should().ContainSingle();
        (await Approve(user, linkId: newer.Id)).Should().Be(Joined);
        (await RoleOf(user)).Should().Be(ProjectRole.EditorLite);
    }

    [Fact]
    public async Task ALinkOfAnotherProjectDoesNotApproveAnyone()
    {
        var link = await CreateLink(new() { RequiresApproval = true });
        var user = await AddUser();
        await Join(link, user);
        var otherManager = await AddUser();
        var otherProject = Guid.NewGuid();
        _db.Add(new Project
        {
            Id = otherProject,
            Code = $"links-{otherProject:N}",
            Name = "Another project",
            IsConfidential = false,
            LastCommit = null,
            RetentionPolicy = RetentionPolicy.Dev,
            Type = ProjectType.FLEx,
            Organizations = [],
            Users = [new() { UserId = otherManager, Role = ProjectRole.Manager }],
        });
        await _db.SaveChangesAsync();

        (await Request(s => s.Approve(otherProject, otherManager, link.Id, user))).Should().Be(LinkNotFound);
        await Request(async s =>
        {
            await s.Decline(otherProject, otherManager, link.Id, user);
            return true;
        });

        (await RoleOf(user)).Should().BeNull();
        (await GetWaiting()).Should().ContainSingle();
        await _db.Projects.Where(p => p.Id == otherProject).ExecuteDeleteAsync();
    }

    [Fact]
    public async Task ApprovingAndDecliningAtOnceGivesOneAnswer()
    {
        var link = await CreateLink(new() { RequiresApproval = true, MaxPeople = 100 });
        var users = await AddUsers(PeopleAtOnce / 2);
        foreach (var user in users) await Join(link, user);
        var other = await AddUser();
        _db.Add(new ProjectUsers { ProjectId = _projectId, UserId = other, Role = ProjectRole.Manager });
        await _db.SaveChangesAsync();

        var answers = await Task.WhenAll(users.Select(async user =>
        {
            var declining = Task.Run(() => Decline(user, other));
            var approving = Task.Run(() => Approve(user));
            await declining;
            return (User: user, Answer: await approving);
        }));

        foreach (var (user, answer) in answers)
        {
            answer.Should().BeOneOf(Joined, Declined);
            (await RoleOf(user)).Should().Be(answer == Joined ? ProjectRole.EditorLite : null);
        }
        (await GetWaiting()).Should().BeEmpty();
    }

    [Fact]
    public async Task SomeoneWhoIsNoManagerAnyMoreCannotApprove()
    {
        var other = await AddUser();
        _db.Add(new ProjectUsers { ProjectId = _projectId, UserId = other, Role = ProjectRole.Manager });
        await _db.SaveChangesAsync();
        await CreateLink(new() { RequiresApproval = true }, by: other);
        var user = await AddUser();
        await Join((await Request(s => s.GetLink(_projectId, _manager)))!, user);

        await _db.ProjectUsers.Where(pu => pu.UserId == other).ExecuteUpdateAsync(pu => pu.SetProperty(x => x.Role, ProjectRole.Editor));

        await FluentActions.Awaiting(() => Approve(user, other)).Should().ThrowAsync<UnauthorizedAccessException>();
        (await Approve(user)).Should().Be(MakerIsNoManager, "a link ends with its maker, also for people who wait");
        (await RoleOf(user)).Should().BeNull();
    }

    [Fact]
    public async Task SomeoneAManagerAddsDoesNotWaitAnyMore()
    {
        var link = await CreateLink(new() { RequiresApproval = true });
        var user = await AddUser();
        await Join(link, user);

        await using (var db = NewDbContext()) await AddAsManager(db, user, ProjectRole.Editor);

        (await GetWaiting()).Should().BeEmpty();
        (await Request(s => s.GetLink(_projectId, _manager)))!.Waiting.Should().Be(0);
        (await Approve(user)).Should().Be(AlreadyMember);
        (await RoleOf(user)).Should().Be(ProjectRole.Editor);

        await _db.ProjectUsers.Where(pu => pu.UserId == user).ExecuteDeleteAsync(); // they leave
        (await GetWaiting()).Should().BeEmpty();
    }

    [Fact]
    public async Task ApprovingManyPeopleAtOnceKeepsToTheLimit()
    {
        var link = await CreateLink(new() { RequiresApproval = true, MaxPeople = 10 });
        var users = await AddUsers(PeopleAtOnce / 2);
        foreach (var user in users) await Join(link, user);

        var answers = await Task.WhenAll(users.Select(u => Task.Run(() => Approve(u))));

        answers.CountBy(a => a).Should().BeEquivalentTo([KeyValuePair.Create(Joined, 10), KeyValuePair.Create(Full, users.Length - 10)]);
        (await _db.ProjectUsers.CountAsync(pu => pu.ProjectId == _projectId && pu.UserId != _manager)).Should().Be(10);
    }

    [Fact]
    public async Task OnlyAHundredPeopleCanWait()
    {
        var link = await CreateLink(new() { RequiresApproval = true });
        var approved = await AddUser();
        await Join(link, approved);
        (await Approve(approved)).Should().Be(Joined);
        await _db.ProjectUsers.Where(pu => pu.UserId == approved).ExecuteDeleteAsync(); // they leave
        foreach (var user in await AddUsers(100))
        {
            await _db.Database.ExecuteSqlAsync($"""INSERT INTO "ProjectLinkUses" ("LinkId", "UserId", "Status") VALUES ({link.Id}, {user}, {(int)ProjectLinkUseStatus.Waiting})""");
        }

        (await Join(link, await AddUser())).Should().Be(Full);
        (await Join(link, approved)).Should().Be(Joined, "they don't wait again");
    }

    [Theory]
    [InlineData(true, true)]
    [InlineData(null, true)]
    [InlineData(false, false)]
    public async Task ConfidentialProjectsAreCarefulByDefault(bool? isConfidential, bool careful)
    {
        await _db.Projects.Where(p => p.Id == _projectId)
            .ExecuteUpdateAsync(p => p.SetProperty(x => x.IsConfidential, isConfidential));

        var link = await CreateLink();

        link.RequiresApproval.Should().Be(careful);
        var anonymous = await Open(link, null);
        anonymous.Answer.Should().Be(LoginRequired);
        (anonymous.ProjectName is null && anonymous.ProjectCode is null && anonymous.InvitedBy is null).Should().Be(careful);
        (await Open(link, await AddUser())).ProjectName.Should().NotBeNull();
    }

    [Fact]
    public async Task ADeletedProjectOrUnknownLinkIsNotFound()
    {
        var link = await CreateLink();
        var user = await AddUser();
        (await Request(s => s.Join(Keys.Create(Guid.NewGuid()), user))).Should().Be(LinkNotFound);
        (await Request(s => s.Join(link.Id.ToString(), user))).Should().Be(LinkNotFound);

        await _db.Projects.Where(p => p.Id == _projectId)
            .ExecuteUpdateAsync(p => p.SetProperty(x => x.DeletedDate, DateTimeOffset.UtcNow));
        (await Join(link, user)).Should().Be(LinkNotFound);
        (await Open(link, user)).Answer.Should().Be(LinkNotFound);
    }

    [Fact]
    public async Task ALockedAccountCannotJoin()
    {
        var link = await CreateLink();
        (await Join(link, await AddUser(u => u.Locked = true))).Should().Be(LoginRequired);
    }

    [Fact]
    public async Task ALinkThatWasOpenedCanBeJoinedWithoutItsKey()
    {
        var link = await CreateLink();
        var user = await AddUser(u => u.EmailVerified = false);
        var stranger = await AddUser();
        await Open(link, user);
        await Open(link, user);

        // they verify their email address in another browser, which doesn't have the key
        await _db.Users.Where(u => u.Id == user).ExecuteUpdateAsync(u => u.SetProperty(x => x.EmailVerified, true));

        var opened = (await Request(s => s.GetOpenedLinks(user))).Should().ContainSingle().Subject;
        opened.Should().Match<ProjectLinkView>(v => v.Answer == CanJoin && v.LinkId == link.Id && v.ProjectId == _projectId);
        (await Request(s => s.JoinOpenedLink(link.Id, stranger))).Should().Be(LinkNotFound);
        (await Request(s => s.JoinOpenedLink(link.Id, user))).Should().Be(Joined);
        (await Request(s => s.GetOpenedLinks(user))).Should().ContainSingle().Which.Answer.Should().Be(AlreadyMember);
        (await Request(s => s.GetOpenedLinks(stranger))).Should().BeEmpty();
    }

    [Fact]
    public async Task SomeoneWhoAskedWithoutTheKeySeesTheAnswerWhenTheyComeBack()
    {
        var link = await CreateLink(new() { RequiresApproval = true });
        var users = await AddUsers(2);
        foreach (var user in users)
        {
            await Open(link, user);
            (await Request(s => s.JoinOpenedLink(link.Id, user))).Should().Be(Waiting);
            (await Request(s => s.GetOpenedLinks(user))).Should().ContainSingle().Which.Should()
                .Match<ProjectLinkView>(v => v.Answer == Waiting && v.LinkId == link.Id);
        }

        await Request(s => s.Approve(_projectId, _manager, link.Id, users[0]));
        await Request(async s =>
        {
            await s.Decline(_projectId, _manager, link.Id, users[1]);
            return true;
        });

        (await Request(s => s.GetOpenedLinks(users[0]))).Should().ContainSingle().Which.Answer.Should().Be(AlreadyMember);
        (await Request(s => s.GetOpenedLinks(users[1]))).Should().Equal(new ProjectLinkView(Declined));

        // they opened the link of another project before they were declined, and can still join there
        var (otherProject, otherLink) = (Guid.NewGuid(), Guid.NewGuid());
        _db.Add(new Project
        {
            Id = otherProject, Code = $"links-{otherProject:N}", Name = "Other", IsConfidential = false, LastCommit = null,
            RetentionPolicy = RetentionPolicy.Dev, Type = ProjectType.FLEx, Organizations = [], Users = [new() { UserId = _manager, Role = ProjectRole.Manager }]
        });
        _db.Add(new ProjectLink
        {
            Id = otherLink, ProjectId = otherProject, CreatedById = _manager, Role = ProjectRole.Observer, ExpiresAt = DateTimeOffset.UtcNow.AddDays(1),
            MaxPeople = 1, RequiresApproval = false
        });
        _db.Add(new ProjectLinkUse { LinkId = otherLink, UserId = users[1], Status = ProjectLinkUseStatus.Opened, UpdatedDate = DateTimeOffset.UtcNow.AddHours(-1) });
        await _db.SaveChangesAsync();
        _db.ChangeTracker.Clear();
        (await Request(s => s.GetOpenedLinks(users[1]))).Select(v => v.Answer).Should().Equal(CanJoin, Declined);
        await _db.Projects.Where(p => p.Id == otherProject).ExecuteDeleteAsync();

        await Request(s => Turn(s, false));
        (await Request(s => s.GetOpenedLinks(users[0]))).Should().BeEmpty();
    }

    [Theory]
    [InlineData(ProjectRole.Editor, 7, 25)]
    [InlineData(ProjectRole.Manager, 7, 25)]
    [InlineData(ProjectRole.Commenter, 7, 25)]
    [InlineData(ProjectRole.EditorLite, 365, 25)]
    [InlineData(ProjectRole.EditorLite, 7, 1000)]
    public async Task RefusesOtherSettings(ProjectRole role, int days, int maxPeople)
    {
        await FluentActions.Awaiting(() => CreateLink(new() { Role = role, Days = days, MaxPeople = maxPeople }))
            .Should().ThrowAsync<ValidationException>();
    }

    [Fact]
    public async Task OnlyProjectsInFieldWorksLiteHaveLinks()
    {
        await _db.Set<ServerCommit>().Where(c => c.ProjectId == _projectId).ExecuteDeleteAsync();
        await FluentActions.Awaiting(() => CreateLink()).Should().ThrowAsync<ValidationException>();
    }

    [Fact]
    public async Task ChecksWhatIsInTheDatabaseNowAndNotWhatWasLoadedBefore()
    {
        var link = await CreateLink();
        await using var db = NewDbContext();
        await db.ProjectLinks.SingleAsync(l => l.Id == link.Id);
        await db.ProjectUsers.SingleAsync(pu => pu.UserId == _manager);

        await Request(s => Turn(s, false, _manager));

        (await ServiceWith(db).Join(link.Key, await AddUser())).Should().Be(TurnedOff);
    }

    [Fact]
    public async Task ALinkFor25Admits25()
    {
        var link = await CreateLink(new() { MaxPeople = 25 });
        var users = await AddUsers(PeopleAtOnce);

        var answers = await Task.WhenAll(users.Select(u => Task.Run(() => Join(link, u))));

        answers.CountBy(a => a).Should().BeEquivalentTo([KeyValuePair.Create(Joined, 25), KeyValuePair.Create(Full, PeopleAtOnce - 25)]);
        (await _db.ProjectUsers.CountAsync(pu => pu.ProjectId == _projectId && pu.UserId != _manager)).Should().Be(25);
    }

    [Fact]
    public async Task NobodyIsAMemberAfterAManagerRemovedThemWhileTheyPressedJoin()
    {
        var link = await CreateLink(new() { MaxPeople = 100 });
        var users = await AddUsers(PeopleAtOnce / 2);
        (await Task.WhenAll(users.Select(u => Join(link, u)))).Should().AllBeEquivalentTo(Joined);

        await Task.WhenAll(users.SelectMany(u => new[]
        {
            Task.Run(async () =>
            {
                for (var i = 0; i < 5; i++) await Join(link, u);
            }),
            Task.Run(() => Remove(u)),
        }));

        (await _db.ProjectUsers.CountAsync(pu => pu.ProjectId == _projectId && pu.UserId != _manager)).Should().Be(0);
    }

    [Fact]
    public async Task TwoManagersCanRemoveSomeoneWhoJoinsAtTheSameMoment()
    {
        await CreateLink();
        var user = await AddUser();
        await using var other = NewDbContext();
        await using var transaction = await other.Database.BeginTransactionAsync();
        await other.Database.ExecuteSqlAsync($"""SELECT 1 FROM "Projects" WHERE "Id" = {_projectId} FOR NO KEY UPDATE""");
        // the first one doesn't find a member yet, the second one does
        var first = Task.Run(() => Remove(user));
        await WaitForPeopleWhoWaitForTheProject(1);
        _db.Add(new ProjectUsers { ProjectId = _projectId, UserId = user, Role = ProjectRole.EditorLite });
        await _db.SaveChangesAsync();
        var second = Task.Run(() => Remove(user));
        await WaitForPeopleWhoWaitForTheProject(2);

        await transaction.CommitAsync();

        await Task.WhenAll(first, second).WaitAsync(TimeSpan.FromSeconds(20));
        (await _db.ProjectUsers.CountAsync(pu => pu.ProjectId == _projectId && pu.UserId == user)).Should().Be(0);
        (await _db.RemovedProjectMembers.CountAsync(r => r.ProjectId == _projectId && r.UserId == user)).Should().Be(1);
    }

    [Fact]
    public async Task AServerThatFreezesWhileItHoldsTheProjectOnlyHoldsUpOthersForAWhile()
    {
        var link = await CreateLink();
        var user = await AddUser();
        await using var frozen = NewDbContext();
        await ServiceWith(frozen).BeginAddingMembers(frozen, _projectId);

        // a request gives up after 30 seconds
        (await Join(link, user).WaitAsync(TimeSpan.FromSeconds(20))).Should().Be(Joined);

        await FluentActions.Awaiting(() => frozen.Projects.CountAsync()).Should().ThrowAsync<Exception>("it must not go on without the lock");
    }

    private async Task WaitForPeopleWhoWaitForTheProject(int count)
    {
        for (var i = 0; i < 100; i++)
        {
            var waiting = await _db.Database.SqlQuery<int>($"""
                SELECT count(*)::int AS "Value" FROM pg_stat_activity
                WHERE datname = current_database() AND wait_event_type = 'Lock' AND query LIKE '%"Projects"%FOR NO KEY UPDATE%'
                """).SingleAsync();
            if (waiting == count) return;
            await Task.Delay(50);
        }
        throw new TimeoutException($"There are never {count} waiting for the project");
    }

    [Fact]
    public async Task NobodyJoinsAfterALinkWasTurnedOff()
    {
        var link = await CreateLink(new() { MaxPeople = 100 });
        var users = await AddUsers(PeopleAtOnce);

        var joining = users.Select(u => Task.Run(() => Join(link, u))).ToArray();
        await Task.WhenAny(joining);
        await Request(s => Turn(s, false, _manager));
        var joinedBefore = await _db.ProjectUsers.CountAsync(pu => pu.ProjectId == _projectId && pu.UserId != _manager);
        var answers = await Task.WhenAll(joining);

        answers.Should().OnlyContain(a => a == Joined || a == TurnedOff);
        answers.Count(a => a == Joined).Should().Be(joinedBefore);
        (await _db.ProjectUsers.CountAsync(pu => pu.ProjectId == _projectId && pu.UserId != _manager)).Should().Be(joinedBefore);
    }

    [Fact]
    public async Task ANewMemberKeepsTheRoleAManagerGaveThemAtTheSameMoment()
    {
        var link = await CreateLink();
        var user = await AddUser();
        await using var manager = NewDbContext();
        await using var transaction = await manager.Database.BeginTransactionAsync();
        await manager.Database.ExecuteSqlAsync($"""INSERT INTO "ProjectUsers" ("Id", "UserId", "ProjectId", "Role") VALUES ({Guid.NewGuid()}, {user}, {_projectId}, {(int)ProjectRole.Editor})""");
        var joining = Task.Run(() => Join(link, user));
        (await Task.WhenAny(joining, Task.Delay(500))).Should().NotBe(joining);

        await transaction.CommitAsync();

        (await joining).Should().Be(AlreadyMember);
        (await RoleOf(user)).Should().Be(ProjectRole.Editor);
        (await Request(s => s.GetLink(_projectId, _manager)))!.Joined.Should().Be(0);
    }

    [Fact]
    public async Task SavingAWordDoesNotWaitForSomeoneWhoIsJoining()
    {
        var link = await CreateLink();
        var user = await AddUser();
        // joining saves a row that points to the person, so this stops it while it holds the project's row
        await using var other = NewDbContext();
        await using var transaction = await other.Database.BeginTransactionAsync();
        await other.Database.ExecuteSqlAsync($"""SELECT 1 FROM "Users" WHERE "Id" = {user} FOR UPDATE""");
        var joining = Task.Run(() => Join(link, user));
        (await Task.WhenAny(joining, Task.Delay(1000))).Should().NotBe(joining);

        _db.Add(NewCommit());
        await _db.SaveChangesAsync(new CancellationTokenSource(TimeSpan.FromSeconds(5)).Token);

        joining.IsCompleted.Should().BeFalse();
        await transaction.CommitAsync();
        (await joining).Should().Be(Joined);
    }

    [Fact]
    public async Task SomeoneWhoOpensALinkTooOftenHasToWaitButNobodyElse()
    {
        var link = await CreateLink();
        var user = await AddUser();
        for (var i = 0; i < ProjectLinkLimits.TriesPerPerson; i++) (await Open(link, user)).Answer.Should().Be(CanJoin);

        (await Open(link, user)).Should().Be(new ProjectLinkView(TooManyTries));
        (await Join(link, user)).Should().Be(TooManyTries);
        (await Request(s => s.JoinOpenedLink(link.Id, user))).Should().Be(TooManyTries);
        (await Request(s => s.GetOpenedLinks(user))).Should().Equal(new ProjectLinkView(TooManyTries));

        (await RoleOf(user)).Should().BeNull();
        (await Open(link, null)).Answer.Should().Be(LoginRequired);
        (await Join(link, await AddUser())).Should().Be(Joined);
    }

    [Fact]
    public async Task PeopleWhoAreNotLoggedInShareTheTriesOfALinkButCanStillLogInAndJoin()
    {
        var link = await CreateLink();
        // a workshop of 100 people who each open it three times
        for (var i = 0; i < ProjectLinkLimits.TriesPerLinkWithoutLogin; i++) (await Open(link, null)).Answer.Should().Be(LoginRequired);

        (await Open(link, null)).Should().Be(new ProjectLinkView(TooManyTries));

        var user = await AddUser();
        (await Open(link, user)).Answer.Should().Be(CanJoin);
        (await Join(link, user)).Should().Be(Joined);
        (await Open(await CreateLink(), null)).Answer.Should().Be(LoginRequired);
    }

    [Fact]
    public async Task OnlySoManyNewLinksADayButTurningOffAlwaysWorks()
    {
        var link = await CreateLink(new() { RequiresApproval = true });
        for (var i = 1; i < ProjectLinkService.MaxNewLinksPerProject; i++) link = await CreateLink(new() { RequiresApproval = true });
        var user = await AddUser();
        await Join(link, user);

        await FluentActions.Awaiting(() => CreateLink()).Should().ThrowAsync<TooManyProjectLinksException>();

        // also after using up every other limit
        for (var i = 0; i <= ProjectLinkLimits.TriesPerPerson; i++) await Open(link, _manager);
        (await Request(s => Turn(s, false))).TurnedOff.Should().BeTrue();
        (await Request(s => Turn(s, true))).Id.Should().Be(link.Id);
        (await Request(s => s.Approve(_projectId, _manager, link.Id, user))).Should().Be(Joined);

        await _db.ProjectLinks.Where(l => l.ProjectId == _projectId)
            .ExecuteUpdateAsync(l => l.SetProperty(x => x.CreatedDate, DateTimeOffset.UtcNow.AddDays(-1)));
        (await CreateLink()).Id.Should().NotBe(link.Id);
    }

    [Fact]
    public async Task ThePersonLimitForNewLinksCountsAllTheirProjects()
    {
        var other = await AddUser();
        _db.ProjectUsers.Add(new ProjectUsers { ProjectId = _projectId, UserId = other, Role = ProjectRole.Manager });
        var deletedProject = new Project
        {
            Code = $"links-{Guid.NewGuid():N}", Name = "Deleted", IsConfidential = false, LastCommit = null, RetentionPolicy = RetentionPolicy.Dev,
            Type = ProjectType.FLEx, Organizations = [], Users = [], DeletedDate = DateTimeOffset.UtcNow
        };
        _db.Projects.Add(deletedProject);
        _db.ProjectLinks.AddRange(Enumerable.Range(0, ProjectLinkService.MaxNewLinksPerPerson).Select(_ => new ProjectLink
        {
            ProjectId = deletedProject.Id, CreatedById = _manager, Role = ProjectRole.Observer, ExpiresAt = DateTimeOffset.UtcNow.AddDays(1), MaxPeople = 1,
            RequiresApproval = false, ReplacedAt = DateTimeOffset.UtcNow
        }));
        await _db.SaveChangesAsync();
        _db.ChangeTracker.Clear();
        try
        {
            await FluentActions.Awaiting(() => CreateLink()).Should().ThrowAsync<TooManyProjectLinksException>();
            (await CreateLink(by: other)).TurnedOff.Should().BeFalse();
        }
        finally
        {
            await _db.Projects.IgnoreQueryFilters().Where(p => p.Id == deletedProject.Id).ExecuteDeleteAsync();
        }
    }

    [Fact]
    public async Task ManagersWhoMakeLinksAtOnceKeepToTheLimit()
    {
        var results = await Task.WhenAll(Enumerable.Range(0, 20).Select(_ => Task.Run(async () =>
        {
            try
            {
                await CreateLink();
                return true;
            }
            catch (TooManyProjectLinksException)
            {
                return false;
            }
        })));

        results.Count(made => made).Should().Be(ProjectLinkService.MaxNewLinksPerProject);
    }
}
