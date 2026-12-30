using FwLiteShared;
using FwLiteShared.Events;
using LcmCrdt;
using FwLiteWeb.Services;
using Microsoft.OpenApi;
using MiniLcm;
using MiniLcm.Models;

namespace FwLiteWeb.Routes;

public static class TestRoutes
{
    public static IEndpointConventionBuilder MapTest(this WebApplication app)
    {
        var group = app.MapGroup("/api/test/{project}").AddOpenApiOperationTransformer((operation, _, _) =>
        {
            operation.Parameters?.Add(new OpenApiParameter()
            {
                Name = RouteKeys.Project,
                In = ParameterLocation.Path,
                Required = true
            });
            return Task.CompletedTask;
        });
        group.MapGet("/entries",
            (IMiniLcmApi api) =>
            {
                return api.GetEntries();
            });
        group.MapPost("/set-entry-note", async (IMiniLcmApi api, CurrentProjectService projectContext, ProjectEventBus eventBus, Guid entryId, string ws, string note) =>
        {
            var entry = await api.UpdateEntry(entryId, new UpdateObjectInput<Entry>().Set(e => e.Note[ws], new RichString(note)));
            eventBus.PublishEntryChanged(projectContext.Project, entry.Id);
        });
        group.MapPost("/add-new-entry",
            async (IMiniLcmApi api, CurrentProjectService projectContext, ProjectEventBus eventBus, Entry entry) =>
            {
                var createdEntry = await api.CreateEntry(entry, CreateEntryOptions.WithMainPublication);
                eventBus.PublishEntryChanged(projectContext.Project, createdEntry.Id);
            });
        // Lab only: a sync without a server, and what the screens are told after it
        group.MapPost("/lab-exchange", async (IServiceProvider services, IServiceScopeFactory scopes, FwLiteShared.Sync.SyncResultsProcessor processor, string db) =>
        {
            await using var scope = scopes.CreateAsyncScope();
            await scope.ServiceProvider.OpenCrdtProject(new CrdtProject("srv", db));
            var r = await processor.SyncWith(scope.ServiceProvider.GetRequiredService<SIL.Harmony.DataModel>());
            await processor.ApplyCommentReadStatus(r);
            await processor.SendNotifications(r);
            return new { got = r.MissingFromLocal.Length, sent = r.MissingFromRemote.Length };
        });
        group.MapPost("/lab-comments", async (IMiniLcmApi api, Guid id) =>
        {
            var entry = (await api.GetEntry(id))!;
            var texts = new List<string>();
            foreach (var (type, subject) in entry.Senses.Select(s => (SubjectType.Sense, s.Id)).Prepend((SubjectType.Entry, id)))
                await foreach (var thread in api.GetCommentThreads(type, subject, true)) texts.Add($"{type}: {string.Join(" / ", thread.Comments?.Select(c => c.Text) ?? [])}");
            return texts;
        });
        return group;
    }
}
