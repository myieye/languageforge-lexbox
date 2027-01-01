using System.Diagnostics;
using System.Text.Json.Nodes;
using FwDataMiniLcmBridge;
using FwHeadless;
using FwHeadless.Services;
using FwLiteProjectSync;
using LexCore.Sync;
using LexCore.Utils;
using LexData;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SIL.Harmony.Db;
using SIL.IO.FileLock;
using SyncChecks.Checks;
using SyncChecks.RawFwData;

namespace SyncChecks.Simulator;

/// <summary>FwHeadless with its real services. Only Send/Receive and the database are replaced, to use the simulated hubs, and tests can act in the middle of a merge.</summary>
public sealed class HeadlessServer : IAsyncDisposable
{
    private readonly ServiceProvider _services;
    private readonly SyncHostedService _syncs;

    private HeadlessServer(ServiceProvider services)
    {
        _services = services;
        _syncs = services.GetRequiredService<SyncHostedService>();
    }

    public SendReceiveObserver SendReceives => _services.GetRequiredService<SendReceiveObserver>();

    public MergeSteps Steps => _services.GetRequiredService<MergeSteps>();

    public FwLiteWrites FwLiteWrites => _services.GetRequiredService<FwLiteWrites>();

    /// <summary>For the next server that starts: turns it into another version</summary>
    public static Action<IServiceCollection>? OtherVersion { get; set; }

