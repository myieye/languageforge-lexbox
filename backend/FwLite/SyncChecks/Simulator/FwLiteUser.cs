using System.Net;
using LcmCrdt;
using LcmCrdt.Data;
using LcmCrdt.MediaServer;
using LcmCrdt.RemoteSync;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using MiniLcm;
using MiniLcm.Media;
using MiniLcm.Models;
using MiniLcm.Project;
using MiniLcm.SyncHelpers;
using SIL.Harmony;
using SyncChecks.Checks;

namespace SyncChecks.Simulator;

/// <summary>
/// Someone who edits in FwLite on their own device. Nothing syncs until a test asks for it, so they are offline the rest of the time.
/// </summary>
public sealed class FwLiteUser : IAsyncDisposable
{
    private readonly LexboxHub _lexbox;
    private readonly HttpClient _client;
    private readonly ServiceProvider _services;
    private AsyncServiceScope _app;
    private CrdtProject _project = null!;

    private FwLiteUser(string folder, LexboxHub lexbox, DeviceClock clock)
    {
        _lexbox = lexbox;
        _client = new HttpClient { BaseAddress = lexbox.Url };
        _services = new ServiceCollection()
            .AddSingleton<IConfiguration>(new ConfigurationBuilder().Build())
            .AddLcmCrdtClient()
            .AddSingleton<TimeProvider>(clock)
            .AddSingleton<IServerHttpClientProvider>(new MediaServer(this))
            .AddSingleton<ErrorRecorder>()
            .AddSingleton<ILoggerProvider>(s => s.GetRequiredService<ErrorRecorder>())
            .Configure<LcmCrdtConfig>(config => config.ProjectPath = folder)
            .BuildServiceProvider();
        _app = _services.CreateAsyncScope();
    }

    public CrdtMiniLcmApi Api { get; private set; } = null!;

    /// <summary>What happens right after the next sync, before the app notes that everything is sent. Runs once.</summary>
    public Func<Task>? BeforeNoting { get; set; }

    /// <summary>How many edits the app says are waiting to be sent.</summary>
    public async Task<int> CountPendingCommits() =>
        await _app.ServiceProvider.GetRequiredService<SyncRepository>().CountPendingCommits() ?? throw new InvalidOperationException("Couldn't count the pending commits");

    /// <summary>Downloads the project to a new device.</summary>
    public static async Task<FwLiteUser> Download(string folder, LexboxHub lexbox, DeviceClock clock, string userName)
    {
        Directory.CreateDirectory(folder);
        var user = new FwLiteUser(folder, lexbox, clock);
        user._project = await user._app.ServiceProvider.GetRequiredService<CrdtProjectsService>().CreateProject(new(
            SimulatedProject.Code, SimulatedProject.Code, SimulatedProject.Id, lexbox.Url,
            AfterCreate: (services, _) => user.Sync(services)));
        await user.OpenProject();
        await user._app.ServiceProvider.GetRequiredService<CurrentProjectService>().UpdateLastUser(userName, userName);
        return user;
    }

    /// <summary>Opens a copy of a project that was downloaded before, as if it had been downloaded to this device. That takes a fraction of the time.</summary>
    public static async Task<FwLiteUser> OpenCopy(string database, string folder, LexboxHub lexbox, DeviceClock clock, string userName)
    {
        Directory.CreateDirectory(folder);
        var copy = Path.Combine(folder, Path.GetFileName(database));
        File.Copy(database, copy);
        await using (var connection = new SqliteConnection($"Data Source={copy};Pooling=False"))
        {
            await connection.OpenAsync();
            await using var command = connection.CreateCommand();
            command.CommandText = "UPDATE ProjectData SET ClientId = $client, LastUserName = $user, LastUserId = $user";
            command.Parameters.AddWithValue("$client", Guid.NewGuid());
            command.Parameters.AddWithValue("$user", userName);
            await command.ExecuteNonQueryAsync();
        }
        var user = new FwLiteUser(folder, lexbox, clock);
        user._project = user._app.ServiceProvider.GetRequiredService<CrdtProjectsService>().GetProject(SimulatedProject.Code)!;
        await user.OpenProject();
        return user;
    }

