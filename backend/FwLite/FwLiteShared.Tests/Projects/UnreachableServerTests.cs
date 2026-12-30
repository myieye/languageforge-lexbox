using FwLiteShared.Auth;
using FwLiteShared.Events;
using FwLiteShared.Projects;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.Identity.Client;
using Moq;

namespace FwLiteShared.Tests.Projects;

// The home screen offers "Try again" for an unreachable server and "Log in" for a logged-out one, so the
// login state and the project list have to agree on which of the two it is.
public class UnreachableServerTests
{
    private static readonly LexboxServer Server = new(new Uri("https://example.test/"), "Test");
    private static readonly IOptions<AuthConfig> AuthOptions =
        Options.Create(new AuthConfig { ClientId = "test", LexboxServers = [Server], SystemWebViewLogin = true });

    [Fact]
    public async Task OfflineWithAnExpiredToken_IsLoggedInAndUnreachable()
    {
        var (auth, projects) = BuildServices(new MsalServiceException("service_error", "offline"));

        (await auth.Servers()).Should().Equal(new ServerStatus("Test", true, "pat", Server));
        var result = await projects.ServerProjects(Server.Id, false);
        result!.Unreachable.Should().BeTrue();
        result.Projects.Should().BeEmpty();
        result.CanDownloadByCode.Should().BeFalse();
    }

    [Fact]
    public async Task ExpiredLogin_IsLoggedOutAndNotUnreachable()
    {
        var (auth, projects) = BuildServices(new MsalUiRequiredException("invalid_grant", "expired"));

        (await projects.ServerProjects(Server.Id, false))!.Unreachable.Should().BeFalse();
        (await auth.Servers()).Should().Equal(new ServerStatus("Test", false, null, Server));
    }

    private static (AuthService, CombinedProjectsService) BuildServices(Exception refreshFailure)
    {
        var eventBus = new GlobalEventBus(NullLogger<GlobalEventBus>.Instance);
        List<IAccount> accounts =
            [Mock.Of<IAccount>(a => a.Username == "pat" && a.HomeAccountId == new AccountId("uid.tid", "uid", "tid"))];
        var app = new Mock<IPublicClientApplication>(MockBehavior.Strict);
        app.Setup(a => a.GetAccountsAsync()).ReturnsAsync(() => [.. accounts]);
        app.Setup(a => a.RemoveAsync(It.IsAny<IAccount>())).Callback<IAccount>(a => accounts.Remove(a)).Returns(Task.CompletedTask);

        var clientFactory = new FakeOAuthClientFactory(new OfflineOAuthClient(app.Object, eventBus, refreshFailure));
        var lexboxProjects = new LexboxProjectService(clientFactory,
            NullLogger<LexboxProjectService>.Instance,
            AuthOptions,
            new MemoryCache(new MemoryCacheOptions()),
            new LexboxProjectChangeListener(Mock.Of<IServiceProvider>(), AuthOptions, eventBus, NullLogger<LexboxProjectChangeListener>.Instance),
            eventBus);
        return (
            new AuthService(lexboxProjects, clientFactory, NullLogger<AuthService>.Instance, AuthOptions),
            // a list that couldn't be loaded doesn't get as far as the other services
            new CombinedProjectsService(lexboxProjects, null!, [], clientFactory, null!, null!, null!, null!, null!, null!, null!, null!, null!, null!));
    }

    private sealed class FakeOAuthClientFactory(OAuthClient client)
        : OAuthClientFactory(Mock.Of<IServiceProvider>(), AuthOptions, NullLogger<OAuthClientFactory>.Instance)
    {
        public override OAuthClient GetClient(LexboxServer server) => client;
    }

    private sealed class OfflineOAuthClient(IPublicClientApplication application, GlobalEventBus eventBus, Exception refreshFailure)
        : OAuthClient(application, Server, NullLogger<OAuthClient>.Instance, eventBus)
    {
        internal override Task<AuthenticationResult> AcquireTokenSilentAsync(IAccount account, bool forceRefresh) =>
            throw refreshFailure;
    }
}
