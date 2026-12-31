using FwDataMiniLcmBridge.LcmUtils;
using Microsoft.Extensions.DependencyInjection;
using SIL.Harmony.Core;
using SyncChecks.Projects;

namespace SyncChecks.Simulator;

/// <summary>One project, the servers it is kept on, and the people who work on it.</summary>
public sealed class Simulation : IAsyncDisposable
{
    private static readonly Dictionary<StartProject, SyncedState> Synced = [];
    /// <summary>What a FLEx user gets when they clone the project, by the commit</summary>
    private static readonly Dictionary<string, string> Clones = [];

    private readonly string _folder;
    private readonly DeviceClock _serverClock;
    private readonly bool _repeatsMerges;
    private readonly ServiceProvider _flexServices = FlexServices.Create();
    private readonly List<FwLiteUser> _fwLiteUsers = [];

    private Simulation(string folder, LexboxHub lexbox, DeviceClock serverClock, bool repeatsMerges)
    {
        _repeatsMerges = repeatsMerges;
        _serverClock = serverClock;
        _folder = folder;
        HgHub = new HgHub(Path.Combine(folder, "hg"));
        Lexbox = lexbox;
    }

    private string ServerStorage => Path.Combine(_folder, "server");

    public HgHub HgHub { get; }
    public LexboxHub Lexbox { get; }
    public HeadlessServer Server { get; private set; } = null!;

    /// <summary>A project that only FLEx users have so far.</summary>
    public static Task<Simulation> StartUnsynced(StartProject project = StartProject.Small, bool? repeatsMerges = null) =>
        Start(project, [], storage: null, new DeviceClock(), repeatsMerges);

    /// <summary>A project that the server has already imported into FwLite, with nothing left to sync.</summary>
    public static async Task<Simulation> Start(StartProject project = StartProject.Small, DeviceClock? serverClock = null, bool? repeatsMerges = null)
    {
        if (!Synced.TryGetValue(project, out var synced)) Synced[project] = synced = await SyncOnce(project);
        return await Start(project, synced.Commits, synced.ServerStorage, serverClock ?? new DeviceClock(), repeatsMerges);
    }

    private static async Task<Simulation> Start(StartProject project, IReadOnlyList<ServerCommit> commits, string? storage, DeviceClock serverClock, bool? repeatsMerges)
    {
        var simulation = new Simulation(Path.Combine(TestData.WorkspacesFolder, Guid.NewGuid().ToString("N")), await LexboxHub.Start(commits), serverClock,
            repeatsMerges ?? RepeatedMerges.ByDefault);
        await SimulatedProject.AddTo(simulation.HgHub, project);
        if (storage is not null) ProjectFiles.Copy(storage, simulation.ServerStorage);
        await simulation.StartServer();
        return simulation;
    }

    private record SyncedState(IReadOnlyList<ServerCommit> Commits, string ServerStorage);

    // The first merge takes long, so each test process does it once
    private static async Task<SyncedState> SyncOnce(StartProject project)
    {
        var storage = Path.Combine(TestData.WorkspacesFolder, $"synced-server-{Guid.NewGuid():N}");
        AppDomain.CurrentDomain.ProcessExit += (_, _) => Directory.Delete(storage, true);
        await using var simulation = await StartUnsynced(project);
        var result = await simulation.Server.Merge();
        if (result.Error is not null) throw new InvalidOperationException($"The first merge failed: {result.Error}");
        await simulation.Server.DisposeAsync();
        ProjectFiles.Copy(simulation.ServerStorage, storage);
        return new SyncedState(simulation.Lexbox.Commits, storage);
    }

    private async Task StartServer() => Server = await HeadlessServer.Start(ServerStorage, HgHub, Lexbox, _serverClock, _repeatsMerges);

    public async Task RestartServer()
    {
        await Server.DisposeAsync();
        await StartServer();
    }

    /// <summary>Kills the server in the middle of a merge, and starts it again with the files it had at that moment.</summary>
    public async Task CrashDuringMerge(CrashPoint point)
    {
        var image = new CrashImage(ServerStorage);
        image.Plan(point, Server);
        await Server.Merge();
        image.Taken.Should().BeTrue("the merge has to get as far as the crash");
        await Server.DisposeAsync();
        image.Restore();
        await StartServer();
    }

    /// <summary>
    /// Kills the server right after the given message of its next Send/Receive, and starts it again with the files that it and the hub had at that moment.
    /// </summary>
    public async Task CrashDuringSendReceive(string message)
    {
        var server = ServerStorage + "-killed";
        var hub = HgHub.RepositoryFolder(SimulatedProject.Code);
        var hubCopy = Path.Combine(_folder, "hub-killed");
        Server.SendReceives.OnMessage = reported =>
        {
            if (!reported.StartsWith(message) || Directory.Exists(server)) return;
            ProjectFiles.Copy(ServerStorage, server);
            ProjectFiles.Copy(hub, hubCopy);
        };
        await Server.Merge();
        Directory.Exists(server).Should().BeTrue("the Send/Receive has to get as far as the crash");
        await Server.DisposeAsync();
        Directory.Delete(ServerStorage, true);
        Directory.Move(server, ServerStorage);
        Directory.Delete(hub, true);
        Directory.Move(hubCopy, hub);
        await StartServer();
    }

    public async Task<FlexUser> AddFlexUser(string name)
    {
        var folder = Path.Combine(_folder, name);
        var user = new FlexUser(name, folder, HgHub, _flexServices.GetRequiredService<IProjectLoader>());
        // Another clone of the same commit would be the same
        var head = HgHub.Heads(SimulatedProject.Code).Single();
        if (Clones.TryGetValue(head, out var clone))
        {
            ProjectFiles.Copy(clone, folder);
            return user;
        }
        await user.Clone();
        Clones[head] = clone = Path.Combine(TestData.WorkspacesFolder, $"clone-{Guid.NewGuid():N}");
        AppDomain.CurrentDomain.ProcessExit += (_, _) => Directory.Delete(clone, true);
        ProjectFiles.Copy(folder, clone);
        return user;
    }

    public async Task<FwLiteUser> AddFwLiteUser(string name, DeviceClock? clock = null)
    {
        var user = await FwLiteUser.Download(Path.Combine(_folder, name), Lexbox, clock ?? new DeviceClock(), name);
        _fwLiteUsers.Add(user);
        return user;
    }

    /// <summary>What the hub holds, read from its files.</summary>
    public NewClone ReadHub() => HgHub.ReadNewClone(SimulatedProject.Code);

    public async ValueTask DisposeAsync()
    {
        foreach (var user in _fwLiteUsers) await user.DisposeAsync();
        await Server.DisposeAsync();
        await Lexbox.DisposeAsync();
        await _flexServices.DisposeAsync();
        HgHub.Dispose();
        if (Environment.GetEnvironmentVariable(TestData.KeepWorkspacesVariable) != "1") Directory.Delete(_folder, true);
    }
}
