using System.Text.Json;
using System.Text.Json.Nodes;
using LcmCrdt;
using LcmCrdt.RemoteSync;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MiniLcm;
using MiniLcm.Models;
using MiniLcm.Project;
using SIL.Harmony;
using SIL.Harmony.Config;
using SIL.Harmony.Core;

namespace DoorOpen;

/// <summary>
/// One device. This same file is compiled into the tests, and into a program inside a checkout of 61408af01, which is then a real older app
/// </summary>
public sealed class DeviceApp : IAsyncDisposable
{
    private readonly ServiceProvider _root;
    private readonly AsyncServiceScope _scope;
    private readonly string _db;

    private DeviceApp(string db)
    {
        _db = db;
        var services = new ServiceCollection();
        services.AddLogging(b => b.SetMinimumLevel(LogLevel.Warning));
        services.AddSingleton<IConfiguration>(new ConfigurationBuilder().Build());
        services.AddSingleton<IHostApplicationLifetime, NoLifetime>();
        services.AddSingleton<IServerHttpClientProvider, NoServer>();
        services.AddLcmCrdtClient();
        services.Configure<LcmCrdtConfig>(c => { c.ProjectPath = Path.GetDirectoryName(db)!; c.EnableProjectDataFileCache = false; });
        _root = services.BuildServiceProvider();
        _scope = _root.CreateAsyncScope();
    }

    public IServiceProvider Services => _scope.ServiceProvider;
    public DataModel DataModel => Services.GetRequiredService<DataModel>();
    public CrdtMiniLcmApi Api => (CrdtMiniLcmApi)Services.GetRequiredService<IMiniLcmApi>();
    public Guid ClientId => Services.GetRequiredService<CurrentProjectService>().ProjectData.ClientId;
    private JsonSerializerOptions Sync => Services.GetRequiredService<IOptions<HarmonyConfig>>().Value.MakeLcmCrdtSyncJsonOptions();

    public static async Task<DeviceApp> Open(string db, Guid projectId)
    {
        var app = new DeviceApp(db);
        var project = File.Exists(db)
            ? new CrdtProject("door", db)
            : await app._root.GetRequiredService<CrdtProjectsService>().CreateProject(new("Door", "door", projectId, DbPath: db));
        await app.Services.OpenCrdtProject(project);
        return app;
    }

    public async Task<JsonArray> Send()
    {
        var commits = (await DataModel.GetChanges(new SyncState(new Dictionary<Guid, long>()))).MissingFromClient;
        return (JsonArray)JsonSerializer.SerializeToNode(commits, Sync)!;
    }

    public async Task Receive(JsonArray commits) => await ((ISyncable)DataModel).AddRangeFromSync(commits.Deserialize<Commit[]>(Sync)!);

    /// <summary>All that 61408af01 knows of a project</summary>
    public async Task<string> Read()
    {
        var options = new JsonSerializerOptions { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
        var all = JsonSerializer.SerializeToNode(new
        {
            entries = (await Api.GetEntries().ToArrayAsync()).OrderBy(e => e.Id),
            reversals = (await Api.GetReversalEntries().ToArrayAsync()).OrderBy(e => e.Id),
            fields = (await Api.GetCustomFieldDefinitions().ToArrayAsync()).OrderBy(e => e.Id),
        }, options)!;
        LeaveOutLayer(all);
        return all.ToJsonString(options);
    }

    private static void LeaveOutLayer(JsonNode? node)
    {
        if (node is JsonArray items) foreach (var item in items) LeaveOutLayer(item);
        if (node is not JsonObject o) return;
        foreach (var name in new[] { "Numbers", "Items", "Details" }) o.Remove(name);
        foreach (var member in o) LeaveOutLayer(member.Value);
    }

    /// <summary>Every row of the tables that are stored, as text. Dates of the sync and the like aren't in them</summary>
    public async Task<string> StoredChanges()
    {
        await using var connection = new SqliteConnection($"Data Source={_db};Pooling=False");
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT CommitId || ' ' || \"Index\" || ' ' || EntityId || ' ' || Change || ' ' || AuthoredModelVersion FROM ChangeEntities ORDER BY CommitId, \"Index\"";
        var rows = new List<string>();
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync()) rows.Add(reader.GetString(0));
        return string.Join("\n", rows);
    }

