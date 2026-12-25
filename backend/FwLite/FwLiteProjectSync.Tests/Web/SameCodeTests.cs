using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;

namespace FwLiteProjectSync.Tests.Web;

/// <summary>What the Paratext extension relies on to tell a FieldWorks and an FW Lite project with the same code apart.</summary>
public class SameCodeTests(TwoKindsLocalApiFixture server) : IClassFixture<TwoKindsLocalApiFixture>
{
    private static string Api(string kind) => $"/api/mini-lcm/{kind}/{LocalApiFixture.ProjectCode}";

    [Fact]
    public async Task AreListedAsOneProjectOfBothKinds()
    {
        var projects = await server.Client.GetFromJsonAsync<JsonArray>("/api/localProjects");
        var project = projects!.Should().ContainSingle().Which!;
        project["code"]!.GetValue<string>().Should().Be(LocalApiFixture.ProjectCode);
        project["crdt"]!.GetValue<bool>().Should().BeTrue();
        project["fwdata"]!.GetValue<bool>().Should().BeTrue();
    }

    [Theory]
    [InlineData("FwData", "Harmony")]
    [InlineData("Harmony", "FwData")]
    public async Task AWriteReachesOnlyTheKindInTheUrl(string kind, string otherKind)
    {
        using var created = await server.Client.PostAsJsonAsync($"{Api(kind)}/entry",
            new JsonObject { ["lexemeForm"] = new JsonObject { ["en"] = "new" } });
        created.EnsureSuccessStatusCode();
        var id = (await created.Content.ReadFromJsonAsync<JsonObject>())!["id"]!.GetValue<Guid>();

        using var own = await server.Client.GetAsync($"{Api(kind)}/entry/{id}");
        own.StatusCode.Should().Be(HttpStatusCode.OK);
        using var other = await server.Client.GetAsync($"{Api(otherKind)}/entry/{id}");
        other.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }
}
