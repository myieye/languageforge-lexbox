using System.Security.Claims;
using System.Text.Encodings.Web;
using LexBoxApi.Auth;
using LexBoxApi.Auth.Attributes;
using LexBoxApi.Hub;
using LexCore.Auth;
using LexCore.ServiceInterfaces;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.SignalR;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MiniLcm.Push;
using Moq;

namespace Testing.LexBoxApi.Hub;

/// <summary>Runs the real hub with Lexbox's real policies. Only the login is made up.</summary>
public class CrdtProjectChangeHubTests : IAsyncLifetime
{
    private const string ScopeHeader = "test-scope";
    private readonly Guid _projectId = Guid.NewGuid();
    private readonly Mock<IPermissionService> _permissions = new();
    private WebApplication _app = null!;

    public async Task InitializeAsync()
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Authentication:Jwt:Secret"] = JwtOptions.TestingOptions.Secret,
            ["Authentication:Jwt:Lifetime"] = "00:01:00",
            ["Authentication:Jwt:RefreshLifetime"] = "00:01:00",
            ["Authentication:Jwt:EmailJwtLifetime"] = "00:01:00",
            ["Authentication:Jwt:SendReceiveJwtLifetime"] = "00:01:00",
            ["Authentication:Jwt:SendReceiveRefreshJwtLifetime"] = "00:01:00",
            ["Authentication:Jwt:ClockSkew"] = "00:00:00",
            ["Authentication:Google:ClientId"] = "test",
            ["Authentication:Google:ClientSecret"] = "test",
        });
        AuthKernel.AddLexBoxAuth(builder.Services, builder.Configuration, builder.Environment);
        builder.Services.AddAuthentication().AddScheme<AuthenticationSchemeOptions, ScopeFromHeader>("test", null);
        builder.Services.Configure<AuthenticationOptions>(o =>
            o.DefaultScheme = o.DefaultAuthenticateScheme = o.DefaultChallengeScheme = o.DefaultForbidScheme = "test");
        builder.Services.AddSingleton(_permissions.Object);
        builder.Services.AddHttpContextAccessor();
        builder.Services.AddSignalR();
        _app = builder.Build();
        _app.UseAuthentication();
        _app.UseAuthorization();
        // As in Program.cs
        _app.MapHub<CrdtProjectChangeHub>("/" + IProjectChangeHubServer.Path)
            .RequireAuthorization(new RequireScopeAttribute(LexboxAuthScope.LexboxApi, LexboxAuthScope.SendAndReceive));
        await _app.StartAsync();
    }

    public async Task DisposeAsync() => await _app.DisposeAsync();

    [Theory]
    [InlineData(LexboxAuthScope.SendAndReceive)] // FW Lite's OAuth token
    [InlineData(LexboxAuthScope.LexboxApi)] // FwHeadless
    public async Task AListenerIsToldAboutChanges(LexboxAuthScope scope)
    {
        await using var connection = Connect(scope);
        var updated = new TaskCompletionSource<Guid>();
        connection.On(nameof(IProjectChangeHubClient.OnProjectUpdated), (Guid projectId, Guid? _) => updated.TrySetResult(projectId));
        await connection.StartAsync();

        await connection.InvokeAsync(nameof(IProjectChangeHubServer.ListenForProjectChanges), _projectId);

        await _app.Services.GetRequiredService<IHubContext<CrdtProjectChangeHub, IProjectChangeHubClient>>()
            .Clients.Group(CrdtProjectChangeHub.ProjectGroup(_projectId)).OnProjectUpdated(_projectId, null);
        (await updated.Task.WaitAsync(TimeSpan.FromSeconds(10))).Should().Be(_projectId);
    }

    [Fact]
    public async Task ListeningNeedsPermissionForTheProject()
    {
        _permissions.Setup(p => p.AssertCanDownloadProject(_projectId)).Throws<UnauthorizedAccessException>();
        await using var connection = Connect(LexboxAuthScope.SendAndReceive);
        await connection.StartAsync();

        var listen = () => connection.InvokeAsync(nameof(IProjectChangeHubServer.ListenForProjectChanges), _projectId);

        await listen.Should().ThrowAsync<HubException>();
        _permissions.Verify(p => p.AssertCanDownloadProject(_projectId), Times.Once);
    }

    private HubConnection Connect(LexboxAuthScope scope) => new HubConnectionBuilder()
        .WithUrl($"{_app.Urls.Single()}/{IProjectChangeHubServer.Path}", o => o.Headers[ScopeHeader] = scope.ToString().ToLowerInvariant())
        .Build();

    private class ScopeFromHeader(IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger, UrlEncoder encoder)
        : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
    {
        protected override Task<AuthenticateResult> HandleAuthenticateAsync()
        {
            var identity = new ClaimsIdentity([new Claim(LexAuthConstants.ScopeClaimType, Request.Headers[ScopeHeader].ToString())], Scheme.Name);
            return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(identity), Scheme.Name)));
        }
    }
}
