using FluentAssertions;
using LexBoxApi.Auth;
using LexBoxApi.Services;
using LexBoxApi.Services.Email;
using LexCore.Auth;
using LexCore.Config;
using LexCore.Entities;
using LexCore.ServiceInterfaces;
using LexData;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using Testing.Fixtures;

namespace Testing.LexBoxApi.Services;

[Collection(nameof(TestingServicesFixture))]
[Trait("Category", "RequiresDb")]
public class PermissionServiceTests(TestingServicesFixture testing)
{
    private readonly ServiceProvider _services = testing.ConfigureServices();
    private LexBoxDbContext LexBoxDbContext => _services.GetRequiredService<LexBoxDbContext>();

    private PermissionService PermissionServiceFor(Guid userId, AuthUserProject tokenProject)
    {
        var user = new LexAuthUser
        {
            Id = userId, Name = "User", Email = "user@example.com", Role = UserRole.user, Locale = "en", Projects = [tokenProject]
        };
        var httpContext = new DefaultHttpContext { User = user.GetPrincipal("Testing") };
        var loggedInContext = new LoggedInContext(new HttpContextAccessor { HttpContext = httpContext }, NullLogger<LoggedInContext>.Instance);
        var projectService = new ProjectService(LexBoxDbContext, Mock.Of<IHgService>(), _services.GetRequiredService<IOptions<HgConfig>>(),
            new MemoryCache(new MemoryCacheOptions()), Mock.Of<IEmailService>(), null!);
        return new PermissionService(loggedInContext, projectService);
    }

    [Theory]
    [InlineData(ProjectRole.Manager, ProjectRole.Editor)]
    [InlineData(ProjectRole.Editor, ProjectRole.Manager)]
    public async Task CanManageProjectNow_GoesByTheRoleInTheDatabaseNotTheToken(ProjectRole roleInDb, ProjectRole roleInToken)
    {
        var member = await LexBoxDbContext.ProjectUsers.Where(u => u.Role == roleInDb).FirstAsync();
        var permissionService = PermissionServiceFor(member.UserId, new AuthUserProject(roleInToken, member.ProjectId));

        (await permissionService.CanManageProject(member.ProjectId)).Should().Be(roleInToken == ProjectRole.Manager);
        (await permissionService.CanManageProjectNow(member.ProjectId)).Should().Be(roleInDb == ProjectRole.Manager);
    }

    [Fact]
    public async Task CanManageProjectNow_CountsAnOwningOrgsAdminFromTheDatabase()
    {
        var orgAdmin = await LexBoxDbContext.Set<OrgMember>()
            .Where(m => m.Role == OrgRole.Admin)
            .SelectMany(m => m.Organization!.Projects
                .Where(p => !p.Users.Any(u => u.UserId == m.UserId && u.Role == ProjectRole.Manager))
                .Select(p => new { m.UserId, ProjectId = p.Id }))
            .FirstAsync();
        var permissionService = PermissionServiceFor(orgAdmin.UserId, new AuthUserProject(ProjectRole.Editor, orgAdmin.ProjectId));

        (await permissionService.CanManageProjectNow(orgAdmin.ProjectId)).Should().BeTrue();
    }
}
