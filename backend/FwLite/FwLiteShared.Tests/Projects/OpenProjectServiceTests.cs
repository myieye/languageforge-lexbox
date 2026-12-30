using System.Net;
using System.Net.Http.Json;
using FwLiteShared.Auth;
using FwLiteShared.Events;
using FwLiteShared.KeepAwake;
using FwLiteShared.Projects;
using FwLiteShared.Services;
using FwLiteShared.Tests.AppUpdate;
using LcmCrdt;
using LexCore.Entities;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.Identity.Client;
using Moq;

namespace FwLiteShared.Tests.Projects;

public class OpenProjectServiceTests : IDisposable
{
    private static readonly LexboxServer Server = new(new("https://lexbox.org"), "Lexbox");
    private static readonly Guid ProjectId = Guid.NewGuid();
    private static readonly OpenProjectRequest Request = new(Server, ProjectId);

    private readonly string _projectPath = Directory.CreateTempSubdirectory("fwlite-open-link-").FullName;
    private readonly ServiceProvider _services;
    private readonly InMemoryPreferencesService _preferences = new();
    private readonly GlobalEventBus _eventBus = new(NullLogger<GlobalEventBus>.Instance);
    private readonly List<IFwEvent> _events = [];
    private readonly MemoryCache _cache = new(new MemoryCacheOptions());
    private readonly Mock<INetworkStatus> _network = new();
    private readonly CrdtProjectsService _localProjects;
    private readonly TestClient _client;
    private readonly ProjectDownloads _downloads = new();
    private readonly OAuthClientFactory _clientFactory;
    private readonly OpenProjectService _service;

    public OpenProjectServiceTests()
    {
        _services = new ServiceCollection()
            .AddLogging()
            .AddSingleton<IConfiguration>(new ConfigurationRoot([]))
            .AddLcmCrdtClient()
            .Configure<LcmCrdtConfig>(config => config.ProjectPath = _projectPath)
            .BuildServiceProvider();
        _localProjects = _services.GetRequiredService<CrdtProjectsService>();
        _eventBus.OnGlobalEvent.Subscribe(_events.Add);
        _network.Setup(n => n.IsOnline).Returns(true);
        _client = new TestClient(_eventBus);
        var options = Options.Create(new AuthConfig { LexboxServers = [Server], ClientId = "test" });
        var clientFactory = new Mock<OAuthClientFactory>(_services, options, NullLogger<OAuthClientFactory>.Instance, null!);
        clientFactory.Setup(f => f.GetClient(Server)).Returns(_client);
        _clientFactory = clientFactory.Object;
        var lexboxProjects = new LexboxProjectService(clientFactory.Object, NullLogger<LexboxProjectService>.Instance, options, _cache, null!, _eventBus);
        _service = new OpenProjectService(_preferences, lexboxProjects, _localProjects, _downloads, clientFactory.Object, _network.Object, _eventBus, NullLogger<OpenProjectService>.Instance);
    }

    public void Dispose()
    {
        _services.Dispose();
        Directory.Delete(_projectPath, recursive: true);
    }

    private static FieldWorksLiteProject ServerProject(Guid id, string code = "server-code", bool crdt = true) =>
        new(id, code, "Server name", true, crdt, ProjectRole.EditorLite);

    [Fact]
    public void KeepsALinkUntilItIsAnswered()
    {
        _service.Receive(Request.Link).Should().BeTrue();

        _events.Should().ContainSingle().Which.Should().BeOfType<OpenProjectRequestedEvent>();
        _service.PendingRequest().Should().Be(Request);
        _service.PendingRequest().Should().Be(Request, "looking at it doesn't answer it");

        _service.FinishRequest(Request);
        _service.PendingRequest().Should().BeNull();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("https://example.org/open/0f8fad5b-d9cb-469f-a165-70867728950e")]
    [InlineData("https://lexbox.org/open/x")]
    public void ABadLinkChangesNothing(string? link)
    {
        _service.Receive(Request.Link);
        _events.Clear();

        _service.Receive(link).Should().BeFalse();

        _events.Should().BeEmpty();
        _service.PendingRequest().Should().Be(Request);
    }

    [Fact]
    public void ANewerLinkSurvivesTheAnswerToAnOlderOne()
    {
        var newer = new OpenProjectRequest(Server, Guid.NewGuid());
        _service.Receive(Request.Link);
        _service.Receive(newer.Link);

        _service.FinishRequest(Request);

        _service.PendingRequest().Should().Be(newer);
    }

    [Fact]
    public void AStoredLinkIsCheckedAgain()
    {
        _preferences.Set(nameof(PreferenceKey.PendingOpenProject), "https://no-longer-known.org/open/" + ProjectId);
        _service.PendingRequest().Should().BeNull();
    }

