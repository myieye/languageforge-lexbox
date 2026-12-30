using System.Text.Json;
using HotChocolate;
using HotChocolate.Execution;
using LexBoxApi.Auth;
using LexBoxApi.Config;
using LexBoxApi.GraphQL;
using LexBoxApi.Services;
using LexBoxApi.Services.Email;
using LexBoxApi.Services.ProjectLinks;
using LexCore.Analytics;
using LexCore.Auth;
using LexCore.Entities;
using LexCore.ServiceInterfaces;
using LexData;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Hosting.Internal;
using Microsoft.Extensions.Options;
using Moq;
using Testing.Fixtures;

namespace Testing.GraphQL;

/// <summary>
/// Adds and removes members through the GraphQL schema of the API. There a mutation gets a database context of its own
/// and the services it uses share another one, which a test that calls the mutation itself doesn't show.
/// Each test runs with project links switched off and on.
/// </summary>
[Collection(nameof(TestingServicesFixture))]
[Trait("Category", "RequiresDb")]
public class ProjectMemberMutationTests(TestingServicesFixture testing) : IAsyncLifetime
{
    // waiting for a lock would only end after 30 seconds
    private static readonly TimeSpan Soon = TimeSpan.FromSeconds(10);

    private readonly List<ServiceProvider> _servers = [];
    private readonly ServiceProvider _services = testing.ConfigureServices();
    private readonly Guid[] _projects = [Guid.NewGuid(), Guid.NewGuid()];
    private readonly Guid _member = Guid.NewGuid();
    private readonly Guid _newcomer = Guid.NewGuid();
    private readonly string _guest = $"guest{Guid.NewGuid():N}";

    private LexBoxDbContext NewDbContext() => _services.GetRequiredService<IDbContextFactory<LexBoxDbContext>>().CreateDbContext();

    public async Task InitializeAsync()
    {
        await using var db = NewDbContext();
        db.AddRange(new[] { _member, _newcomer }.Select(id => new User
        {
            Id = id,
            Name = "A person",
            Email = $"{id:N}@example.test",
            EmailVerified = true,
            CanCreateProjects = false,
            IsAdmin = false,
            PasswordHash = "",
            Salt = ""
        }));
        db.AddRange(_projects.Select(id => new Project
        {
            Id = id,
            Code = $"members-{id:N}",
            Name = "A project with members",
            IsConfidential = false,
            LastCommit = null,
            RetentionPolicy = RetentionPolicy.Dev,
            Type = ProjectType.FLEx,
            Organizations = [],
            Users = [new() { UserId = _member, Role = ProjectRole.Editor }],
        }));
        await db.SaveChangesAsync();
    }

    public async Task DisposeAsync()
    {
        foreach (var server in _servers) await server.DisposeAsync();
        await using var db = NewDbContext();
        await db.Projects.IgnoreQueryFilters().Where(p => _projects.Contains(p.Id)).ExecuteDeleteAsync();
        await db.Users.Where(u => u.Id == _member || u.Id == _newcomer || u.Username == _guest).ExecuteDeleteAsync();
        await _services.DisposeAsync();
    }

    private ServiceProvider StartServer(bool linksEnabled)
    {
        var manager = new LexAuthUser
        {
            Id = _member, Email = "manager@example.test", Name = "Manager", Role = UserRole.user, Projects = [], Orgs = [], Locale = "en"
        };
        var server = testing.ConfigureServices(services =>
        {
            services.AddScoped(s => s.GetRequiredService<IDbContextFactory<LexBoxDbContext>>().CreateDbContext());
            services.AddSingleton<IHttpContextAccessor>(new HttpContextAccessor
            {
                HttpContext = new DefaultHttpContext { User = manager.GetPrincipal("Testing") }
            });
            services.AddSingleton(Options.Create(new ProjectLinksConfig { Enabled = linksEnabled }));
            services.AddSingleton(new ProjectLinkKeys(Options.Create(JwtOptions.TestingOptions)));
            services.AddSingleton<ProjectLinkLimits>();
            services.AddScoped<ProjectLinkService>();
            services.AddScoped<LoggedInContext>();
            services.AddSingleton(Mock.Of<IPermissionService>());
            services.AddSingleton(Mock.Of<IEmailService>());
            services.AddSingleton(Mock.Of<ILexboxAnalyticsService>());
            // the schema has to know these, but no mutation here uses them
            services.AddSingleton(Mock.Of<IHgService>());
            services.AddScoped<ProjectService>();
            services.AddScoped<FwHeadlessClient>();
            services.AddScoped<UserService>();
            services.AddScoped<LexAuthService>();
            services.AddAuthorization();
            services.AddLexGraphQL(new HostingEnvironment { EnvironmentName = Environments.Production });
        });
        _servers.Add(server);
        return server;
    }

    private static async Task Mutate(ServiceProvider server, string mutations)
    {
        await using var scope = server.CreateAsyncScope();
        var executor = await server.GetRequiredService<IRequestExecutorResolver>().GetRequestExecutorAsync();
        var result = await executor.ExecuteAsync(OperationRequestBuilder.New()
            .SetDocument($"mutation {{ {mutations} }}")
            .SetServices(scope.ServiceProvider)
            .SetUser(server.GetRequiredService<IHttpContextAccessor>().HttpContext!.User)
            .Build()).WaitAsync(Soon);

        var json = result.ToJson(withIndentations: false);
        json.Should().StartWith("{\"data\"").And.NotContain("\"errors\":[");
    }

