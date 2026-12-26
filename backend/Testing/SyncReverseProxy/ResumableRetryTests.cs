using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using Chorus.Model;
using Chorus.Utilities;
using Chorus.VcsDrivers.Mercurial;
using LexCore;
using LexCore.Analytics;
using LexCore.Auth;
using LexCore.Entities;
using LexCore.ServiceInterfaces;
using LexSyncReverseProxy;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Time.Testing;
using Moq;
using SIL.Progress;

namespace Testing.SyncReverseProxy;

/// <summary>
/// Runs Chorus' own resumable client through the real proxy, with a fake hgresume behind it.
/// </summary>
// Chorus keeps the login in a static setting, so not in parallel with tests that Send/Receive as another user
[Collection("FLEx Bridge")]
public class ResumableRetryTests : IAsyncLifetime
{
    private const string ProjectCode = "test-project";
    private const string OtherProjectCode = "other-project";
    private const string User = "user";
    private const string Password = "pass";
    private const int LoopLimit = 10;
    // At 0, 20, 40 and 60 seconds
    private const int RequestsInGracePeriod = 4;

    private readonly StringBuilderProgress _progress = new() { ProgressIndicator = new NullProgressIndicator() };
    private readonly DirectoryInfo _dir = Directory.CreateTempSubdirectory("resumable-retry-");
    private readonly HttpClient _httpClient = new();
    private readonly FakeTimeProvider _clock = new(DateTimeOffset.UtcNow);
    private WebApplication _hgResume = null!;
    private WebApplication _proxy = null!;
    private string _proxyUrl = null!;

    private bool _canSync = true;
    private string _commonBase = "0";
    private int _transferRequests;
    private int _missingRequests;
    private Func<HttpContext, int, Task> _answerTransfer = (_, _) => Task.CompletedTask;

    public async Task InitializeAsync()
    {
        _hgResume = await Start(_ => { }, app => app.Run(async context =>
        {
            if (context.Request.Path.Value!.EndsWith("getRevisions"))
            {
                // hash:branch, and hg leaves the default branch empty
                await context.Response.WriteAsync($"{_commonBase}:");
                return;
            }
            var count = Interlocked.Increment(ref _transferRequests);
            // The client asks only this between two requests, so it's the way out of an endless loop
            if (count >= LoopLimit) _progress.CancelRequested = true;
            await _answerTransfer(context, count);
        }));

        var lexProxyService = new Mock<ILexProxyService>();
        lexProxyService.Setup(s => s.GetDestinationPrefix(It.IsAny<HgType>())).Returns(new RequestInfo(_hgResume.Urls.First()));
        lexProxyService.Setup(s => s.Login(It.IsAny<LoginRequest>())).ReturnsAsync((LoginRequest login) =>
            login.Password != Password ? null : new LexAuthUser
            {
                Id = Guid.NewGuid(),
                Name = User,
                Role = UserRole.user,
                Projects = [],
                Locale = "en"
            });
        var permissionService = new Mock<IPermissionService>();
        permissionService.Setup(s => s.CanSyncProject(It.IsAny<string>())).ReturnsAsync(() =>
        {
            if (!_canSync && Interlocked.Increment(ref _transferRequests) >= LoopLimit) _progress.CancelRequested = true;
            return _canSync;
        });
        var sendReceiveService = new Mock<ISendReceiveService>();
        sendReceiveService.Setup(s => s.BeginSendReceive(It.IsAny<string>())).ReturnsAsync(Mock.Of<IDisposable>());

        _proxy = await Start(services =>
        {
            services.AddSyncProxy();
            services.AddSingleton<TimeProvider>(_clock);
            services.AddAuthorization(options => options.AddPolicy(ProxyKernel.UserHasAccessToProjectPolicy,
                policy => policy.RequireAuthenticatedUser().AddRequirements(new LexSyncReverseProxy.Auth.UserHasAccessToProjectRequirement())));
            services.AddSingleton(lexProxyService.Object);
            services.AddSingleton(permissionService.Object);
            services.AddSingleton(sendReceiveService.Object);
            services.AddSingleton(Mock.Of<ILexboxAnalyticsService>());
        }, app =>
        {
            app.UseStatusCodePages();
            app.UseRouting();
            app.UseResumableStatusHack();
            app.UseAuthentication();
            app.UseAuthorization();
            app.MapSyncProxy();
        });
        _proxyUrl = _proxy.Urls.First();
    }