    [Fact]
    public async Task FindsAProjectOnThisDeviceWithoutAskingTheServer()
    {
        await _localProjects.CreateProject(new("Local name", "local-code", ProjectId));

        var result = await _service.FindProject(Request);

        result.State.Should().Be(FindProjectState.OnThisDevice);
        result.Project!.Code.Should().Be("local-code");
        result.Project.Name.Should().Be("Local name");
        _client.Requests.Should().Be(0);
        _client.Refreshes.Should().Be(0);
    }

    [Theory]
    [InlineData(true, FindProjectState.NotLoggedIn)]
    [InlineData(false, FindProjectState.Offline)]
    public async Task LoggedOut(bool online, FindProjectState expected)
    {
        _client.Accounts.Clear();
        _network.Setup(n => n.IsOnline).Returns(online);

        (await _service.FindProject(Request)).State.Should().Be(expected);
        _client.Requests.Should().Be(0);
    }

    [Fact]
    public async Task AnEndedLoginAsksToLogIn()
    {
        _client.RefreshError = new MsalUiRequiredException("invalid_grant", "expired");
        (await _service.FindProject(Request)).State.Should().Be(FindProjectState.NotLoggedIn);
    }

    [Fact]
    public async Task OfflineWithALogin()
    {
        _client.RefreshError = new HttpRequestException("no network");
        (await _service.FindProject(Request)).State.Should().Be(FindProjectState.Offline);
    }

    [Fact]
    public async Task TheServerCantBeReached()
    {
        _client.Respond = () => throw new HttpRequestException("no network");
        (await _service.FindProject(Request)).State.Should().Be(FindProjectState.Offline);
    }

    [Fact]
    public async Task TheServerDoesntAnswer()
    {
        _client.Respond = () => throw new TaskCanceledException("timed out");
        (await _service.FindProject(Request)).State.Should().Be(FindProjectState.Offline);
    }

    [Fact]
    public async Task TheServerFails()
    {
        _client.Respond = () => new(HttpStatusCode.InternalServerError);
        (await _service.FindProject(Request)).State.Should().Be(FindProjectState.ServerError);
    }

    [Fact]
    public async Task RefreshesTheLoginBeforeAsking()
    {
        _client.Respond = () =>
        {
            _client.Refreshes.Should().Be(1);
            return TestClient.List(ServerProject(ProjectId));
        };

        var result = await _service.FindProject(Request);

        result.State.Should().Be(FindProjectState.CanDownload);
        result.Project!.Id.Should().Be(ProjectId);
        result.Project.Server.Should().Be(Server);
        result.LoggedInAs.Should().Be("Test user");
        _localProjects.ListProjects().Should().BeEmpty("finding a project doesn't download it");
    }

    [Fact]
    public async Task TheHomePageLoadsItsListAgain()
    {
        _cache.Set(LexboxProjectService.ProjectListCacheKey(Server), new ListProjectsResult([], false));
        _client.Respond = () => TestClient.List(ServerProject(ProjectId));

        await _service.FindProject(Request);

        _cache.TryGetValue(LexboxProjectService.ProjectListCacheKey(Server), out _).Should().BeFalse();
    }

    [Fact]
    public async Task NotAMemberOrUnknown()
    {
        _client.Respond = () => TestClient.List(ServerProject(Guid.NewGuid()));

        var result = await _service.FindProject(Request);

        result.State.Should().Be(FindProjectState.NotAvailable);
        result.Project.Should().BeNull();
        result.LoggedInAs.Should().Be("Test user");
    }

    [Fact]
    public async Task NotSetUpForFwLite()
    {
        _client.Respond = () => TestClient.List(ServerProject(ProjectId, crdt: false));
        (await _service.FindProject(Request)).State.Should().Be(FindProjectState.NotSetUpForFwLite);
    }

    [Fact]
    public async Task AnotherProjectHasTheSameCode()
    {
        await _localProjects.CreateProject(new("Another", "server-code", Guid.NewGuid()));
        _client.Respond = () => TestClient.List(ServerProject(ProjectId));
        (await _service.FindProject(Request)).State.Should().Be(FindProjectState.CodeInUse);
    }

    [Fact]
    public async Task ALocalProjectWithTheSameCodeCantBeRead()
    {
        await File.WriteAllTextAsync(Path.Combine(_projectPath, "server-code.sqlite"), "not a database");
        _client.Respond = () => TestClient.List(ServerProject(ProjectId));
        (await _service.FindProject(Request)).State.Should().Be(FindProjectState.LocalProjectUnreadable);
    }

    [Fact]
    public async Task AnAdminWhoIsNoMember()
    {
        _client.Respond = () => TestClient.List(true);
        (await _service.FindProject(Request)).State.Should().Be(FindProjectState.NotAMember);
    }