    public Task Regenerate() => DataModel.RegenerateSnapshots();
    /// <summary>What the FieldWorks sync of this version asks before it does anything</summary>
    public async Task<string> Skipped() => (await Api.FindSkippedChange())?.ChangeType ?? "";

    public async Task Edit(string what)
    {
        var a = what.Split(' ');
        Guid G(int i) => Guid.Parse(a[i]);
        async Task<Entry> E(int i) => await Api.GetEntry(G(i)) ?? throw new Exception($"no entry {a[i]}");
        switch (a[0])
        {
            case "note": { var e = await E(1); var after = e.Copy(); after.Note["en"] = new RichString(a[2], "en"); await Api.UpdateEntry(e, after); break; }
            case "delete-word": await Api.DeleteEntry(G(1)); break;
            case "restore-word": await Services.GetRequiredService<EntryRestoreService>().RestoreEntry(G(1)); break;
            case "recreate-word": await Api.CreateEntry(new Entry { Id = G(1), LexemeForm = { ["en"] = a[2] } }); break;
            case "merge": { var (from, into) = (await E(1), await E(2)); await Api.MergeEntries(from, into, into.Copy()); break; }
            case "undo-merge": await Api.UndoMergeEntries(G(1)); break;
            case "add-variant": await Api.CreateVariant(Variant.FromEntries(await E(1), await E(2))); break;
            case "delete-variant": await Api.DeleteVariant((await E(1)).VariantOf.Single(v => v.MainEntryId == G(2))); break;
            case "comment-variant":
            {
                var link = (await E(1)).VariantOf.Single(v => v.MainEntryId == G(2)); var after = link.Copy();
                after.Comment["en"] = new RichString(a[3], "en"); await Api.UpdateVariant(link, after); break;
            }
            case "add-component": await Api.CreateComplexFormComponent(ComplexFormComponent.FromEntries(await E(1), await E(2))); break;
            case "delete-component": await Api.DeleteComplexFormComponent((await E(1)).Components.Single(c => c.ComponentEntryId == G(2))); break;
            case "component-first":
            {
                var components = (await E(1)).Components; var moved = components.Single(c => c.ComponentEntryId == G(2));
                await Api.MoveComplexFormComponent(moved, new(null, components.First())); break;
            }
            case "add-reversal": await Api.CreateReversalEntries([new ReversalEntry { Id = G(1), WritingSystem = a[2], Form = { [a[2]] = a[3] } }]); break;
            case "text": await Api.UpdateSense(G(1), await Sense(G(1), G(2)), await WithText()); break;
            default: throw new ArgumentException(what);
        }

        async Task<Sense> Sense(Guid entry, Guid sense) => (await Api.GetSense(entry, sense))!;
        async Task<Sense> WithText()
        {
            var after = (await Sense(G(1), G(2))).Copy();
            (after.CustomFields ??= new()).Texts[G(3)] = new() { ["en"] = new RichString(a[4], "en") };
            return after;
        }
    }

    public async ValueTask DisposeAsync()
    {
        await _scope.DisposeAsync();
        await _root.DisposeAsync();
        SqliteConnection.ClearAllPools();
    }

    private class NoServer : IServerHttpClientProvider
    {
        public ValueTask<HttpClient> GetHttpClient() => throw new InvalidOperationException("no server");
        public ValueTask<ConnectionStatus> ConnectionStatus(bool forceRefresh = false) => new(MiniLcm.Project.ConnectionStatus.NoServer);
    }

    private class NoLifetime : IHostApplicationLifetime
    {
        public CancellationToken ApplicationStarted => default;
        public CancellationToken ApplicationStopping => default;
        public CancellationToken ApplicationStopped => default;
        public void StopApplication() { }
    }
}