    public async Task DisposeAsync()
    {
        _httpClient.Dispose();
        await _proxy.DisposeAsync();
        await _hgResume.DisposeAsync();
        _dir.Delete(recursive: true);
    }

    [Fact]
    public void Push_StopsWhenTheUserLosesAccessDuringIt()
    {
        var repo = CreateRepoWithUnsentCommit();
        _answerTransfer = (context, _) =>
        {
            _canSync = false;
            return ReceivedFirstChunk(context);
        };

        Push(repo);

        _transferRequests.Should().Be(2);
        _progress.ErrorEncountered.Should().BeTrue();
        _progress.Text.Should().Contain("no longer have access");
        _progress.Text.Should().Contain("Your changes were not sent.");
    }

    [Theory]
    [InlineData(400, "UNKNOWNID")]
    [InlineData(404, null)]
    public void Push_StopsWhenTheRepoStaysMissing(int status, string? hgResumeStatus)
    {
        var repo = CreateRepoWithUnsentCommit();
        _answerTransfer = (context, count) => count == 1 ? ReceivedFirstChunk(context) : RepoIsMissing(context, status, hgResumeStatus);

        Push(repo);

        _transferRequests.Should().Be(1 + RequestsInGracePeriod);
        _progress.ErrorEncountered.Should().BeTrue();
        _progress.Text.Should().Contain("Your changes were not sent.");
        _progress.Text.Should().Contain("can't find the data of this project");
    }

    [Theory]
    [InlineData(400, "UNKNOWNID")]
    [InlineData(404, null)]
    public void Clone_StopsWhenTheRepoStaysMissing(int status, string? hgResumeStatus)
    {
        _answerTransfer = (context, _) => RepoIsMissing(context, status, hgResumeStatus);
        var repo = HgRepository.CreateOrUseExisting(_dir.FullName, _progress);

        // Not a 503: the client would take that as a finished clone of an empty project
        FluentActions.Invoking(() => Transport(repo).Clone()).Should().Throw<UnauthorizedAccessException>();

        _transferRequests.Should().Be(RequestsInGracePeriod);
        _progress.Text.Should().NotContain("not sent");
        _progress.Text.Should().Contain("can't find the data of this project");
    }

    [Theory]
    [InlineData(400, "UNKNOWNID")]
    [InlineData(404, null)]
    public void Push_StillRetriesWhenTheRepoIsMissingBriefly(int status, string? hgResumeStatus)
    {
        // A project reset swaps the repo's folder
        var repo = CreateRepoWithUnsentCommit();
        _answerTransfer = (context, count) => count < 3 ? RepoIsMissing(context, status, hgResumeStatus) : Answer(context, 200, "SUCCESS");

        Push(repo);

        _transferRequests.Should().Be(3);
        _progress.Text.Should().Contain("Finished sending");
    }

