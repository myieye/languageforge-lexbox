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
        // Lab only: a sync over HTTP with a stand-in for the server
        group.MapPost("/lab-http", async (IServiceProvider services, FwLiteShared.Sync.SyncResultsProcessor processor, CurrentProjectService current, LcmCrdt.RemoteSync.CrdtHttpSyncService http, FwLiteShared.Sync.SyncService sync, LcmCrdt.Data.SyncRepository syncRepository, string url) =>
        {
            if (File.Exists(Environment.GetEnvironmentVariable("LAB_OFFLINE_FILE"))) return Results.Ok("offline");
            await sync.UploadPendingMedia();
            using var client = new HttpClient { BaseAddress = new Uri(url) };
            var project = await current.GetProjectData();
            await current.UpdateLastUser("User " + Environment.GetEnvironmentVariable("LAB_USER"), Environment.GetEnvironmentVariable("LAB_USER"));
            var remote = await http.CreateProjectSyncable(project, client);
            // The same steps as SyncService.ExecuteSync
            var syncDate = DateTimeOffset.UtcNow;
            var unsynced = await syncRepository.GetUnsyncedCommits();
            var r = await processor.SyncWith(remote);
            r = await processor.RestoreLateParts(remote, r, [.. r.MissingFromLocal, .. r.MissingFromRemote]);
            r = await processor.TakeLateEditsAlong(remote, r, isLexbox: true);
            await syncRepository.UpdateSyncDate(syncDate, [.. unsynced.Select(c => c.Id), .. r.MissingFromLocal.Select(c => c.Id), .. r.MissingFromRemote.Select(c => c.Id)]);
            services.GetRequiredService<FwLiteShared.Events.ProjectEventBus>().PublishEvent(current.Project, new FwLiteShared.Events.SyncEvent(LexCore.Sync.SyncStatus.Success));
            await processor.ApplyCommentReadStatus(r);
            await processor.SendNotifications(r);
            return Results.Ok(new { got = r.MissingFromLocal.Length, sent = r.MissingFromRemote.Length, r.IsSynced });
        });
        return group;
    }
}

/// Lab only: files go to a stand-in for the server; a file on the disk switches the network off
public class LabServerClient(string url) : MiniLcm.Project.IServerHttpClientProvider
{
    private static bool Offline => File.Exists(Environment.GetEnvironmentVariable("LAB_OFFLINE_FILE"));
    public ValueTask<HttpClient> GetHttpClient() => new(new HttpClient { BaseAddress = new Uri(Offline ? "http://127.0.0.1:9" : url) });
    public ValueTask<MiniLcm.Project.ConnectionStatus> ConnectionStatus(bool forceRefresh = false) => new(Offline ? MiniLcm.Project.ConnectionStatus.Offline : MiniLcm.Project.ConnectionStatus.Online);
}
