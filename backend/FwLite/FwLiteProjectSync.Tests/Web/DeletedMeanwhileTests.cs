using System.Net;
using System.Net.Http.Json;
using System.Reflection;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using MiniLcm;
using MiniLcm.Models;
using MiniLcm.Project;
using MiniLcmWeb;

namespace FwLiteProjectSync.Tests.Web;

/// <summary>Somebody else deletes the word after the route has found it, and before the edit begins.</summary>
public class DeletedMeanwhileTests(TwoKindsLocalApiFixture server) : IClassFixture<TwoKindsLocalApiFixture>
{
    public class DeletesFirst : DispatchProxy
    {
        public IMiniLcmApi Api { get; set; } = null!;
        public Guid Id { get; set; }

        protected override object? Invoke(MethodInfo? method, object?[]? args)
        {
            if (method!.Name is nameof(IMiniLcmApi.UpdateEntry) or nameof(IMiniLcmApi.DeleteEntry))
            {
                Api.DeleteEntry(Id).GetAwaiter().GetResult();
                // liblcm refuses to delete a word that is deleted while the edit waits
                if (method.Name == nameof(IMiniLcmApi.DeleteEntry)) return Task.FromException(new InvalidOperationException("Object has been deleted"));
            }
            return method.Invoke(Api, args);
        }
    }

    [Theory]
    [InlineData(ProjectDataFormat.FwData, "PUT")]
    [InlineData(ProjectDataFormat.FwData, "DELETE")]
    [InlineData(ProjectDataFormat.Harmony, "PUT")]
    [InlineData(ProjectDataFormat.Harmony, "DELETE")]
    public async Task IsNotFound(ProjectDataFormat kind, string method)
    {
        await using var scope = server.Services.CreateAsyncScope();
        var projects = scope.ServiceProvider.GetServices<IProjectProvider>().Single(p => p.DataFormat == kind);
        using var real = await projects.OpenProject(projects.GetProject(LocalApiFixture.ProjectCode)!, scope.ServiceProvider);
        var entry = await real.CreateEntry(new Entry { LexemeForm = { ["en"] = "word" } });
        var api = DispatchProxy.Create<IMiniLcmApi, DeletesFirst>();
        ((DeletesFirst)(object)api).Api = real;
        ((DeletesFirst)(object)api).Id = entry.Id;

        var builder = WebApplication.CreateSlimBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Services.AddMiniLcmRouteServices();
        builder.Services.AddMiniLcmProblemDetails();
        builder.Services.AddExceptionHandler(options => options.StatusCodeSelector =
            exception => MiniLcmApiErrors.StatusCodeFor(exception) ?? StatusCodes.Status500InternalServerError);
        await using var app = builder.Build();
        app.UseExceptionHandler();
        app.MapMiniLcmRoutes("/api", _ => ValueTask.FromResult(MiniLcmApiResolution.Resolved(api)));
        await app.StartAsync();
        using var client = new HttpClient { BaseAddress = new Uri(app.Urls.First()) };

        var before = (await client.GetFromJsonAsync<JsonObject>($"/api/entry/{entry.Id}"))!;
        var after = before.DeepClone();
        after["lexemeForm"]!["en"] = "too late";
        using var response = method == "PUT"
            ? await client.PutAsJsonAsync($"/api/entry/{entry.Id}", new JsonObject { ["before"] = before, ["after"] = after })
            : await client.DeleteAsync($"/api/entry/{entry.Id}");

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await response.Content.ReadAsStringAsync()).Should().Contain(entry.Id.ToString());
    }
}