    /// <summary>Makes a project that has never been in FLEx, and uploads it.</summary>
    public static async Task<FwLiteUser> CreateProject(string folder, LexboxHub lexbox, DeviceClock clock, Func<IMiniLcmApi, Task> addContents)
    {
        Directory.CreateDirectory(folder);
        var user = new FwLiteUser(folder, lexbox, clock);
        user._project = await user._app.ServiceProvider.GetRequiredService<CrdtProjectsService>().CreateProject(new(
            SimulatedProject.Code, SimulatedProject.Code, SimulatedProject.Id, lexbox.Url,
            AfterCreate: (services, _) => addContents(services.GetRequiredService<IMiniLcmApi>())));
        await user.OpenProject();
        await user.Sync();
        return user;
    }

    public string Database => _project.DbPath;

    private async Task OpenProject() => Api = (CrdtMiniLcmApi)await _app.ServiceProvider.OpenCrdtProject(_project);

    /// <summary>Closes the app and opens it again, so that only what was stored is left.</summary>
    public async Task Restart()
    {
        await _app.DisposeAsync();
        SqliteConnection.ClearAllPools();
        _app = _services.CreateAsyncScope();
        await OpenProject();
    }

    public Task Sync() => Sync(_app.ServiceProvider);

    private bool _isUploading;

    /// <summary>Uploads the recordings and pictures that wait for it. The app does that in each sync, before it notes what is sent.</summary>
    public async Task UploadFiles()
    {
        _isUploading = true;
        try
        {
            await _app.ServiceProvider.GetRequiredService<LcmMediaService>().UploadPendingResources();
        }
        finally
        {
            _isUploading = false;
        }
        // The commits that say so
        await Sync();
    }

    /// <summary>What the app would show or play: its own file if it has one, otherwise the one it could download. It doesn't keep that, which takes most of the time.</summary>
    public async Task<ReadFileResponse> OpenFile(MediaUri uri)
    {
        var response = await Api.GetFileStream(uri, downloadIfMissing: false);
        if (response.Stream is not null) return response;
        // As the app, which doesn't try to download what it doesn't know, or knows to be missing
        if (uri == MediaUri.NotFound || await _app.ServiceProvider.GetRequiredService<LcmMediaService>().ResourceForLocalSync(uri.FileId) is not { Remote: true }) return new(ReadFileResult.NotFound);
        var answer = await _client.GetAsync($"api/media/{uri.FileId}");
        return answer.StatusCode == HttpStatusCode.NotFound ? new(ReadFileResult.NotFound) : new(await answer.EnsureSuccessStatusCode().Content.ReadAsStreamAsync(), uri.FileId.ToString());
    }

    /// <summary>Syncs the way BackgroundSyncService does, while the project stays open: with services of its own.</summary>
    public async Task SyncInBackground()
    {
        await using var scope = _services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<CurrentProjectService>().SetupProjectContext(_project);
        await Sync(scope.ServiceProvider);
    }

    // The steps of FwLiteShared's SyncService.ExecuteSync, which can't be used because it needs a login
    private async Task Sync(IServiceProvider services)
    {
        var project = await services.GetRequiredService<CurrentProjectService>().GetProjectData();
        var syncDate = DateTimeOffset.UtcNow;
        var remote = await services.GetRequiredService<CrdtHttpSyncService>().CreateProjectSyncable(project, _client, syncDate);
        var syncRepository = services.GetRequiredService<SyncRepository>();
        var dataModel = services.GetRequiredService<DataModel>();
        var unsynced = await syncRepository.GetUnsyncedCommits();
        var result = await dataModel.SyncWith(remote);
        if (!result.IsSynced) throw new InvalidOperationException($"Couldn't sync with {_lexbox.Url}");
        if (BeforeNoting is { } action)
        {
            BeforeNoting = null;
            await action();
        }
        await syncRepository.UpdateSyncDate(syncDate, await CommitsOnServer());

        // As SyncService.CommitsOnServer
        async Task<Guid[]> CommitsOnServer()
        {
            var sent = result.MissingFromRemote.Select(c => c.Id).ToHashSet();
            if (unsynced.All(c => sent.Contains(c.Id))) return [.. sent];
            var localState = await dataModel.GetSyncState();
            var serverState = await remote.GetSyncState();
            return [.. sent, .. unsynced.Where(c => serverState.GetClientState(c.ClientId) is { } state
                && (state.OnlyHasTimestamp || state == localState.GetClientState(c.ClientId))).Select(c => c.Id)];
        }
    }

