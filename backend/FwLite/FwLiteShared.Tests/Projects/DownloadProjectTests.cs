using System.Net;
using System.Text;
using System.Text.Json;
using FwLiteShared.Auth;
using FwLiteShared.Events;
using FwLiteShared.Projects;
using FwLiteShared.Services;
using FwLiteShared.Tests.AppUpdate;
using LcmCrdt;
using LexCore.Entities;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.Identity.Client;
using Moq;
using SIL.Harmony;
using SIL.Harmony.Config;
using SIL.Harmony.Core;

namespace FwLiteShared.Tests.Projects;

public class DownloadProjectTests : IAsyncLifetime
{
    private static readonly LexboxServer Server = new(new Uri("https://example.test/"), "Test");
    private static readonly ProjectModel Project = new("Test project", "test-project", Crdt: true, Fwdata: false, Lexbox: true,
        Server: Server, Id: Guid.Parse("7d3c1f52-84a6-4c0e-9b1d-5f2e6a8c0b47"));

    private readonly string _projectPath = Directory.CreateTempSubdirectory("fwlite-download-project-").FullName;
    private readonly FakeLexbox _lexbox = new();
    private readonly ServiceProvider _services;

    private CombinedProjectsService CombinedProjects => _services.GetRequiredService<CombinedProjectsService>();
    private CrdtProjectsService CrdtProjects => _services.GetRequiredService<CrdtProjectsService>();

    public DownloadProjectTests()
    {
        _services = new ServiceCollection()
            .AddSingleton<IConfiguration>(new ConfigurationRoot([]))
            .AddFwLiteShared(Mock.Of<IHostEnvironment>(e => e.EnvironmentName == Environments.Production))
            .Configure<AuthConfig>(config => config.LexboxServers = [Server])
            .Configure<LcmCrdtConfig>(config => config.ProjectPath = _projectPath)
            .AddSingleton<IHttpMessageHandlerFactory>(_lexbox)
            .AddSingleton<OAuthClientFactory, SignedInClientFactory>()
            .AddSingleton(Mock.Of<ILexboxSignalRConnectionFactory>())
            .AddSingleton<IPreferencesService, InMemoryPreferencesService>()
            .BuildServiceProvider();
        _lexbox.JsonOptions = _services.GetRequiredService<IOptions<HarmonyConfig>>().Value.JsonSerializerOptions;
    }

    public Task InitializeAsync() => Task.CompletedTask;

