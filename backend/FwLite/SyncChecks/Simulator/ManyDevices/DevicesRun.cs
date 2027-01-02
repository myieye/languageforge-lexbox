using System.Text.Json.Nodes;
using MiniLcm;
using MiniLcm.SyncHelpers;
using SIL.Harmony.Config;
using SyncChecks.Checks;
using SyncChecks.Projects;
using SyncChecks.Simulator.RandomRuns;

namespace SyncChecks.Simulator.ManyDevices;

/// <summary>
/// Gives real commits to several devices in any order and in any portions, and mixes in edits of their own.
/// At the end every device gets what it lacks. Then all tables must be as on a device that got everything at once, in the order that is written in <see cref="InOrder"/>.
/// </summary>
/// <remarks>
/// The steps of a plan, where a number is a commit of the chain:
/// <list type="bullet">
/// <item><c>with 7</c>: the commit belongs to the plan. All others don't exist.</item>
/// <item><c>a gets 7</c>, <c>a gets edits of b</c>: it arrives, and waits for the next <c>a stores</c>, which takes all that wait as one portion.</item>
/// <item><c>a restarts</c>, <c>a downloads anew</c>: the new download has in one portion what the device had.</item>
/// <item><c>a edits gloss 1234abcd, at 7</c>: with the clock at the time of that commit. Without a time, it is later than all. The clocks of all devices agree, so edits often have the same time.</item>
/// <item><c>snapshots every 3 changes</c>: each device keeps enough to start a replay after so many changes. The app does that every 100, which a plan rarely has.</item>
/// </list>
/// </remarks>
public sealed class DevicesRun(IReadOnlyList<ChainCommit> before, IReadOnlyDictionary<int, ChainCommit> chosen) : IAsyncDisposable
{
    private readonly string _startFolder = Path.Combine(TestData.WorkspacesFolder, Guid.NewGuid().ToString("N"));
    private ChainDevice? _start;

    /// <summary>The project that all devices start with. Made once for all plans with these commits.</summary>
    private async Task<ChainDevice> Start()
    {
        if (_start is not null) return _start;
        var start = await ChainDevice.New(_startFolder, new Clock());
        await start.Store(before.Select(c => c.ToSend()));
        return _start = start;
    }

    public async ValueTask DisposeAsync()
    {
        if (_start is null) return;
        await _start.DisposeAsync();
        Directory.Delete(_startFolder, true);
    }

