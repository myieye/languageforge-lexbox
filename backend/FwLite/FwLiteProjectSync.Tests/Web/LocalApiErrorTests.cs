using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json.Nodes;
using LcmCrdt;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using MiniLcm.Models;

namespace FwLiteProjectSync.Tests.Web;

public class LocalApiErrorTests(TwoKindsLocalApiFixture server) : IClassFixture<TwoKindsLocalApiFixture>, IDisposable
{
    private const string NewId = "99999999-0000-4000-8000-000000000001";

    public static TheoryData<string> Kinds => ["FwData", "Harmony"];

    public static TheoryData<string, string, string> BadEntries => ForBothKinds(
        ("""{"lexemeForm":{"qaa":"new"}}""", "no writing system 'qaa'"),
        ("""{"lexemeForm":{"en":"new"},"senses":[{"gloss":{"qaa":"new"}}]}""", "no writing system 'qaa'"),
        ("""{"lexemeForm":{"en":"new"},"note":{"qaa":{"spans":[{"text":"new","ws":"qaa"}]}}}""", "no writing system 'qaa'"),
        ("""{"lexemeForm":{"en":"new"},"note":{"en":{"spans":[{"text":"new","ws":"qaa"}]}}}""", "no writing system 'qaa'"),
        ("""{"lexemeForm":{"en":"new"},"senses":[{"definition":{"en":{"spans":[{"text":"new","ws":"qaa"}]}}}]}""", "no writing system 'qaa'"),
        ("""{"lexemeForm":{"en":"new"},"senses":[{"exampleSentences":[{"sentence":{"qaa":{"spans":[{"text":"new","ws":"qaa"}]}}}]}]}""", "no writing system 'qaa'"),
        ("""{"lexemeForm":{"en":"new"},"senses":[{"exampleSentences":[{"translations":[{"text":{"qaa":{"spans":[{"text":"new","ws":"qaa"}]}}}]}]}]}""", "no writing system 'qaa'"),
        ("""{"lexemeForm":{"en":"new"},"senses":[{"pictures":[{"caption":{"qaa":{"spans":[{"text":"new","ws":"qaa"}]}}}]}]}""", "no writing system 'qaa'"),
        ("""{"lexemeForm":{"default":"new"}}""", "no writing system 'default'"),
        ("""{"lexemeForm":{"not a language":"new"}}""", "Invalid writing system ID 'not a language'"),
        ("""{"lexemeForm":{"":"new"}}""", "Invalid writing system ID ''"),
        ($$$"""{"id":"{{{NewId}}}","lexemeForm":{"en":"new"},"senses":[{"id":"{{{NewId}}}","gloss":{"en":"new"}}]}""", "used more than once"),
        ($$$"""{"lexemeForm":{"en":"new"},"senses":[{"id":"{{{NewId}}}","gloss":{"en":"1"}},{"id":"{{{NewId}}}","gloss":{"en":"2"}}]}""", "used more than once"),
        ($$$"""{"lexemeForm":{"en":"new"},"senses":[{"exampleSentences":[{"translations":[{"id":"{{{NewId}}}"},{"id":"{{{NewId}}}"}]}]}]}""", "used more than once"),
        ($$$"""{"lexemeForm":{"en":"new"},"senses":[{"gloss":{"en":"new"},"partOfSpeechId":"{{{NewId}}}"}]}""", "no part of speech"),
        ($$$"""{"lexemeForm":{"en":"new"},"senses":[{"gloss":{"en":"new"},"partOfSpeech":{"id":"{{{NewId}}}","name":{"en":"new"}} }]}""", "no part of speech"),
        ($$$"""{"lexemeForm":{"en":"new"},"publishIn":[{"id":"{{{NewId}}}","name":{"en":"new"}}]}""", "no publication"),
        ($$$"""{"lexemeForm":{"en":"new"},"complexFormTypes":[{"id":"{{{NewId}}}","name":{"en":"new"}}]}""", "no complex form type"),
        ($$$"""{"lexemeForm":{"en":"new"},"variantOf":[{"variantEntryId":"{{{NewId}}}","mainEntryId":"{{{NewId}}}","types":[{"id":"{{{NewId}}}"}]}]}""", "no variant type"),
        ($$$"""{"lexemeForm":{"en":"new"},"variantOf":[{"variantEntryId":"{{{NewId}}}","mainEntryId":"{{{NewId}}}","comment":{"en":{"spans":[{"text":"new","ws":"qaa"}]} } }]}""", "no writing system 'qaa'"));