    [Fact]
    public async Task Push_StillRetriesWhenTheRepoIsMissingAgainLater()
    {
        _answerTransfer = (context, count) => Answer(context, count == 2 ? 202 : 400, count == 2 ? "RECEIVED" : "UNKNOWNID");
        await Send(HttpMethod.Post, "pushBundleChunk", Password);
        await Send(HttpMethod.Post, "pushBundleChunk", Password);
        _clock.Advance(TimeSpan.FromMinutes(1));

        var response = await Send(HttpMethod.Post, "pushBundleChunk", Password);
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Theory]
    [InlineData($"/{ProjectCode}/pushBundleChunk")]
    [InlineData($"/api/v03/pushBundleChunk?repoId={OtherProjectCode}")]
    public async Task Push_StillRetriesWhenOnlySomethingElseWasMissing(string otherUrl)
    {
        _answerTransfer = (context, _) => Answer(context, 400, "UNKNOWNID");
        await SendTo(otherUrl, HttpMethod.Post, Password);
        _clock.Advance(TimeSpan.FromMinutes(1));

        var response = await Send(HttpMethod.Post, "pushBundleChunk", Password);
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Push_StopsWhenHgResumeAnswersBeforeReadingTheChunk()
    {
        _answerTransfer = (context, _) => AnswerAtOnce(context, 400, "UNKNOWNID");
        await Send(HttpMethod.Get, "pullBundleChunk", Password);
        _clock.Advance(TimeSpan.FromMinutes(1));

        var response = await Send(HttpMethod.Post, "pushBundleChunk", Password, new byte[20_000_000]);
        response.StatusCode.Should().Be(HttpStatusCode.ServiceUnavailable);
    }

    [Theory]
    [InlineData(401)]
    [InlineData(403)]
    public async Task ErrorPagesFromTheServerBehindArePassedOn(int status)
    {
        _answerTransfer = async (context, _) =>
        {
            context.Response.StatusCode = status;
            await context.Response.WriteAsync("error page");
        };
        var response = await Send(HttpMethod.Get, "pullBundleChunk", Password);
        ((int)response.StatusCode).Should().Be(status);
        (await response.Content.ReadAsStringAsync()).Should().Be("error page");
    }

    [Fact]
    public void Push_StillRetriesWhenTheServerFailsBriefly()
    {
        var repo = CreateRepoWithUnsentCommit();
        _answerTransfer = (context, count) => count < 3 ? Answer(context, 502, null) : Answer(context, 200, "SUCCESS");

        Push(repo);

        _transferRequests.Should().Be(3);
        _progress.Text.Should().Contain("Finished sending");
    }

    [Theory]
    [InlineData("getRevisions")]
    [InlineData("pullBundleChunk")]
    [InlineData("isAvailable")]
    public async Task WrongPassword_IsStill401WhereTheClientStops(string method)
    {
        var response = await Send(HttpMethod.Get, method, "wrong");
        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Push_WithoutCredentialsIsStillAskedForThem()
    {
        // Older clients only send credentials once they are asked
        var response = await Send(HttpMethod.Post, "pushBundleChunk", null);
        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        response.Headers.WwwAuthenticate.Should().ContainSingle().Which.Scheme.Should().Be("Basic");
    }

    [Fact]
    public async Task Push_WithWrongPasswordGetsA503WithText()
    {
        var response = await Send(HttpMethod.Post, "pushBundleChunk", "wrong", new byte[20_000_000]);
        response.StatusCode.Should().Be(HttpStatusCode.ServiceUnavailable);
        response.Headers.WwwAuthenticate.Should().BeEmpty();
        // Older clients read a response without a length as empty, and then retry
        // HttpClient fills in a missing ContentLength itself
        response.Headers.TransferEncodingChunked.Should().NotBe(true);
    }

    [Theory]
    [InlineData(400, "RESET")]
    [InlineData(400, "FAIL")]
    [InlineData(202, "RECEIVED")]
    public async Task Push_OtherAnswersPassUnchanged(int status, string hgResumeStatus)
    {
        _answerTransfer = (context, _) => Answer(context, status, hgResumeStatus);
        var response = await Send(HttpMethod.Post, "pushBundleChunk", Password);
        ((int)response.StatusCode).Should().Be(status);
        response.Headers.GetValues("X-HgR-Status").Should().Equal(hgResumeStatus);
    }

    [Theory]
    [InlineData($"/{ProjectCode}/pushBundleChunk")]
    [InlineData($"/hg/{ProjectCode}?cmd=unbundle")]
    [InlineData($"/hg/t/{ProjectCode}?cmd=unbundle")]
    public async Task HgWeb_IsUnchanged(string url)
    {
        _canSync = false;
        var response = await SendTo(url, HttpMethod.Post, Password);
        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);

        _canSync = true;
        _answerTransfer = (context, _) => Answer(context, 404, null);
        response = await SendTo(url, HttpMethod.Post, Password);
        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    private HgRepository CreateRepoWithUnsentCommit()
    {
        var repo = HgRepository.CreateOrUseExisting(_dir.FullName, _progress);
        repo.SetUserNameInIni(User, _progress);
        Commit("sent.txt", 10);
        _commonBase = repo.GetTip().Number.Hash;
        // Random, so that the bundle stays larger than the client's first chunk
        Commit("unsent.txt", 50_000);
        return repo;

        void Commit(string file, int size)
        {
            var path = Path.Combine(_dir.FullName, file);
            File.WriteAllText(path, Convert.ToBase64String(RandomNumberGenerator.GetBytes(size)));
            repo.AddAndCheckinFile(path);
        }
    }

    private void Push(HgRepository repo)
    {
        try
        {
            Transport(repo).Push();
        }
        catch (UserCancelledException)
        {
            // The loop limit
        }
    }

    private HgResumeTransport Transport(HgRepository repo)
    {
        new ServerSettingsModel { Username = User, Password = Password, RememberPassword = false }.SaveUserSettings();
        return new HgResumeTransport(repo, "test", new HgResumeRestApiServer($"{_proxyUrl}/?repoId={ProjectCode}"), _progress);
    }

    private Task<HttpResponseMessage> Send(HttpMethod httpMethod, string method, string? password, byte[]? body = null)
    {
        return SendTo($"/api/v03/{method}?repoId={ProjectCode}&transId=1&offset=0&chunkSize=1&bundleSize=2", httpMethod, password, body);
    }

    private async Task<HttpResponseMessage> SendTo(string url, HttpMethod httpMethod, string? password, byte[]? body = null)
    {
        var request = new HttpRequestMessage(httpMethod, _proxyUrl + url);
        if (httpMethod == HttpMethod.Post) request.Content = new ByteArrayContent(body ?? [1]);
        if (password is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Basic",
                Convert.ToBase64String(Encoding.ASCII.GetBytes($"{User}:{password}")));
        }
        return await _httpClient.SendAsync(request);
    }

    private static Task ReceivedFirstChunk(HttpContext context)
    {
        context.Response.Headers["X-HgR-Sow"] = context.Request.ContentLength.ToString();
        return Answer(context, 202, "RECEIVED");
    }

    private static Task Answer(HttpContext context, int status, string? hgResumeStatus)
    {
        context.Response.StatusCode = status;
        if (hgResumeStatus is not null) context.Response.Headers["X-HgR-Status"] = hgResumeStatus;
        return Task.CompletedTask;
    }

    private Task RepoIsMissing(HttpContext context, int status, string? hgResumeStatus)
    {
        if (_missingRequests++ > 0) _clock.Advance(TimeSpan.FromSeconds(20));
        return Answer(context, status, hgResumeStatus);
    }

    private static async Task AnswerAtOnce(HttpContext context, int status, string? hgResumeStatus)
    {
        await Answer(context, status, hgResumeStatus);
        await context.Response.CompleteAsync();
        await Task.Delay(300);
        await context.Request.Body.CopyToAsync(Stream.Null);
    }

    private static async Task<WebApplication> Start(Action<IServiceCollection> addServices, Action<WebApplication> configure)
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        addServices(builder.Services);
        var app = builder.Build();
        configure(app);
        await app.StartAsync();
        return app;
    }
}