    /// <param name="storage">The folder that outlives the server, with a folder for each project</param>
    public static async Task<HeadlessServer> Start(string storage, HgHub hgHub, LexboxHub lexbox, DeviceClock clock)
    {
        Directory.CreateDirectory(storage);
        var database = Path.Combine(Path.GetDirectoryName(storage)!, $"lexbox-{Guid.NewGuid():N}.sqlite");
        var databaseOptions = await LexboxDb.Create(database, SimulatedProject.Id, SimulatedProject.Code, hasCommits: lexbox.Commits.Count > 0);
        var collection = new ServiceCollection()
            .AddSingleton<IConfiguration>(new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["FwHeadlessConfig:LexboxUrl"] = lexbox.Url.ToString(),
                ["FwHeadlessConfig:LexboxUsername"] = FlexUser.HubLogin.Username,
                ["FwHeadlessConfig:LexboxPassword"] = FlexUser.HubLogin.Password,
                ["FwHeadlessConfig:ProjectStorageRoot"] = storage,
                ["FwHeadlessConfig:MediaFileAuthority"] = "media.example",
            }).Build())
            .AddFwHeadless()
            .AddLogging(logging => logging.ClearProviders())
            .AddSingleton<ErrorRecorder>()
            .AddSingleton<ILoggerProvider>(s => s.GetRequiredService<ErrorRecorder>())
            .AddSingleton<IHostApplicationLifetime, Lifetime>()
            .AddScoped<LexBoxDbContext>(_ => new LexboxDb(databaseOptions))
            .AddSingleton<TimeProvider>(clock)
            .AddSingleton(hgHub)
            .AddSingleton<SendReceiveObserver>()
            .AddScoped<ISendReceiveService, HubSendReceive>()
            .AddSingleton<MergeSteps>()
            .AddSingleton<FwLiteWrites>()
            .AddSingleton<IProjectedEntityInterceptor>(s => s.GetRequiredService<FwLiteWrites>())
            .AddScoped<CrdtFwdataProjectSyncService, ObservedSync>()
            .AddScoped<ProjectSnapshotService, ObservedSnapshots>()
            .AddScoped<PendingMergeService, ObservedPendingMerges>()
            .AddScoped<CrdtSyncService, ObservedLexboxSync>();
        OtherVersion?.Invoke(collection);
        var services = collection.BuildServiceProvider();
        var server = new HeadlessServer(services);
        // The scheduler for syncs with Lexbox alone isn't started, so that nothing happens unless a test asks for it
        await server._syncs.StartAsync(CancellationToken.None);
        return server;
    }

    /// <summary>What happens when someone presses Sync.</summary>
    /// <returns>What FwHeadless says about it, which is never proof</returns>
    public async Task<SyncJobResult> Merge()
    {
        _syncs.QueueJob(SimulatedProject.Id).Should().Be(QueueJobResult.Queued);
        var merge = _syncs.AwaitSyncFinished(SimulatedProject.Id, CancellationToken.None);
        // Without this, a server that has crashed would leave the test waiting forever
        if (await Task.WhenAny(merge, _syncs.ExecuteTask!) == _syncs.ExecuteTask) await _syncs.ExecuteTask;
        return await merge ?? throw new InvalidOperationException("The merge has no result");
    }

    /// <summary>What the route sync-harmony does. It doesn't wait for a merge that is running.</summary>
    public async Task SyncWithLexboxOnly()
    {
        await using var scope = _services.CreateAsyncScope();
        var result = await ActivatorUtilities.CreateInstance<SyncWorker>(scope.ServiceProvider, SimulatedProject.Id).ExecuteSync(CancellationToken.None, onlyHarmony: true);
        if (result.Status != SyncJobStatusEnum.SuccessHarmonyOnly) throw new InvalidOperationException($"Couldn't sync with Lexbox: {result.Error}");
    }

    public async Task<bool> IsBlocked() =>
        (await _services.GetRequiredService<IProjectMetadataService>().GetSyncBlockedInfoAsync(SimulatedProject.Id))?.IsBlocked ?? false;

    public Task Unblock() => _services.GetRequiredService<IProjectMetadataService>().UnblockFromSyncAsync(SimulatedProject.Id);

    private FwDataProject FlexProject => _services.GetRequiredService<IOptions<FwHeadlessConfig>>().Value.GetFwDataProject(SimulatedProject.Code, SimulatedProject.Id);

    /// <summary>What is in the files of the server's own FLEx project.</summary>
    public RawProject ReadFlexFiles() => RawProject.Load(FlexProject);

    /// <summary>Changes the time of the server's .fwdata file, as any other program that writes it does.</summary>
    public void TouchFlexFile() => File.SetLastWriteTimeUtc(FlexProject.FilePath, File.GetLastWriteTimeUtc(FlexProject.FilePath).AddSeconds(1));

    /// <summary>Another program has the server's FLEx project open until the result is disposed.</summary>
    public IDisposable OpenInAnotherProgram()
    {
        // liblcm ignores the lock of a program that no longer runs
        var program = Process.Start("sleep", "3600");
        var file = FlexProject.FilePath + ".lock";
        var locked = SimpleFileLock.CreateFromFilePath(file);
        locked.TryAcquireLock().Should().BeTrue();
        var content = JsonNode.Parse(File.ReadAllText(file))!;
        content["PID"] = program.Id;
        content["ProcessName"] = program.ProcessName;
        File.WriteAllText(file, content.ToJsonString());
        return Defer.Action(() =>
        {
            program.Kill();
            program.WaitForExit();
            program.Dispose();
            File.Delete(file);
        });
    }

    /// <summary>Leaves half of the file with the settings of the writing systems, as an interrupted write would.</summary>
    public void CutSettingsShort()
    {
        using var settings = File.OpenWrite(Directory.GetFiles(Path.Combine(FlexProject.ProjectFolder, "SharedSettings"), "*.plsx").Single());
        settings.SetLength(settings.Length / 2);
    }

    /// <summary>A file from FwLite, as Lexbox hands it on</summary>
    public async Task<MiniLcm.Media.MediaUri> Upload(string subfolder, string name)
    {
        await using var scope = _services.CreateAsyncScope();
        var id = Guid.NewGuid();
        var row = new LexCore.Entities.MediaFile { Id = id, ProjectId = SimulatedProject.Id, Filename = FwHeadless.Media.MediaFilePath.ForUpload(subfolder, id, name), Revision = 0 };
        await scope.ServiceProvider.GetRequiredService<FwHeadless.Media.MediaFileService>().SaveMediaFile(row, new MemoryStream([1, 2, 3]));
        return new(id, _services.GetRequiredService<IOptions<FwHeadlessConfig>>().Value.MediaFileAuthority);
    }

    public async Task<bool> HasFile(Guid id)
    {
        await using var scope = _services.CreateAsyncScope();
        var files = scope.ServiceProvider.GetRequiredService<FwHeadless.Media.MediaFileService>();
        return await files.FindMediaFileAsync(id) is { } row && File.Exists(files.FilePath(row));
    }

    public string FlexFolder => FlexProject.ProjectFolder;

    public string PendingMergeFolder => Path.Combine(FlexProject.ProjectsPath, "pending_merge");

    public IReadOnlyList<Finding> TakeLoggedErrors() => _services.GetRequiredService<ErrorRecorder>().TakeErrors();

    public async ValueTask DisposeAsync()
    {
        await _syncs.StopAsync(CancellationToken.None);
        await _services.DisposeAsync();
        // Lets the next server have the files, or a copy of them
        SqliteConnection.ClearAllPools();
    }

    private sealed class Lifetime : IHostApplicationLifetime
    {
        public CancellationToken ApplicationStarted => CancellationToken.None;
        public CancellationToken ApplicationStopping => CancellationToken.None;
        public CancellationToken ApplicationStopped => CancellationToken.None;
        public void StopApplication() => throw new NotSupportedException();
    }
}
