using FwHeadless;
using FwHeadless.Services;
using LexCore.Sync;
using LexData;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using SyncChecks.Checks;

namespace SyncChecks.Simulator;

/// <summary>FwHeadless with its real services. Only Send/Receive and the database are replaced, to use the simulated hubs.</summary>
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

    /// <param name="storage">The folder that outlives the server, with a folder for each project</param>
    public static async Task<HeadlessServer> Start(string storage, HgHub hgHub, LexboxHub lexbox)
    {
        Directory.CreateDirectory(storage);
        var database = Path.Combine(Path.GetDirectoryName(storage)!, $"lexbox-{Guid.NewGuid():N}.sqlite");
        var databaseOptions = await LexboxDb.Create(database, SimulatedProject.Id, SimulatedProject.Code, hasCommits: lexbox.Commits.Count > 0);
        var services = new ServiceCollection()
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
            .AddSingleton(hgHub)
            .AddSingleton<SendReceiveObserver>()
            .AddScoped<ISendReceiveService, HubSendReceive>()
            .BuildServiceProvider();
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

    public async Task<bool> IsBlocked() =>
        (await _services.GetRequiredService<IProjectMetadataService>().GetSyncBlockedInfoAsync(SimulatedProject.Id))?.IsBlocked ?? false;

    public Task Unblock() => _services.GetRequiredService<IProjectMetadataService>().UnblockFromSyncAsync(SimulatedProject.Id);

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