    [Fact]
    public async Task AProjectIsNotReadyWhileItIsDownloaded()
    {
        var model = new ProjectModel("Server name", "server-code", true, false, true, Id: ProjectId);
        var synced = new TaskCompletionSource();
        var created = new TaskCompletionSource();
        var download = _downloads.Run(model, ProjectId, () => _localProjects.CreateProject(new("Server name", "server-code", ProjectId,
            AfterCreate: async (_, _) =>
            {
                created.SetResult();
                await synced.Task;
            })));
        await created.Task;

        (await _service.FindProject(Request)).Should().Be(new FindProjectResult(FindProjectState.Downloading, model));
        await _downloads.Invoking(d => d.Run(model, ProjectId, () => Task.CompletedTask)).Should().ThrowAsync<InvalidOperationException>();

        synced.SetResult();
        await download;
        (await _service.FindProject(Request)).State.Should().Be(FindProjectState.OnThisDevice);
    }

    [Fact]
    public async Task AFailedDownloadCanBeTriedAgain()
    {
        var model = new ProjectModel("Server name", "server-code", true, false, true, Id: ProjectId);
        _client.Respond = () => TestClient.List(ServerProject(ProjectId));

        await _downloads.Invoking(d => d.Run(model, ProjectId, () => throw new HttpRequestException("no network"))).Should().ThrowAsync<HttpRequestException>();

        (await _service.FindProject(Request)).State.Should().Be(FindProjectState.CanDownload);
    }

    [Fact]
    public async Task DownloadingFromAnywhereInTheAppIsNoticed()
    {
        FindProjectResult? whileDownloading = null;
        var keepAwake = new Mock<IKeepAwake>();
        keepAwake.Setup(k => k.RunAsync(It.IsAny<KeepAwakeWork>(), It.IsAny<Func<Task<CrdtProject>>>()))
            .Returns(async () =>
            {
                whileDownloading = await _service.FindProject(Request);
                return null!;
            });
        var projects = new CombinedProjectsService(null!, _localProjects, [], _clientFactory, null!, keepAwake.Object, null!, null!, new MemoryCache(new MemoryCacheOptions()), null!, null!, null!, _downloads, _services);

        await projects.DownloadProject(new ProjectModel("Server name", "server-code", true, false, true, Server: Server, Id: ProjectId));

        whileDownloading!.State.Should().Be(FindProjectState.Downloading);
    }

    private class TestClient : OAuthClient
    {
        public readonly List<IAccount> Accounts;
        public Exception? RefreshError;
        public Func<HttpResponseMessage> Respond = () => List();
        public int Requests;
        public int Refreshes;

        public TestClient(GlobalEventBus eventBus) : this(eventBus,
            [Mock.Of<IAccount>(a => a.Username == "Test user" && a.HomeAccountId == new AccountId("uid.tid", "uid", "tid"))], new HandlerFactory())
        {
        }

        private TestClient(GlobalEventBus eventBus, List<IAccount> accounts, HandlerFactory handlerFactory)
            : base(Application(accounts), OpenProjectServiceTests.Server, NullLogger<OAuthClient>.Instance, eventBus, handlerFactory)
        {
            Accounts = accounts;
            handlerFactory.Respond = () =>
            {
                Requests++;
                return Respond();
            };
        }

        private static IPublicClientApplication Application(List<IAccount> accounts)
        {
            var app = new Mock<IPublicClientApplication>(MockBehavior.Strict);
            app.Setup(a => a.GetAccountsAsync()).ReturnsAsync(() => [.. accounts]);
            app.Setup(a => a.RemoveAsync(It.IsAny<IAccount>())).Returns<IAccount>(a => { accounts.Remove(a); return Task.CompletedTask; });
            return app.Object;
        }

        public static HttpResponseMessage List(params FieldWorksLiteProject[] projects) => List(false, projects);

        public static HttpResponseMessage List(bool canDownloadByCode, params FieldWorksLiteProject[] projects) =>
            new(HttpStatusCode.OK) { Content = JsonContent.Create(new ListProjectsResult(projects, canDownloadByCode), options: LexboxProjectService.ListProjectsJsonOptions) };

        internal override Task<AuthenticationResult> AcquireTokenSilentAsync(IAccount account, bool forceRefresh)
        {
            if (forceRefresh) Refreshes++;
            if (RefreshError is not null) throw RefreshError;
            return Task.FromResult(new AuthenticationResult("token", false, "uid", DateTimeOffset.UtcNow.AddHours(1), DateTimeOffset.UtcNow.AddHours(1),
                "tid", account, "id-token", [], Guid.NewGuid()));
        }

        private class HandlerFactory : IHttpMessageHandlerFactory
        {
            public Func<HttpResponseMessage> Respond = null!;
            public HttpMessageHandler CreateHandler(string name) => new Handler(this);
        }

        private class Handler(HandlerFactory factory) : HttpMessageHandler
        {
            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                request.RequestUri.Should().Be(new Uri("https://lexbox.org/api/crdt/listProjectsV2"));
                return Task.FromResult(factory.Respond());
            }
        }
    }
}
