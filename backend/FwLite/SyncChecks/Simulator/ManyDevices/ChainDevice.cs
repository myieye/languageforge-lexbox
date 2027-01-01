using System.Globalization;
using System.Text.Json;
using LcmCrdt;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SIL.Harmony;
using SIL.Harmony.Config;
using SIL.Harmony.Core;
using SyncChecks.Checks;
using SyncChecks.Projects;
using SyncChecks.Upgrade;

namespace SyncChecks.Simulator.ManyDevices;

/// <param name="Json">As Lexbox sends it</param>
public sealed record DeviceCommit(string Id, DateTimeOffset Time, long Counter, string Json);

/// <summary>An FwLite project on one device, which gets commits from the test and not from a server.</summary>
public sealed class ChainDevice : IAsyncDisposable
{
    private const string Code = "devices";

    private readonly ServiceProvider _services;
    private AsyncServiceScope _app;
    private CrdtProject _project = null!;

    private ChainDevice(string folder, TimeProvider clock, Action<HarmonyConfig>? configure)
    {
        Directory.CreateDirectory(folder);
        _services = new ServiceCollection()
            .AddSingleton<IConfiguration>(new ConfigurationBuilder().Build())
            .AddLcmCrdtClient()
            .AddSingleton(clock)
            // Nobody is online
            .AddSingleton(new Moq.Mock<MiniLcm.Project.IServerHttpClientProvider>().Object)
            .AddSingleton<ErrorRecorder>()
            .AddSingleton<ILoggerProvider>(s => s.GetRequiredService<ErrorRecorder>())
            .Configure<LcmCrdtConfig>(config => config.ProjectPath = folder)
            .PostConfigure<HarmonyConfig>(config => configure?.Invoke(config))
            .BuildServiceProvider();
        _app = _services.CreateAsyncScope();
    }

    public CrdtMiniLcmApi Api { get; private set; } = null!;
    public string Database => _project.DbPath;

    /// <summary>The ids of the commits it has stored</summary>
    public HashSet<string> Has { get; } = [];

    private static readonly Lock EmptyLock = new();
    private static Task<ChainDevice>? _empty;

    private static Task<ChainDevice> Empty()
    {
        lock (EmptyLock) return _empty ??= CreateEmpty();
    }

    private static async Task<ChainDevice> CreateEmpty()
    {
        // Kept until the process ends, because creating the tables takes longer than a copy
        var folder = Path.Combine(TestData.WorkspacesFolder, $"empty-device-{Guid.NewGuid():N}");
        AppDomain.CurrentDomain.ProcessExit += (_, _) => Directory.Delete(folder, true);
        var device = new ChainDevice(folder, TimeProvider.System, null);
        device._project = await device._app.ServiceProvider.GetRequiredService<CrdtProjectsService>().CreateProject(new(Code, Code));
        await device.Open();
        return device;
    }

    public static async Task<ChainDevice> New(string folder, TimeProvider clock, Action<HarmonyConfig>? configure = null) => await CopyOf(await Empty(), folder, clock, configure);

    public static async Task<ChainDevice> CopyOf(ChainDevice original, string folder, TimeProvider clock, Action<HarmonyConfig>? configure = null)
    {
        var device = new ChainDevice(folder, clock, configure);
        var database = Path.Combine(folder, Path.GetFileName(original.Database));
        await using (var connection = new SqliteConnection($"Data Source={original.Database};Pooling=False"))
        {
            await connection.OpenAsync();
            await using var command = connection.CreateCommand();
            command.CommandText = "VACUUM INTO $path";
            command.Parameters.AddWithValue("$path", database);
            await command.ExecuteNonQueryAsync();
        }
        await using (var connection = new SqliteConnection($"Data Source={database};Pooling=False"))
        {
            await connection.OpenAsync();
            await using var command = connection.CreateCommand();
            command.CommandText = "UPDATE ProjectData SET ClientId = $client";
            command.Parameters.AddWithValue("$client", Guid.NewGuid());
            await command.ExecuteNonQueryAsync();
        }
        device._project = new CrdtProject(Code, database);
        await device.Open();
        device.Has.UnionWith(original.Has);
        return device;
    }

    private async Task Open() => Api = (CrdtMiniLcmApi)await _app.ServiceProvider.OpenCrdtProject(_project);

    public async Task Restart()
    {
        await _app.DisposeAsync();
        _app = _services.CreateAsyncScope();
        await Open();
    }

    private DataModel Model => _app.ServiceProvider.GetRequiredService<DataModel>();

    public async Task Store(IEnumerable<DeviceCommit> commits)
    {
        var all = commits.ToArray();
        var options = _app.ServiceProvider.GetRequiredService<IOptions<HarmonyConfig>>().Value.MakeLcmCrdtSyncJsonOptions();
        await ((ISyncable)Model).AddRangeFromSync(JsonSerializer.Deserialize<Commit[]>($"[{string.Join(',', all.Select(c => c.Json))}]", options)!);
        Has.UnionWith(all.Select(c => c.Id));
    }

    public Task ReplayHistory() => Model.RegenerateSnapshots();

    /// <summary>Does something and returns the commits that it made, as they are sent to others.</summary>
    public async Task<IReadOnlyList<DeviceCommit>> CommitsOf(Func<Task> edit)
    {
        await edit();
        var rows = await StoredHistory.ReadRows(Database, "SELECT Id FROM Commits");
        var added = rows.Select(row => row["Id"]!.ToString()).Where(id => !Has.Contains(id)).ToHashSet();
        if (added.Count == 0) return [];
        Has.UnionWith(added);
        return [.. (await StoredHistory.Read(Database, only: added)).Select(c => new DeviceCommit(c.Id,
            DateTimeOffset.Parse(c.Row["DateTime"]!.ToString(), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal), long.Parse(c.Row["Counter"]!.ToString()), StoredHistory.ToJson([c])[1..^1]))];
    }

    public IReadOnlyList<Finding> TakeLoggedErrors() => _services.GetRequiredService<ErrorRecorder>().TakeErrors();

    public async ValueTask DisposeAsync()
    {
        await _app.DisposeAsync();
        await _services.DisposeAsync();
    }
}
