using System.Net;
using System.Net.WebSockets;
using System.Text;
using FwLiteWeb;

namespace FwLiteProjectSync.Tests.Web;

public class LocalApiOriginTests(LocalApiFixture server) : IClassFixture<LocalApiFixture>
{
    private const string OtherSite = "https://website.example";
    private const string ProjectUrl = $"/api/crdt/{LocalApiFixture.ProjectCode}";

    private async Task<HttpStatusCode> Send(HttpMethod method, string path, params (string name, string value)[] headers)
    {
        using var request = new HttpRequestMessage(method, path);
        foreach (var (name, value) in headers) request.Headers.TryAddWithoutValidation(name, value).Should().BeTrue();
        using var response = await server.Client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead);
        return response.StatusCode;
    }

    [Theory]
    [InlineData(OtherSite)]
    [InlineData("null")] // a sandboxed frame or a local file
    [InlineData("http://127.0.0.1:1")] // another server on this machine
    public async Task OtherSitesCantReadProjects(string origin)
    {
        (await Send(HttpMethod.Get, "/api/localProjects", ("Origin", origin))).Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task OtherSitesCantDeleteAProject()
    {
        (await Send(HttpMethod.Delete, ProjectUrl, ("Origin", OtherSite))).Should().Be(HttpStatusCode.Forbidden);

        (await server.Client.GetStringAsync("/api/localProjects")).Should().Contain(LocalApiFixture.ProjectCode);
    }

    [Fact]
    public async Task OtherSitesCantPostAForm()
    {
        // Browsers send forms without asking first (no preflight), so the server has to refuse before it does the work.
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/project/create-demo?name=from-a-form");
        request.Headers.Add("Origin", OtherSite);
        request.Content = new FormUrlEncodedContent([]);
        (await server.Client.SendAsync(request)).StatusCode.Should().Be(HttpStatusCode.Forbidden);

        (await server.Client.GetStringAsync("/api/localProjects")).Should().NotContain("from-a-form");
    }

    [Theory]
    [InlineData("cross-site", "no-cors")] // <img>, <script>
    [InlineData("same-site", "no-cors")] // the same from another port on localhost
    [InlineData("cross-site", "navigate")] // a link, frame or window
    public async Task OtherSitesCantCallGetRoutesThatDoSomething(string site, string mode)
    {
        // Browsers leave out Origin here
        (await Send(HttpMethod.Get, "/api/auth/logout/lexbox.org", ("Sec-Fetch-Site", site), ("Sec-Fetch-Mode", mode)))
            .Should().Be(HttpStatusCode.Forbidden);
    }

    [Theory]
    [InlineData("/API/Auth/Logout/lexbox.org")]
    [InlineData("/%61pi/auth/logout/lexbox.org")]
    [InlineData("//api/auth/logout/lexbox.org")]
    [InlineData("/x/../api/auth/logout/lexbox.org")]
    [InlineData("/api/auth/oauth-callback/../logout/lexbox.org")]
    public async Task AnotherSpellingOfThePathDoesNotOpenTheApi(string path)
    {
        var url = new Uri(server.Url.GetLeftPart(UriPartial.Authority) + path, new UriCreationOptions { DangerousDisablePathAndQueryCanonicalization = true });
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.Add("Sec-Fetch-Site", "cross-site");
        request.Headers.Add("Sec-Fetch-Mode", "navigate");
        using var response = await server.Client.SendAsync(request);
        response.StatusCode.Should().BeOneOf(HttpStatusCode.Forbidden, HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task OtherSitesGetNoCorsPreflightApproval()
    {
        (await Send(HttpMethod.Options, ProjectUrl, ("Origin", OtherSite), ("Access-Control-Request-Method", "DELETE")))
            .Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task OtherSitesCantOpenTheUiConnection()
    {
        var connect = () => Connect(OtherSite);
        (await connect.Should().ThrowAsync<WebSocketException>()).Which.Message.Should().Contain("403");

        using var own = await Connect(server.Url.GetLeftPart(UriPartial.Authority));
        own.State.Should().Be(WebSocketState.Open);
    }

    private async Task<ClientWebSocket> Connect(string origin)
    {
        var socket = new ClientWebSocket();
        socket.Options.SetRequestHeader("Origin", origin);
        await socket.ConnectAsync(new UriBuilder(server.Url) { Scheme = "ws", Path = "/_blazor" }.Uri, default);
        return socket;
    }

    [Theory]
    [InlineData("website.example")]
    [InlineData("localhost.website.example")]
    public async Task RefusesAWebsiteNameThatPointsToThisMachine(string host)
    {
        // DNS rebinding: to the browser the page and this server are one site, so only the name gives it away
        (await Send(HttpMethod.Delete, ProjectUrl, ("Host", $"{host}:{server.Url.Port}"),
            ("Origin", $"http://{host}:{server.Url.Port}"), ("Sec-Fetch-Site", "same-origin"))).Should().Be(HttpStatusCode.BadRequest);
        (await Send(HttpMethod.Get, "/api/localProjects", ("Host", host))).Should().Be(HttpStatusCode.BadRequest);
    }

    [Theory]
    [InlineData("localhost")]
    [InlineData("127.0.0.1")]
    [InlineData("[::1]")]
    public async Task ItsOwnPagesCanCallIt(string host)
    {
        var address = $"{host}:{server.Url.Port}";
        (await Send(HttpMethod.Get, "/api/localProjects", ("Host", address), ("Sec-Fetch-Site", "same-origin"), ("Sec-Fetch-Mode", "cors")))
            .Should().Be(HttpStatusCode.OK);
        (await Send(HttpMethod.Post, "/_blazor/negotiate?negotiateVersion=1", ("Host", address), ("Origin", $"http://{address}")))
            .Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task ProgramsCanCallIt()
    {
        // What Node's fetch sends for the Paratext extension: no Origin and no Sec-Fetch-Site
        (await Send(HttpMethod.Get, "/api/localProjects", ("Sec-Fetch-Mode", "cors"))).Should().Be(HttpStatusCode.OK);
        (await Send(HttpMethod.Get, "/api/events", ("Sec-Fetch-Mode", "cors"))).Should().Be(HttpStatusCode.OK);
        using var response = await server.Client.PostAsync($"/api/mini-lcm/Harmony/{LocalApiFixture.ProjectCode}/entry",
            new StringContent("""{"lexemeForm":{"en":"from a program"}}""", Encoding.UTF8, "application/json"));
        response.StatusCode.Should().Be(HttpStatusCode.Created);
    }

    [Theory]
    [InlineData("cross-site")] // Paratext shows the app in a frame
    [InlineData("none")] // typed in the address bar
    public async Task TheAppCanBeOpenedFromElsewhere(string site)
    {
        (await Send(HttpMethod.Get, "/", ("Sec-Fetch-Site", site), ("Sec-Fetch-Mode", "navigate"))).Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task LexboxCanReturnToTheAppAfterSignIn()
    {
        // It fails on the made-up state, but it is let through
        (await Send(HttpMethod.Get, "/api/auth/oauth-callback?code=1&state=1", ("Sec-Fetch-Site", "cross-site"), ("Sec-Fetch-Mode", "navigate")))
            .Should().Be(HttpStatusCode.InternalServerError);
    }
}

public class LocalApiAnySiteTests(AnySiteLocalApiFixture server) : IClassFixture<AnySiteLocalApiFixture>
{
    [Fact]
    public async Task CorsAllowAnyLetsOtherSitesIn()
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/localProjects");
        request.Headers.Add("Origin", "https://website.example");
        using var response = await server.Client.SendAsync(request);
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        response.Headers.GetValues("Access-Control-Allow-Origin").Should().Equal("*");
    }
}

public class ListenOnEveryAddressTests(ListenOnEveryAddressFixture server) : IClassFixture<ListenOnEveryAddressFixture>
{
    [Fact]
    public async Task TheUrlOpenedInTheBrowserIsAccepted()
    {
        using var client = new HttpClient();
        using var response = await client.GetAsync(LocalAppLauncher.ToBrowserUrl(server.Url.OriginalString));
        response.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Theory]
    [InlineData("http://[::]:49279", "http://localhost:49279")]
    [InlineData("http://0.0.0.0:49279", "http://localhost:49279")]
    [InlineData("http://127.0.0.1:49279", "http://127.0.0.1:49279")]
    public void OpensLocalhostForEveryAddress(string serverUrl, string browserUrl)
    {
        LocalAppLauncher.ToBrowserUrl(serverUrl).Should().Be(browserUrl);
    }
}