    public static TheoryData<string, string, string> BadQueries => ForBothKinds(
        ("sortWritingSystem=qaa", "qaa"),
        ("sortWritingSystem=not%20a%20language", "Invalid writing system ID"),
        ("exemplarValue=a&exemplarWritingSystem=qaa", "qaa"),
        ("gridifyFilter=nope%3D1", "'nope' not found"),
        ("gridifyFilter=((", "expected"),
        ("gridifyFilter=LexemeForm%3D1", "needs a writing system"),
        ("gridifyFilter=Senses%3D", "To filter for empty collections"));

    private static TheoryData<string, string, string> ForBothKinds(params (string input, string message)[] cases)
    {
        var data = new TheoryData<string, string, string>();
        foreach (var kind in new[] { "FwData", "Harmony" })
            foreach (var (input, message) in cases) data.Add(kind, input, message);
        return data;
    }

    public void Dispose() => server.Sync.Triggered.Clear();

    private static string Api(string kind) => $"/api/mini-lcm/{kind}/{LocalApiFixture.ProjectCode}";

    private Task<HttpResponseMessage> Post(string kind, string json) =>
        server.Client.PostAsync($"{Api(kind)}/entry", new StringContent(json, Encoding.UTF8, "application/json"));

    private static async Task ShouldBeProblem(HttpResponseMessage response, HttpStatusCode status, string message)
    {
        var body = await response.Content.ReadAsStringAsync();
        response.StatusCode.Should().Be(status, body);
        response.Content.Headers.ContentType?.MediaType.Should().Be("application/problem+json");
        JsonNode.Parse(body)!["detail"]!.GetValue<string>().Should().Contain(message);
    }

    [Theory]
    [MemberData(nameof(BadEntries))]
    public async Task ABadEntryIsRefusedAndNotSaved(string kind, string entry, string message)
    {
        var before = await server.Client.GetStringAsync($"{Api(kind)}/entries/count");

        using var response = await Post(kind, entry);

        await ShouldBeProblem(response, HttpStatusCode.BadRequest, message);
        (await server.Client.GetStringAsync($"{Api(kind)}/entries/count")).Should().Be(before);
        server.Sync.Triggered.Should().BeEmpty();
    }

    [Theory]
    [MemberData(nameof(Kinds))]
    public async Task TextWithoutItsOwnWritingSystemTakesTheFieldsOne(string kind)
    {
        using var response = await Post(kind, """{"lexemeForm":{"en":"new"},"note":{"en":{"spans":[{"text":"new"},{"text":"er","ws":"default"}]}}}""");
        response.StatusCode.Should().Be(HttpStatusCode.Created);
        (await response.Content.ReadFromJsonAsync<JsonObject>())!["note"]!["en"]!["spans"]!.AsArray()
            .Should().OnlyContain(span => span!["ws"]!.GetValue<string>() == "en");
    }

    /// <summary>The app asks before it merges, and only offers it where it is switched on</summary>
    [Fact]
    public void MergingIsNotPartOfTheApi()
    {
        var routes = server.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>().Select(e => e.RoutePattern.RawText).ToArray();
        routes.Should().Contain(route => route!.EndsWith("/entry/{id:Guid}"));
        routes.Should().NotContain(route => route!.Contains("merge"));
    }

    [Theory]
    [MemberData(nameof(BadQueries))]
    public async Task ABadQueryIsRefused(string kind, string query, string message)
    {
        using var response = await server.Client.GetAsync($"{Api(kind)}/entries?{query}");
        await ShouldBeProblem(response, HttpStatusCode.BadRequest, message);
    }

