using System.Net;
using LexBoxApi.Services;
using LexBoxApi.Services.Email;
using LexCore.Config;
using LexCore.Entities;
using LexCore.Exceptions;
using LexCore.ServiceInterfaces;
using LexData;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using Testing.Fixtures;

namespace Testing.LexBoxApi.Services;

/// <summary>
/// FwHeadless reads the reset status from the database, and clones nothing during a reset.
/// So the status has to be there for as long as the repository isn't the one that the admin wants.
/// </summary>
[Collection(nameof(TestingServicesFixture))]
[Trait("Category", "RequiresDb")]
public class ProjectResetTests : IDisposable
{
    private readonly string _code = $"reset-{Guid.NewGuid():N}";
    private readonly ServiceProvider _services;
    private readonly ServiceProvider _fwHeadlessServices;
    private readonly Mock<IHgService> _hgService = new();
    private readonly ProjectService _projectService;
    private readonly List<(string Step, ResetStatus Status)> _steps = [];
    private string? _failingStep;
    private Action? _duringRepoReset;
    private readonly TestingServicesFixture _testing;

    public ProjectResetTests(TestingServicesFixture testing)
    {
        _testing = testing;
        _services = testing.ConfigureServices();
        _fwHeadlessServices = testing.ConfigureServices();
        _hgService.Setup(h => h.ResetRepo(It.IsAny<ProjectCode>())).Returns(() => Step("reset repo"));
        _hgService.Setup(h => h.FinishReset(It.IsAny<ProjectCode>(), It.IsAny<Stream>())).Returns(() => Step("replace repo"));
        _projectService = CreateProjectService(_services);
    }

    private ProjectService CreateProjectService(ServiceProvider services) => new(services.GetDbContext(),
        _hgService.Object,
        services.GetRequiredService<IOptions<HgConfig>>(),
        new MemoryCache(new MemoryCacheOptions()),
        Mock.Of<IEmailService>(),
        new FwHeadlessClient(new HttpClient(new FakeFwHeadless(this)) { BaseAddress = new Uri("http://fwheadless/") },
            NullLogger<FwHeadlessClient>.Instance));

    public void Dispose()
    {
        _services.Dispose();
        _fwHeadlessServices.Dispose();
    }

    private async Task Step(string step)
    {
        _steps.Add((step, (await GetProject()).ResetStatus));
        if (step == "reset repo") _duringRepoReset?.Invoke();
        if (step == _failingStep) throw new HttpRequestException($"{step} failed");
    }

    private sealed class FakeFwHeadless(ProjectResetTests test) : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            request.Method.Should().Be(HttpMethod.Delete);
            await test.Step("delete copy");
            return new(test._failingStep == "sync in progress" ? HttpStatusCode.Conflict : HttpStatusCode.OK);
        }
    }

    // Another connection, so it only sees what is committed
    private Task<Project> GetProject() => _fwHeadlessServices.GetDbContext().Projects.AsNoTracking().SingleAsync(p => p.Code == _code);

    private async Task CreateProject()
    {
        var id = await _projectService.CreateProject(new(null, "Reset", "", _code, ProjectType.FLEx, RetentionPolicy.Test, false, null, null));
        await _services.GetDbContext().Projects.Where(p => p.Id == id).ExecuteUpdateAsync(u => u.SetProperty(p => p.RepoSizeInKb, 5));
        ForgetEntities();
    }

    // As in a new request
    private void ForgetEntities() => _services.GetDbContext().ChangeTracker.Clear();

    [Fact]
    public async Task AReset_CanBeSeen_UntilTheRepoIsReplaced()
    {
        await CreateProject();

        await _projectService.ResetProject(new(_code));
        (await GetProject()).RepoSizeInKb.Should().Be(0);
        ForgetEntities();
        await _projectService.FinishReset(_code, new MemoryStream());

        _steps.Should().Equal(
            ("delete copy", ResetStatus.Starting),
            ("reset repo", ResetStatus.Starting),
            ("replace repo", ResetStatus.InProgress));
        (await GetProject()).ResetStatus.Should().Be(ResetStatus.None);
    }

    [Theory]
    [InlineData("sync in progress")]
    [InlineData("delete copy")]
    [InlineData("reset repo")]
    public async Task AResetThatFails_CanBeRepeated(string failingStep)
    {
        await CreateProject();
        _failingStep = failingStep;

        var reset = () => _projectService.ResetProject(new(_code));
        if (failingStep == "sync in progress") await reset.Should().ThrowAsync<ProjectSyncInProgressException>();
        else await reset.Should().ThrowAsync<HttpRequestException>();

        var project = await GetProject();
        project.ResetStatus.Should().Be(ResetStatus.None, "syncs must go on");
        project.RepoSizeInKb.Should().Be(5);
        _failingStep = null;
        await reset.Should().NotThrowAsync();
        (await GetProject()).ResetStatus.Should().Be(ResetStatus.InProgress);
    }

    /// <summary>Lexbox was stopped while the old repo may still have been there</summary>
    [Fact]
    public async Task AnInterruptedReset_CannotBeFinished_ButRepeated()
    {
        await CreateProject();
        await _services.GetDbContext().Projects.Where(p => p.Code == _code)
            .ExecuteUpdateAsync(u => u.SetProperty(p => p.ResetStatus, ResetStatus.Starting));

        var leaveEmpty = () => _projectService.FinishReset(_code);
        await leaveEmpty.Should().ThrowAsync<ProjectResetException>("the old repo would stay");
        ForgetEntities();

        await _projectService.ResetProject(new(_code));
        _steps.Select(s => s.Step).Should().Equal("delete copy", "reset repo");
        (await GetProject()).ResetStatus.Should().Be(ResetStatus.InProgress);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ASecondReset_DoesNothing(bool atTheSameTime)
    {
        await CreateProject();
        using var otherRequest = _testing.ConfigureServices();
        Task? second = null;
        if (atTheSameTime) _duringRepoReset = () => second = CreateProjectService(otherRequest).ResetProject(new(_code));
        await _projectService.ResetProject(new(_code));
        second ??= CreateProjectService(otherRequest).ResetProject(new(_code));

        var waitForSecond = () => second.WaitAsync(TimeSpan.FromSeconds(30));
        await waitForSecond.Should().ThrowAsync<NotFoundException>();
        (await GetProject()).ResetStatus.Should().Be(ResetStatus.InProgress);
        _steps.Select(s => s.Step).Should().Equal("delete copy", "reset repo");
    }
}