    /// <summary>A clock that stands still between edits</summary>
    private sealed class Clock : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = DateTimeOffset.UnixEpoch;
        public override DateTimeOffset GetUtcNow() => Now;
    }

    /// <summary>The order that commits apply in on every device, stated here on purpose without Harmony's help: by time, then by counter, then by id.</summary>
    private static IReadOnlyList<DeviceCommit> InOrder(IEnumerable<DeviceCommit> commits) =>
        [.. commits.OrderBy(c => c.Time).ThenBy(c => c.Counter).ThenBy(c => c.Id.ToUpperInvariant(), StringComparer.Ordinal)];

    /// <summary>
    /// The tables of a device that can't get the order wrong: it gets everything at once, in order, and with times that all differ.
    /// Where commits have the same time, the later ones get one that is a tick later. That is taken back in what is returned.
    /// </summary>
    private async Task<ProjectTables> Expected(string folder, IEnumerable<DeviceCommit> commits, List<ChainDevice> devices)
    {
        var times = new Dictionary<DateTime, (DateTime, long)>();
        var inOrder = new List<DeviceCommit>();
        var last = DateTimeOffset.MinValue;
        foreach (var commit in InOrder(commits))
        {
            last = commit.Time > last ? commit.Time : last.AddTicks(1);
            times.Add(last.UtcDateTime, (commit.Time.UtcDateTime, commit.Counter));
            var json = JsonNode.Parse(commit.Json)!;
            json["hybridDateTime"] = new JsonObject { ["dateTime"] = last, ["counter"] = 0 };
            inOrder.Add(commit with { Json = json.ToJsonString() });
        }
        var device = await ChainDevice.New(folder, new Clock(), ProjectTables.KeepEverySnapshot);
        devices.Add(device);
        await device.Store(inOrder);
        return await ProjectTables.Read(device.Database, times);
    }

    private sealed class Place(Clock clock, ChainDevice device)
    {
        public Clock Clock => clock;
        public ChainDevice Device { get; set; } = device;
        public List<DeviceCommit> Arrived { get; } = [];
        public List<DeviceCommit> Edits { get; } = [];
    }

    private const string SnapshotsEvery = "snapshots every ";

    public static readonly string[] Names = ["a", "b", "c"];

    public async Task<PlanResult> Play(IReadOnlyList<string> steps)
    {
        var folder = Path.Combine(TestData.WorkspacesFolder, Guid.NewGuid().ToString("N"));
        var places = new Dictionary<string, Place>();
        var devices = new List<ChainDevice>();
        Action<HarmonyConfig>? configure = null;
        var now = "the start";
        var watch = System.Diagnostics.Stopwatch.StartNew();
        try
        {
            var start = await Start();
            if (steps.FirstOrDefault(s => s.StartsWith(SnapshotsEvery)) is { } every) configure = config => config.MaxChangesBetweenSnapshotCheckpoints = int.Parse(every[SnapshotsEvery.Length..].Split(' ')[0]);
            Lap("start");
            foreach (var name in Names)
            {
                var clock = new Clock();
                places[name] = new(clock, await Add(await ChainDevice.CopyOf(start, Path.Combine(folder, name), clock, configure)));
            }
            Lap("copies");
            var included = steps.Where(s => s.StartsWith("with ")).Select(s => chosen[int.Parse(s[5..])]).ToDictionary(c => c.Number);
            foreach (var (i, step) in steps.Index())
            {
                now = step;
                if (step.StartsWith("with ") || step.StartsWith(SnapshotsEvery)) continue;
                await Do(step, i, included);
                Lap(step.Split(' ') is [_, "gets", ..] ? "gets" : $"steps: {step.Split(' ')[1]}");
            }

            now = "the end";
            var all = before.Concat(included.Values).Select(c => c.ToSend()).Concat(places.Values.SelectMany(p => p.Edits)).ToArray();
            foreach (var place in places.Values)
            {
                var missing = all.Where(c => !place.Device.Has.Contains(c.Id)).ToArray();
                if (missing.Length > 0) await place.Device.Store(missing);
            }
            Lap("last portions");
            var expected = await Expected(Path.Combine(folder, "expected"), all, devices);
            Lap("expected");
            var findings = new List<Finding>();
            Details.Clear();
            foreach (var place in places.Values)
                findings.AddRange((await ProjectTables.Read(place.Device.Database)).CompareWith(expected, FindingKind.DevicesDiffer, Details));
            // All show the same, or the tables would differ
            var shown = await places["a"].Device.Api.TakeProjectSnapshot();
            foreach (var place in places.Values) findings.AddRange(await SearchIndex.FindDifferences(place.Device.Database, shown));
            Lap("tables");
            // One is enough, if all are the same
            await places["a"].Device.ReplayHistory();
            findings.AddRange((await ProjectTables.Read(places["a"].Device.Database)).CompareWith(expected, FindingKind.ReplayDiffers, Details));
            findings.AddRange(devices.SelectMany(d => d.TakeLoggedErrors()));
            Lap("replay");
            return new(steps, Finding.Sum(findings), now);
        }
        catch (Exception e)
        {
            // The message can quote the project, so it stays in the cache
            var file = Path.Combine(TestData.CacheFolder, $"devices-crash-{Guid.NewGuid():N}.txt"[..24] + ".txt");
            await File.WriteAllTextAsync(file, $"{string.Join('\n', steps)}\n\n{e}");
            Details.Clear();
            Details.Add($"see {file}");
            return new(steps, [CrashFinding.From(now == "the end" || now == "the start" ? now : now.Split(' ')[1], e)], now);
        }
        finally
        {
            foreach (var device in devices) await device.DisposeAsync();
            if (Directory.Exists(folder)) Directory.Delete(folder, true);
        }

        void Lap(string part)
        {
            Time.AddOrUpdate(part, watch.Elapsed.TotalMilliseconds, (_, sum) => sum + watch.Elapsed.TotalMilliseconds);
            watch.Restart();
        }

        async Task<ChainDevice> Add(ChainDevice device)
        {
            devices.Add(device);
            return await Task.FromResult(device);
        }

        async Task Do(string step, int number, IReadOnlyDictionary<int, ChainCommit> included)
        {
            var place = places[step[..1]];
            switch (step[2..].Split(' '))
            {
                case ["gets", "edits", "of", var other]:
                    place.Arrived.AddRange(places[other].Edits.Where(c => !place.Device.Has.Contains(c.Id)));
                    break;
                case ["gets", var commit]:
                    if (included.TryGetValue(int.Parse(commit), out var found)) place.Arrived.Add(found.ToSend());
                    break;
                case ["stores"]:
                    var portion = place.Arrived.DistinctBy(c => c.Id).Where(c => !place.Device.Has.Contains(c.Id)).ToArray();
                    place.Arrived.Clear();
                    if (portion.Length > 0) await place.Device.Store(portion);
                    break;
                case ["restarts"]:
                    await place.Device.Restart();
                    break;
                case ["downloads", "anew"]:
                    var had = before.Concat(included.Values).Select(c => c.ToSend()).Concat(places.Values.SelectMany(p => p.Edits))
                        .Where(c => place.Device.Has.Contains(c.Id)).ToArray();
                    place.Device = await Add(await ChainDevice.New(Path.Combine(folder, $"{step[..1]}-{number}"), place.Clock, configure));
                    await place.Device.Store(had);
                    break;
                case ["edits", ..]:
                    var (edit, at) = step.Split(", at ") is [var first, var time] ? (first, time) : (step, null);
                    place.Clock.Now = at is null ? After(1)
                        : at == "the future" ? After(1_000_000)
                        : chosen[int.Parse(at)].Time;
                    place.Edits.AddRange(await place.Device.CommitsOf(() => DeviceEdits.Make(place.Device.Api, place.Device.Database, edit.Split(' ')[2..], number)));
                    break;
                default: throw new FormatException(step);
            }
        }
    }

    /// <summary>Where the time goes, in milliseconds</summary>
    public static readonly System.Collections.Concurrent.ConcurrentDictionary<string, double> Time = new();

    /// <summary>Which rows differed in the last run, by id. For the person who looks into it, not for a log.</summary>
    public List<string> Details { get; } = [];

    private DateTimeOffset After(int seconds) => chosen.Values.Max(c => c.Time).AddSeconds(seconds);
}