    [Theory]
    [MemberData(nameof(Kinds))]
    public async Task AnAnalysisWritingSystemCanBeUsedToSort(string kind)
    {
        using var response = await server.Client.GetAsync($"{Api(kind)}/entries?sortWritingSystem=en");
        // The FieldWorks project has "en" for both; FW Lite's example has it only for analysis
        response.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Theory]
    [MemberData(nameof(Kinds))]
    public async Task ChangingOrDeletingAMissingEntryIsNotFound(string kind)
    {
        using var deleted = await server.Client.DeleteAsync($"{Api(kind)}/entry/{NewId}");
        await ShouldBeProblem(deleted, HttpStatusCode.NotFound, NewId);

        JsonObject Entry(string form) => new() { ["id"] = NewId, ["lexemeForm"] = new JsonObject { ["en"] = form } };
        using var updated = await server.Client.PutAsJsonAsync($"{Api(kind)}/entry/{NewId}",
            new JsonObject { ["before"] = Entry("old"), ["after"] = Entry("new") });
        await ShouldBeProblem(updated, HttpStatusCode.NotFound, NewId);

        server.Sync.Triggered.Should().BeEmpty();
    }

    [Theory]
    [MemberData(nameof(Kinds))]
    public async Task AnUpdateCantAddAnUnknownWritingSystem(string kind)
    {
        using var created = await Post(kind, """{"lexemeForm":{"en":"new"}}""");
        created.StatusCode.Should().Be(HttpStatusCode.Created);
        var before = (await created.Content.ReadFromJsonAsync<JsonObject>())!;
        var url = $"{Api(kind)}/entry/{before["id"]}";
        var after = before.DeepClone();
        after["lexemeForm"]!["qaa"] = "new";

        using var refused = await server.Client.PutAsJsonAsync(url, new JsonObject { ["before"] = before.DeepClone(), ["after"] = after });

        await ShouldBeProblem(refused, HttpStatusCode.BadRequest, "no writing system 'qaa'");
        (await server.Client.GetStringAsync(url)).Should().NotContain("qaa");
    }

    [Fact]
    public async Task AnEntryThatAlreadyHasAnUnknownWritingSystemCanBeChanged()
    {
        // Older versions saved these in FW Lite projects
        Guid id;
        await using (var scope = server.Services.CreateAsyncScope())
        {
            var projects = scope.ServiceProvider.GetRequiredService<CrdtProjectsService>();
            var api = await projects.OpenProject(projects.GetProject(LocalApiFixture.ProjectCode)!, scope.ServiceProvider);
            id = (await api.CreateEntry(new Entry { LexemeForm = { ["qaa"] = "old" } })).Id;
        }
        var url = $"{Api("Harmony")}/entry/{id}";
        var before = (await server.Client.GetFromJsonAsync<JsonObject>(url))!;
        var after = before.DeepClone();
        after["lexemeForm"]!["qaa"] = "changed";

        using var updated = await server.Client.PutAsJsonAsync(url, new JsonObject { ["before"] = before, ["after"] = after });

        updated.StatusCode.Should().Be(HttpStatusCode.OK);
        (await server.Client.GetStringAsync(url)).Should().Contain("changed");
    }

    [Theory]
    [InlineData("/api/activity/nope")]
    [InlineData($"/api/history/nope/{NewId}")]
    [InlineData($"/api/fw/nope/link/entry/{NewId}")]
    public async Task AMissingProjectIsNotFound(string url)
    {
        using var response = await server.Client.GetAsync(url);
        await ShouldBeProblem(response, HttpStatusCode.NotFound, "nope");
    }

    [Fact]
    public async Task OtherErrorsStayInternalAndSayNothing()
    {
        using var response = await server.Client.GetAsync("/api/auth/oauth-callback?code=1&state=1");
        response.StatusCode.Should().Be(HttpStatusCode.InternalServerError);
        JsonNode.Parse(await response.Content.ReadAsStringAsync())!["detail"].Should().BeNull();
    }
}
