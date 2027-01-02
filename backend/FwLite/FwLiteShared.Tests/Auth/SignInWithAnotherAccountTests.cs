using FwLiteShared.Auth;
using FwLiteShared.Events;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.Identity.Client;
using Moq;

namespace FwLiteShared.Tests.Auth;

public class SignInWithAnotherAccountTests
{
    private static readonly LexboxServer Server = new(new Uri("https://example.test/"), "Test");
    private readonly List<IAccount> _accounts = [Account("old")];
    private readonly List<string> _accountsWhenAnnounced = [];
    private readonly TestOAuthService _oAuthService;
    private readonly OAuthClient _client;

    public SignInWithAnotherAccountTests()
    {
        var app = new Mock<IPublicClientApplication>(MockBehavior.Strict);
        app.Setup(a => a.GetAccountsAsync()).ReturnsAsync(() => [.. _accounts]);
        app.Setup(a => a.RemoveAsync(It.IsAny<IAccount>())).Returns<IAccount>(a => { _accounts.Remove(a); return Task.CompletedTask; });
        var eventBus = new GlobalEventBus(NullLogger<GlobalEventBus>.Instance);
        _oAuthService = new TestOAuthService(eventBus);
        _client = new OAuthClient(app.Object, Server, NullLogger<OAuthClient>.Instance, eventBus, oAuthService: _oAuthService);
        eventBus.OnAuthenticationChanged.Subscribe(_ => _accountsWhenAnnounced.Add(string.Join(", ", _accounts.Select(a => a.Username))));
    }

    private static IAccount Account(string name) =>
        Mock.Of<IAccount>(a => a.Username == name && a.HomeAccountId == new AccountId(name + ".tid", name, "tid"));

    [Fact]
    public async Task TheNewAccountReplacesTheOldOne()
    {
        _oAuthService.LogIn = () =>
        {
            var account = Account("new");
            _accounts.Add(account);
            return new AuthenticationResult("token", false, "new", DateTimeOffset.UtcNow.AddHours(1), DateTimeOffset.UtcNow.AddHours(1),
                "tid", account, "id-token", [], Guid.NewGuid());
        };

        await _client.SignInWithAnotherAccount();

        _oAuthService.AskedPrompt.Should().Be(Prompt.ForceLogin);
        _accounts.Should().ContainSingle().Which.Username.Should().Be("new");
        (await _client.GetCurrentName()).Should().Be("new");
        _accountsWhenAnnounced.Should().Equal("new");
    }

    [Fact]
    public async Task CancellingKeepsTheOldAccount()
    {
        _oAuthService.LogIn = () => throw new MsalClientException(MsalError.AuthenticationCanceledError, "cancelled");

        await _client.Invoking(c => c.SignInWithAnotherAccount()).Should().ThrowAsync<MsalClientException>();

        _accounts.Should().ContainSingle().Which.Username.Should().Be("old");
        _accountsWhenAnnounced.Should().BeEmpty();
    }

    private class TestOAuthService(GlobalEventBus eventBus) : OAuthService(NullLogger<OAuthService>.Instance,
        Options.Create(new AuthConfig { LexboxServers = [Server], ClientId = "test", SystemWebViewLogin = true }), eventBus)
    {
        public Func<AuthenticationResult> LogIn = null!;
        public Prompt? AskedPrompt;

        internal override async Task<AuthenticationResult> HandleSystemWebViewLogin(IPublicClientApplication application,
            LexboxServer lexboxServer, CancellationToken cancellation, Prompt? prompt = null)
        {
            await Task.Yield();
            AskedPrompt = prompt;
            return LogIn();
        }
    }
}