    /// <summary>Changes an entry the way the app does: with a copy from before the edit and one from after it.</summary>
    public async Task Edit(int entry, Action<Entry> edit)
    {
        var before = await Api.GetEntry(SimulatedProject.EntryId(entry)) ?? throw new InvalidOperationException($"Entry {entry} is gone");
        var after = before.Copy();
        edit(after);
        await Api.UpdateEntry(before, after);
    }

    public Task EditSense(int entry, int sense, Action<Sense> edit) => Edit(entry, e => edit(e.Senses.Single(s => s.Id == SimulatedProject.SenseId(entry, sense))));

    public Task SetGloss(int entry, int sense, string text, string writingSystem = "en") => EditSense(entry, sense, s => s.Gloss[writingSystem] = text);

    public Task Delete(int entry) => Api.DeleteEntry(SimulatedProject.EntryId(entry));

    public async Task MergeEntries(int entry, int targetEntry)
    {
        var source = (await Api.GetEntry(SimulatedProject.EntryId(entry)))!;
        var target = (await Api.GetEntry(SimulatedProject.EntryId(targetEntry)))!;
        await Api.MergeEntries(source, target, target.Copy());
    }

    /// <summary>Moves a sense to the end of another entry.</summary>
    public Task MoveSense(int entry, int sense, int targetEntry) => Api.MoveSense(
        SimulatedProject.EntryId(targetEntry), SimulatedProject.SenseId(entry, sense), new BetweenPosition(SimulatedProject.SenseId(targetEntry, 2), null), MoveKind.Reparent);

    /// <summary>The English glosses of an entry's senses in order, or null if the entry is gone.</summary>
    public async Task<string[]?> Glosses(int entry) =>
        (await Api.GetEntry(SimulatedProject.EntryId(entry)))?.Senses.Select(sense => sense.Gloss["en"]).ToArray();

    /// <summary>Everything the app has, also what the oracle knows nothing of.</summary>
    public Task<ProjectSnapshot> ReadAll() => Api.TakeProjectSnapshot();

    /// <summary>Tells the commits of this device from those of others.</summary>
    public Guid ClientId => _app.ServiceProvider.GetRequiredService<CurrentProjectService>().ProjectData.ClientId;

    /// <summary>Works everything out again from the commits, as the app does when an older commit arrives.</summary>
    public Task ReplayHistory() => _app.ServiceProvider.GetRequiredService<DataModel>().RegenerateSnapshots();

    public IReadOnlyList<Finding> TakeLoggedErrors() => _services.GetRequiredService<ErrorRecorder>().TakeErrors();

    public async ValueTask DisposeAsync()
    {
        await _app.DisposeAsync();
        await _services.DisposeAsync();
        _client.Dispose();
        SqliteConnection.ClearAllPools();
    }

    // Only UploadFiles is online. A file that is added waits until then, as on a device without a connection
    private sealed class MediaServer(FwLiteUser user) : IServerHttpClientProvider
    {
        public ValueTask<HttpClient> GetHttpClient() => new(user._client);
        public ValueTask<ConnectionStatus> ConnectionStatus(bool forceRefresh = false) => new(user._isUploading ? MiniLcm.Project.ConnectionStatus.Online : MiniLcm.Project.ConnectionStatus.Offline);
    }
}
