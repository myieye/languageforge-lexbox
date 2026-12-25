using System.Text.Json;
using FwLiteShared.Auth;
using FwLiteShared.Events;
using FwLiteWeb.Routes;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using MiniLcm.Models;

namespace FwLiteProjectSync.Tests.Web;

public class EventRoutesTests : IAsyncLifetime
{
    private static readonly LexboxServer Server = new(new Uri("https://lexbox.example:8443"), "Lexbox Example");
    private WebApplication _app = null!;
    private HttpClient _client = null!;
    private StreamReader _stream = null!;
    private GlobalEventBus Bus => _app.Services.GetRequiredService<GlobalEventBus>();

    public async Task InitializeAsync()
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Services.AddSingleton<GlobalEventBus>();
        builder.Services.AddScoped<JsEventListener>();
        _app = builder.Build();
        _app.MapEventRoutes();
        await _app.StartAsync();
        _client = new HttpClient { BaseAddress = new Uri(_app.Urls.First()) };
        // The answer's headers mean the listener is subscribed
        _stream = new StreamReader(await _client.GetStreamAsync("/api/events"));
    }

    public async Task DisposeAsync()
    {
        _stream.Dispose();
        _client.Dispose();
        await _app.DisposeAsync();
    }

    private async Task<(string Type, JsonElement Data)> NextMessage()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var type = await _stream.ReadLineAsync(timeout.Token);
        var data = await _stream.ReadLineAsync(timeout.Token);
        (await _stream.ReadLineAsync(timeout.Token)).Should().BeEmpty();
        return (type!["event: ".Length..], JsonDocument.Parse(data!["data: ".Length..]).RootElement);
    }

    [Theory]
    [InlineData(AuthenticationChangeCause.Login)]
    [InlineData(AuthenticationChangeCause.Logout)]
    [InlineData(AuthenticationChangeCause.SessionExpired)]
    public async Task SignInChange_SendsOnlyTheServerAndTheCause(AuthenticationChangeCause cause)
    {
        Bus.PublishEvent(new AuthenticationChangedEvent(Server, cause));

        var (type, data) = await NextMessage();

        type.Should().Be("AuthenticationChanged");
        data.EnumerateObject().Select(p => (p.Name, p.Value.GetString())).Should()
            .BeEquivalentTo([("authority", Server.Id), ("cause", cause.ToString())]);
    }

    [Fact]
    public async Task OtherGlobalEventsAreNotSent_AndProjectEventsStillAre()
    {
        var entryId = Guid.NewGuid();
        Bus.PublishEvent(new AppUpdateProgressEvent(50, 1, null!));
        Bus.PublishEvent(new ProjectEvent(new EntriesChangedEvent([entryId], []), new TestProject()));

        var (type, data) = await NextMessage();

        type.Should().Be("EntriesChanged");
        data.GetProperty("project").GetProperty("name").GetString().Should().Be("events-test");
        data.GetProperty("event").GetProperty("changedEntryIds")[0].GetGuid().Should().Be(entryId);
    }

    private record TestProject : IProjectIdentifier
    {
        public string Name => "events-test";
        public ProjectDataFormat DataFormat => ProjectDataFormat.FwData;
    }
}
