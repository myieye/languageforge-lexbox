using System.Net;
using System.Net.Http.Json;
using System.Runtime.CompilerServices;
using LexBoxApi;
using LexBoxApi.Auth;
using LexBoxApi.Config;
using LexBoxApi.Controllers;
using LexBoxApi.Services.ProjectLinks;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Testing.LexBoxApi.Services;

/// <summary>
/// The addresses of project links as a web server answers them. Without a login, because that is checked before this.
/// </summary>
public class ProjectLinkApiTests
{
    private static async Task<WebApplication> StartServer(bool enabled, params string[] fingerprints)
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.WebHost.UseKestrel().UseUrls("http://127.0.0.1:0");
        builder.Services.AddControllers()
            .ConfigureApplicationPartManager(m =>
            {
                m.FeatureProviders.Clear();
                m.FeatureProviders.Add(new OnlyProjectLinks());
            });
        var options = Options.Create(new ProjectLinksConfig { Enabled = enabled, AndroidCertFingerprints = fingerprints });
        builder.Services.AddSingleton(options);
        builder.Services.AddHttpContextAccessor();
        builder.Services.AddScoped<LoggedInContext>();
        // no database: nothing here may get that far
        builder.Services.AddScoped(_ => new ProjectLinkService(null!, new ProjectLinkKeys(Options.Create(JwtOptions.TestingOptions)), new ProjectLinkLimits(), options));
        builder.Services.AddScoped(_ => (LexAuthService)RuntimeHelpers.GetUninitializedObject(typeof(LexAuthService)));
        var app = builder.Build();
        app.MapControllers();
        app.MapAndroidAppLinks();
        await app.StartAsync();
        return app;
    }

    private class OnlyProjectLinks : ControllerFeatureProvider, Microsoft.AspNetCore.Mvc.ApplicationParts.IApplicationFeatureProvider<ControllerFeature>
    {
        void Microsoft.AspNetCore.Mvc.ApplicationParts.IApplicationFeatureProvider<ControllerFeature>.PopulateFeature(
            IEnumerable<Microsoft.AspNetCore.Mvc.ApplicationParts.ApplicationPart> parts, ControllerFeature feature)
            => feature.Controllers.Add(System.Reflection.IntrospectionExtensions.GetTypeInfo(typeof(ProjectLinkController)));
    }

    [Theory]
    [InlineData("POST", "open", """{"key":"x"}""")]
    [InlineData("POST", "open", "{}")]
    [InlineData("POST", "open", "not json")]
    [InlineData("GET", "opened", null)]
    [InlineData("GET", "enabled", null)]
    [InlineData("POST", "join", """{"key":"x"}""")]
    [InlineData("POST", "opened/0ebc5976-058d-4447-aaa7-297f8569f968/join", null)]
    [InlineData("GET", "project/0ebc5976-058d-4447-aaa7-297f8569f968", null)]
    [InlineData("POST", "project/0ebc5976-058d-4447-aaa7-297f8569f968", """{"days":3}""")]
    [InlineData("GET", "project/0ebc5976-058d-4447-aaa7-297f8569f968/waiting", null)]
    [InlineData("POST", "project/0ebc5976-058d-4447-aaa7-297f8569f968/0ebc5976-058d-4447-aaa7-297f8569f968/waiting/0ebc5976-058d-4447-aaa7-297f8569f968/approve", null)]
    [InlineData("POST", "project/0ebc5976-058d-4447-aaa7-297f8569f968/0ebc5976-058d-4447-aaa7-297f8569f968/waiting/0ebc5976-058d-4447-aaa7-297f8569f968/decline", null)]
    [InlineData("PUT", "project/0ebc5976-058d-4447-aaa7-297f8569f968/on", "{}")]
    public async Task EveryAddressIsNotFoundWhenSwitchedOff(string method, string address, string? body)
    {
        await using var server = await StartServer(enabled: false);
        using var http = new HttpClient();
        using var request = new HttpRequestMessage(new HttpMethod(method), $"{server.Urls.Single()}/api/project-link/{address}");
        if (body is not null) request.Content = new StringContent(body, null, "application/json");

        (await http.SendAsync(request)).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task AnswersAreNotCachedWhenSwitchedOn()
    {
        await using var server = await StartServer(enabled: true);
        using var http = new HttpClient();

        var response = await http.PostAsJsonAsync($"{server.Urls.Single()}/api/project-link/open", new { key = "x" });

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        response.Headers.CacheControl!.NoStore.Should().BeTrue();
        (await http.PostAsJsonAsync($"{server.Urls.Single()}/api/project-link/open", new { }))
            .StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task ThePagesCanTellThatLinksAreSwitchedOn()
    {
        await using var server = await StartServer(enabled: true);
        using var http = new HttpClient();
        (await http.GetAsync($"{server.Urls.Single()}/api/project-link/enabled")).StatusCode.Should().Be(HttpStatusCode.NoContent);
    }

    [Theory]
    [InlineData(false, "AB:CD")]
    [InlineData(true)]
    public async Task AndroidFindsNoAppWhenLinksOrFingerprintsAreMissing(bool enabled, params string[] fingerprints)
    {
        await using var server = await StartServer(enabled, fingerprints);
        using var http = new HttpClient();
        (await http.GetAsync($"{server.Urls.Single()}/.well-known/assetlinks.json")).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task AndroidFindsTheApp()
    {
        await using var server = await StartServer(enabled: true, "AB:CD", "12:34");
        using var http = new HttpClient();

        var response = await http.GetAsync($"{server.Urls.Single()}/.well-known/assetlinks.json");

        response.Content.Headers.ContentType!.MediaType.Should().Be("application/json");
        (await response.Content.ReadAsStringAsync()).Should().Be(
            """[{"relation":["delegate_permission/common.handle_all_urls"],"target":{"namespace":"android_app","package_name":"org.sil.FwLiteMaui","sha256_cert_fingerprints":["AB:CD","12:34"]}}]""");
    }
}