    public async Task DisposeAsync()
    {
        // pooled connections keep the downloaded projects' files open
        foreach (var file in Directory.EnumerateFiles(_projectPath, "*.sqlite", SearchOption.AllDirectories))
        {
            await using var connection = new SqliteConnection($"Data Source={file}");
            SqliteConnection.ClearPool(connection);
        }
        await _services.DisposeAsync();
        Directory.Delete(_projectPath, recursive: true);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task WhenTheServerCannotBeReached_TheDownloadFailsAndCanBeRetried(bool useProjectFolders)
    {
        _services.GetRequiredService<IOptions<LcmCrdtConfig>>().Value.UseProjectFolders = useProjectFolders;
        _lexbox.Online = false;

        var download = () => CombinedProjects.DownloadProject(Project);

        (await download.Should().ThrowAsync<InvalidOperationException>())
            .Which.Message.Should().NotContain(Project.Name, "it is sent in error reports, and redacting quoted names misses some");
        CrdtProjects.ListProjects().Should().BeEmpty();
        Directory.EnumerateFiles(_projectPath, "*.sqlite*", SearchOption.AllDirectories).Should().BeEmpty();

        _lexbox.Online = true;
        await download.Should().NotThrowAsync("the server can be reached again");
        CrdtProjects.ListProjects().Should().ContainSingle().Which.Data!.Id.Should().Be(Project.Id!.Value);
    }

    [Fact]
    public async Task WhenTheConnectionIsLostDuringTheSync_TheDownloadFails()
    {
        _lexbox.FailChanges = true;

        var download = () => CombinedProjects.DownloadProject(Project);

        await download.Should().ThrowAsync<InvalidOperationException>();
        CrdtProjects.ListProjects().Should().BeEmpty();
    }

    // Otherwise an app that is stopped during the download has an empty project, which can't be opened or downloaded again
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AProjectIsNotOnThisDeviceUntilItsDownloadIsComplete(bool useProjectFolders)
    {
        _services.GetRequiredService<IOptions<LcmCrdtConfig>>().Value.UseProjectFolders = useProjectFolders;
        var (filesExisted, listed) = (false, true);
        _lexbox.OnChanges = () =>
        {
            filesExisted = Directory.EnumerateFiles(_projectPath, "*.sqlite", SearchOption.AllDirectories).Any();
            listed = CrdtProjects.ListProjects().Any();
        };

        await CombinedProjects.DownloadProject(Project);

        filesExisted.Should().BeTrue();
        listed.Should().BeFalse();
        CrdtProjects.ListProjects().Should().ContainSingle();
    }

    [Fact]
    public async Task AProjectWithNoCommits_CanBeDownloaded()
    {
        await CombinedProjects.DownloadProject(Project);

        CrdtProjects.ListProjects().Should().ContainSingle().Which.Name.Should().Be(Project.Code);
    }

    [Fact]
    public async Task ADownloadThatWasKilledHalfway_IsNotListedAndCanBeRepeated()
    {
        var killed = Directory.CreateDirectory(Path.Join(_projectPath, "killed")).FullName;
        _lexbox.OnChanges = () =>
        {
            CrdtProjects.ListProjects().Should().BeEmpty("it isn't complete yet");
            // what is on the disk if the app stops here; SQLite makes the -shm file again, and Windows may lock it
            foreach (var file in Directory.GetFiles(_projectPath).Where(f => !f.EndsWith("-shm")))
            {
                var copy = Path.Join(killed, Path.GetFileName(file));
                // can't be read during the download
                if (file.EndsWith(".unfinished")) File.WriteAllText(copy, "");
                else File.Copy(file, copy, overwrite: true);
            }
        };
        await CombinedProjects.DownloadProject(Project);
        _lexbox.OnChanges = null;
        CrdtProjects.ListProjects().Should().ContainSingle();

        _services.GetRequiredService<IOptions<LcmCrdtConfig>>().Value.ProjectPath = killed;
        Directory.GetFiles(killed, "*.sqlite").Should().ContainSingle();
        CrdtProjects.ListProjects().Should().BeEmpty();
        await CombinedProjects.DownloadProject(Project);

        CrdtProjects.ListProjects().Should().ContainSingle();
    }

    private class SignedInClientFactory(IServiceProvider provider, IOptions<AuthConfig> options, ILogger<OAuthClientFactory> logger,
        GlobalEventBus eventBus, IHttpMessageHandlerFactory handlerFactory) : OAuthClientFactory(provider, options, logger)
    {
        private readonly SignedInClient _client = new(eventBus, handlerFactory);
        public override OAuthClient GetClient(LexboxServer server) => _client;
    }

    private class SignedInClient(GlobalEventBus eventBus, IHttpMessageHandlerFactory handlerFactory)
        : OAuthClient(ApplicationWithAccount(), Server, NullLogger<OAuthClient>.Instance, eventBus, handlerFactory)
    {
        private static IPublicClientApplication ApplicationWithAccount()
        {
            var account = Mock.Of<IAccount>(a => a.Username == "Test User" && a.HomeAccountId == new AccountId("uid.tid", "uid", "tid"));
            var application = new Mock<IPublicClientApplication>();
            application.Setup(a => a.GetAccountsAsync()).ReturnsAsync([account]);
            return application.Object;
        }

        internal override Task<AuthenticationResult> AcquireTokenSilentAsync(IAccount account, bool forceRefresh) =>
            Task.FromResult(new AuthenticationResult("token", false, null, DateTimeOffset.UtcNow.AddHours(1), DateTimeOffset.UtcNow.AddHours(1),
                null, account, null, DefaultScopes, Guid.Empty));
    }

    /// <summary>A server whose project has no commits</summary>
    private class FakeLexbox : HttpMessageHandler, IHttpMessageHandlerFactory
    {
        public bool Online { get; set; } = true;
        public bool FailChanges { get; set; }
        public Action? OnChanges { get; set; }
        public JsonSerializerOptions JsonOptions { get; set; } = null!;

        public HttpMessageHandler CreateHandler(string name) => this;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (!Online) throw new HttpRequestException("The server can't be reached");
            if (request.RequestUri!.Segments[^1] == "changes") OnChanges?.Invoke();
            var noCommits = new SyncState(new Dictionary<Guid, long>());
            return Task.FromResult(request.RequestUri.Segments[^1] switch
            {
                "checkConnection" => new HttpResponseMessage(HttpStatusCode.OK),
                "get" => Json(noCommits),
                "changes" when FailChanges => throw new HttpRequestException("The connection was lost"),
                "changes" => Json(new ChangesResult<Commit>([], noCommits)),
                "listProjectsV2" => Json(new ListProjectsResult([], false)),
                _ => new HttpResponseMessage(HttpStatusCode.NotFound)
            });
        }

        private HttpResponseMessage Json<T>(T value) => new(HttpStatusCode.OK)
        {
            Content = new StringContent(JsonSerializer.Serialize(value, JsonOptions), Encoding.UTF8, "application/json")
        };
    }
}