    private static string Add(Guid project, Guid user) =>
        $$"""addProjectMember(input: { projectId: "{{project}}", userId: "{{user}}", role: EDITOR, canInvite: false }) { project { id users { role } } errors { __typename } }""";
    private static string Remove(Guid project, Guid user) =>
        $$"""removeProjectMember(input: { projectId: "{{project}}", userId: "{{user}}" }) { project { id } }""";
    private static string BulkAdd(Guid project, params string[] usernames) =>
        $$"""bulkAddProjectMembers(input: { projectId: "{{project}}", usernames: {{JsonSerializer.Serialize(usernames)}}, role: EDITOR, passwordHash: "x" }) { bulkAddProjectMembersResult { addedMembers { username } } errors { __typename } }""";

    private async Task<int> CountMembers(Guid project)
    {
        await using var db = NewDbContext();
        return await db.ProjectUsers.CountAsync(pu => pu.ProjectId == project);
    }

    private async Task<bool> IsMember(Guid project, Guid user)
    {
        await using var db = NewDbContext();
        return await db.ProjectUsers.AnyAsync(pu => pu.ProjectId == project && pu.UserId == user);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ManagesTheMembersOfTwoProjectsInOneRequest(bool linksEnabled)
    {
        await Mutate(StartServer(linksEnabled), $"""
            a: {Add(_projects[0], _newcomer)}
            b: {Add(_projects[1], _newcomer)}
            c: {Remove(_projects[0], _newcomer)}
            d: {BulkAdd(_projects[0], $"{_newcomer:N}@example.test", $"{_member:N}@example.test", _guest)}
            e: {BulkAdd(_projects[1], _guest)}
            f: {Remove(_projects[1], _member)}
            """);

        (await CountMembers(_projects[0])).Should().Be(3);
        (await IsMember(_projects[0], _newcomer)).Should().BeTrue();
        (await CountMembers(_projects[1])).Should().Be(2);
        (await IsMember(_projects[1], _member)).Should().BeFalse();
        await using var db = NewDbContext();
        (await db.RemovedProjectMembers.Where(r => _projects.Contains(r.ProjectId)).Select(r => new { r.ProjectId, r.UserId }).ToListAsync())
            .Should().Equal(new { ProjectId = _projects[1], UserId = _member });
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AddingManyPeopleOnlyForgetsTheRemovalOfThoseItAdds(bool linksEnabled)
    {
        // a manager who removes someone right after they were read here as a member leaves the same record
        await using var db = NewDbContext();
        foreach (var user in new[] { _member, _newcomer })
            await db.Database.ExecuteSqlAsync($"""INSERT INTO "RemovedProjectMembers" ("ProjectId", "UserId") VALUES ({_projects[0]}, {user})""");

        await Mutate(StartServer(linksEnabled), BulkAdd(_projects[0], $"{_member:N}@example.test", $"{_newcomer:N}@example.test"));

        (await db.RemovedProjectMembers.Where(r => r.ProjectId == _projects[0]).Select(r => r.UserId).ToListAsync()).Should().Equal(_member);
    }

    [Fact]
    public async Task DoesNotWaitForTheProjectWhenLinksAreSwitchedOff()
    {
        var server = StartServer(linksEnabled: false);
        await using var other = NewDbContext();
        await using var transaction = await other.Database.BeginTransactionAsync();
        await other.Projects.Where(p => p.Id == _projects[0]).ExecuteUpdateAsync(p => p.SetProperty(x => x.RepoSizeInKb, 1));

        await Mutate(server, Remove(_projects[0], _member));
        await Mutate(server, BulkAdd(_projects[0], $"{_newcomer:N}@example.test"));

        (await IsMember(_projects[0], _member)).Should().BeFalse();
        (await IsMember(_projects[0], _newcomer)).Should().BeTrue();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AMemberCanBeRemovedWhileTheirRoleChanges(bool linksEnabled)
    {
        var server = StartServer(linksEnabled);
        await using var other = NewDbContext();
        await using var transaction = await other.Database.BeginTransactionAsync();
        await other.ProjectUsers.Where(pu => pu.ProjectId == _projects[0] && pu.UserId == _member)
            .ExecuteUpdateAsync(pu => pu.SetProperty(x => x.Role, ProjectRole.Observer));
        var removing = Task.Run(() => Mutate(server, Remove(_projects[0], _member)));
        (await Task.WhenAny(removing, Task.Delay(TimeSpan.FromSeconds(2)))).Should().NotBe(removing);

        await other.Projects.Where(p => p.Id == _projects[0]).ExecuteUpdateAsync(p => p.SetProperty(x => x.UpdatedDate, DateTimeOffset.UtcNow));
        await transaction.CommitAsync();

        await removing;
        (await IsMember(_projects[0], _member)).Should().BeFalse();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AMemberCanBeRemovedWhileTheyDeleteTheirAccount(bool linksEnabled)
    {
        var server = StartServer(linksEnabled);
        await using var other = NewDbContext();
        await using var transaction = await other.Database.BeginTransactionAsync();
        // deleting someone locks them first, then their memberships
        await other.Database.ExecuteSqlAsync($"""SELECT 1 FROM "Users" WHERE "Id" = {_member} FOR UPDATE""");
        var removing = Task.Run(() => Mutate(server, Remove(_projects[0], _member)));
        (await Task.WhenAny(removing, Task.Delay(TimeSpan.FromSeconds(2)))).Should().NotBe(removing);

        await other.Users.Where(u => u.Id == _member).ExecuteDeleteAsync();
        await transaction.CommitAsync();

        await removing;
        (await IsMember(_projects[0], _member)).Should().BeFalse();
    }
}
