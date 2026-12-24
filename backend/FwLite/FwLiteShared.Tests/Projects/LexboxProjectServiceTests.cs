using FwLiteShared.Auth;
using FwLiteShared.Events;
using FwLiteShared.Projects;
using LexCore.Entities;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;

namespace FwLiteShared.Tests.Projects;

public class LexboxProjectServiceTests
{
    private static readonly LexboxServer Server = new(new Uri("https://example.test/"), "Test");
    private static readonly ListProjectsResult SomeProjects = new(
        [new FieldWorksLiteProject(Guid.NewGuid(), "code", "name", false, true, ProjectRole.Editor)], false);

    // A failure cached as "no projects" kept the list empty for minutes after the connection came back.
    [Fact]
    public async Task GetLexboxProjects_DoesNotCacheFailedFetch()
    {
        var service = new FakeFetchLexboxProjectService(null, SomeProjects);

        (await service.GetLexboxProjects(Server)).Should().BeNull();
        (await service.GetLexboxProjects(Server)).Should().Be(SomeProjects);
        service.FetchCount.Should().Be(2);
    }

    [Fact]
    public async Task GetLexboxProjects_CachesSuccessfulFetch()
    {
        var service = new FakeFetchLexboxProjectService(SomeProjects, null);

        (await service.GetLexboxProjects(Server)).Should().Be(SomeProjects);
        (await service.GetLexboxProjects(Server)).Should().Be(SomeProjects);
        service.FetchCount.Should().Be(1);
    }

    // The late answer was cached after the logout had cleared the cache, so the next account saw the previous one's projects.
    [Fact]
    public async Task GetLexboxProjects_DoesNotCacheAnAnswerFromBeforeALogout()
    {
        var beforeLogout = new TaskCompletionSource<ListProjectsResult?>();
        var nextAccountsProjects = new ListProjectsResult([], true);
        var service = new FakeFetchLexboxProjectService(beforeLogout.Task, Task.FromResult<ListProjectsResult?>(nextAccountsProjects));

        var lateRequest = service.GetLexboxProjects(Server);
        service.EventBus.PublishEvent(new AuthenticationChangedEvent(Server, AuthenticationChangeCause.Logout));
        beforeLogout.SetResult(SomeProjects);
        await lateRequest;

        (await service.GetLexboxProjects(Server)).Should().Be(nextAccountsProjects);
        (await service.GetLexboxProjects(Server)).Should().Be(nextAccountsProjects);
        service.FetchCount.Should().Be(2);
    }

    private class FakeFetchLexboxProjectService(GlobalEventBus eventBus, Task<ListProjectsResult?>[] results) : LexboxProjectService(
        new OAuthClientFactory(Mock.Of<IServiceProvider>(), Options, NullLogger<OAuthClientFactory>.Instance),
        NullLogger<LexboxProjectService>.Instance,
        Options,
        new MemoryCache(new MemoryCacheOptions()),
        new LexboxProjectChangeListener(Mock.Of<IServiceProvider>(), Options, eventBus, NullLogger<LexboxProjectChangeListener>.Instance),
        eventBus)
    {
        private static readonly IOptions<AuthConfig> Options =
            Microsoft.Extensions.Options.Options.Create(new AuthConfig { ClientId = "test", LexboxServers = [Server] });

        public FakeFetchLexboxProjectService(params Task<ListProjectsResult?>[] results)
            : this(new GlobalEventBus(NullLogger<GlobalEventBus>.Instance), results) { }

        public FakeFetchLexboxProjectService(params ListProjectsResult?[] results)
            : this([.. results.Select(Task.FromResult)]) { }

        public GlobalEventBus EventBus { get; } = eventBus;

        public int FetchCount { get; private set; }

        internal override Task<ListProjectsResult?> FetchLexboxProjects(LexboxServer server) =>
            results[FetchCount++];
    }
}
