using LexBoxApi.Services;
using LexBoxApi.Services.Email;
using LexCore.Entities;
using LexCore.ServiceInterfaces;
using LexData;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using Npgsql;
using FluentAssertions;
using LexCore.Config;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Testing.Fixtures;

namespace Testing.LexCore.Services;

[Collection(nameof(TestingServicesFixture))]
[Trait("Category", "RequiresDb")]
public class ProjectServiceTest
{
    private readonly ProjectService _projectService;
    private readonly ProjectWritingSystems _writingSystems = new()
    {
        VernacularWss = new List<FLExWsId>()
        {
            new() { Tag = "en", IsActive = true, IsDefault = true },
            new() { Tag = "fr", IsActive = false, IsDefault = false }
        },
        AnalysisWss = new List<FLExWsId>()
        {
            new() { Tag = "en", IsActive = true, IsDefault = true },
            new() { Tag = "fr", IsActive = false, IsDefault = false }
        }
    };

    private readonly LexBoxDbContext _lexBoxDbContext;

    public ProjectServiceTest(TestingServicesFixture testing)
    {
        var hgService = Mock.Of<IHgService>(service =>
            service.GetProjectWritingSystems(It.IsAny<ProjectCode>(), It.IsAny<CancellationToken>()) == Task.FromResult<ProjectWritingSystems?>(_writingSystems)
            && service.DetermineProjectType(It.Is<ProjectCode>(c => c.Value.StartsWith("wesay"))) == Task.FromResult(ProjectType.WeSay));
        var serviceProvider = testing.ConfigureServices();
        _lexBoxDbContext = serviceProvider.GetRequiredService<LexBoxDbContext>();
        _projectService = new ProjectService(
            _lexBoxDbContext,
            hgService,
            serviceProvider.GetRequiredService<IOptions<HgConfig>>(),
            Mock.Of<IMemoryCache>(),
            Mock.Of<IEmailService>(),
            null!,
            NullLogger<ProjectService>.Instance
        );
    }

    [Fact]
    public async Task CanCreateProject()
    {
        var projectId = await _projectService.CreateProject(
            new(null, "TestProject", "Test", "test1", ProjectType.FLEx, RetentionPolicy.Test, false, null, null));
        projectId.Should().NotBe(Guid.Empty);
    }

    [Fact]
    public async Task UpdateProjectMetadataReadsLangTags()
    {
        var projectId = await _projectService.CreateProject(
            new(null, "TestProject", "Test", "test2", ProjectType.FLEx, RetentionPolicy.Test, false, null, null));
        await _projectService.RefreshProjectMetadata(projectId);
        var project = await _lexBoxDbContext.Projects.Include(p => p.FlexProjectMetadata).SingleAsync(p => p.Id == projectId);
        project.FlexProjectMetadata.Should().NotBeNull();
        project.FlexProjectMetadata.WritingSystems.Should().BeEquivalentTo(_writingSystems);
    }

    [Fact]
    public async Task UpdateProjectMetadataRetypesProjectToMatchRepo()
    {
        var projectId = await _projectService.CreateProject(
            new(null, "TestProject", "Test", "wesay-declared-flex", ProjectType.FLEx, RetentionPolicy.Test, false, null, null));
        await _projectService.RefreshProjectMetadata(projectId);
        var project = await _lexBoxDbContext.Projects.Include(p => p.FlexProjectMetadata).SingleAsync(p => p.Id == projectId);
        project.Type.Should().Be(ProjectType.WeSay);
        project.FlexProjectMetadata!.WritingSystems.Should().BeNull();
    }

    [Fact]
    public async Task UpdateProjectMetadataKeepsDeclaredTypeForEmptyRepo()
    {
        var projectId = await _projectService.CreateProject(
            new(null, "TestProject", "Test", "empty-declared-flex", ProjectType.FLEx, RetentionPolicy.Test, false, null, null));
        await _projectService.RefreshProjectMetadata(projectId);
        var project = await _lexBoxDbContext.Projects.SingleAsync(p => p.Id == projectId);
        project.Type.Should().Be(ProjectType.FLEx);
    }

    [Fact]
    public async Task ShouldErrorIfCreatingAProjectWithTheSameCode()
    {
        //first project should be created
        await _projectService.CreateProject(
            new(null, "TestProject", "Test", "test-dup-code", ProjectType.FLEx, RetentionPolicy.Test, false, null, null));

        var act = () => _projectService.CreateProject(
            new(null, "Test2", "Test desc", "test-dup-code", ProjectType.Unknown, RetentionPolicy.Dev, false, null, null)
        );

        (await act.Should().ThrowAsync<DbUpdateException>())
            .WithInnerException<PostgresException>()
            .Which.SqlState.Should().Be(PostgresErrorCodes.UniqueViolation);
    }
}
