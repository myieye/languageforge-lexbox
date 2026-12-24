using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json.Nodes;
using FwDataMiniLcmBridge;
using FwDataMiniLcmBridge.LcmUtils;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace FwLiteProjectSync.Tests.Web;

public class LocalApiSyncTests(LocalApiFixture server) : IClassFixture<LocalApiFixture>, IDisposable
{
    private const string Api = $"/api/mini-lcm/Harmony/{LocalApiFixture.ProjectCode}";

    public void Dispose()
    {
        server.Sync.Throws = null;
        server.Sync.Triggered.Clear();
    }

    private Task<HttpResponseMessage> CreateEntry(string api = Api) => server.Client.PostAsync($"{api}/entry",
        new StringContent("""{"lexemeForm":{"en":"new"}}""", Encoding.UTF8, "application/json"));

    [Fact]
    public async Task EveryWriteTriggersASync()
    {
        using var created = await CreateEntry();
        created.StatusCode.Should().Be(HttpStatusCode.Created);
        server.Sync.Triggered.Should().Equal(LocalApiFixture.ProjectCode);

        var before = (await created.Content.ReadFromJsonAsync<JsonObject>())!;
        var id = before["id"]!.GetValue<Guid>();
        var after = before.DeepClone();
        after["lexemeForm"]!["en"] = "changed";
        using var updated = await server.Client.PutAsJsonAsync($"{Api}/entry/{id}", new JsonObject { ["before"] = before, ["after"] = after });
        updated.StatusCode.Should().Be(HttpStatusCode.OK);
        server.Sync.Triggered.Should().HaveCount(2);

        using var deleted = await server.Client.DeleteAsync($"{Api}/entry/{id}");
        deleted.StatusCode.Should().Be(HttpStatusCode.OK);
        server.Sync.Triggered.Should().HaveCount(3);
    }

    [Fact]
    public async Task ReadingDoesNotTriggerASync()
    {
        (await server.Client.GetStringAsync($"{Api}/entries")).Should().Contain("lexemeForm");
        server.Sync.Triggered.Should().BeEmpty();
    }

    [Fact]
    public async Task ARefusedWriteDoesNotTriggerASync()
    {
        using var otherId = await server.Client.PutAsJsonAsync($"{Api}/entry/{Guid.NewGuid()}",
            new JsonObject { ["before"] = new JsonObject(), ["after"] = new JsonObject() });
        otherId.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        using var noEntry = await server.Client.PostAsync($"{Api}/entry", new StringContent("null", Encoding.UTF8, "application/json"));
        noEntry.StatusCode.Should().Be(HttpStatusCode.BadRequest);

        server.Sync.Triggered.Should().BeEmpty();
    }

    [Fact]
    public async Task AFieldWorksProjectDoesNotSync()
    {
        const string code = "local-api-fwdata";
        var folder = server.Services.GetRequiredService<IOptions<FwDataBridgeConfig>>().Value.ProjectsFolder;
        Directory.CreateDirectory(folder);
        server.Services.GetRequiredService<IProjectLoader>().NewProject(new FwDataProject(code, folder), "en", "en").Dispose();

        using var created = await CreateEntry($"/api/mini-lcm/FwData/{code}");

        created.StatusCode.Should().Be(HttpStatusCode.Created);
        server.Sync.Triggered.Should().BeEmpty();
    }

    [Fact]
    public async Task AWriteSucceedsWhenTheSyncCantStart()
    {
        // The entry is saved by then; an error would make the caller try again and create it twice
        server.Sync.Throws = new InvalidOperationException("not running");
        using var created = await CreateEntry();
        created.StatusCode.Should().Be(HttpStatusCode.Created);
    }
}
