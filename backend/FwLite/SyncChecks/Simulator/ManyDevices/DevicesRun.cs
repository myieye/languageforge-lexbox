using System.Globalization;
using System.Text.Json.Nodes;
using MiniLcm.Models;
using MiniLcm.SyncHelpers;
using SyncChecks.Checks;
using SyncChecks.Projects;
using SyncChecks.Simulator.RandomRuns;

namespace SyncChecks.Simulator.ManyDevices;

/// <summary>
/// Gives real commits to several devices in any order and in any portions, and mixes in edits of their own.
/// At the end every device gets what it lacks. Then all tables must be as on a new device that gets everything at once.
/// </summary>
/// <remarks>
/// The steps of a plan, where a number is a commit of the chain:
/// <list type="bullet">
/// <item><c>with 7</c>: the commit belongs to the plan. All others don't exist.</item>
/// <item><c>a gets 7</c>, <c>a gets edits of b</c>: it arrives, and waits for the next <c>a stores</c>, which takes all that wait as one portion.</item>
/// <item><c>a restarts</c>, <c>a downloads anew</c>: the new download has in one portion what the device had.</item>
/// <item><c>a edits gloss 1234abcd, at 7</c>: with the clock at the time of that commit. Without a time, it is later than all.</item>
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
        var start = await ChainDevice.New(_startFolder, new Clock(0));
        await start.Store(before.Select(c => (c.Id, c.Json)));
        return _start = start;
    }

    public async ValueTask DisposeAsync()
    {
        if (_start is null) return;
        await _start.DisposeAsync();
        Directory.Delete(_startFolder, true);
    }

    /// <summary>A clock that stands still between edits</summary>
    private sealed class Clock(int device) : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = DateTimeOffset.UnixEpoch;
        public override DateTimeOffset GetUtcNow() => Now + TimeSpan.FromMicroseconds(device);
    }

    private sealed class Place(Clock clock, ChainDevice device)
    {
        public Clock Clock => clock;
        public ChainDevice Device { get; set; } = device;
        public List<(string Id, string Json)> Arrived { get; } = [];
        public List<(string Id, string Json)> Edits { get; } = [];
    }

    public static readonly string[] Names = ["a", "b", "c"];

    public async Task<PlanResult> Play(IReadOnlyList<string> steps)
    {
        var folder = Path.Combine(TestData.WorkspacesFolder, Guid.NewGuid().ToString("N"));
        var places = new Dictionary<string, Place>();
        var devices = new List<ChainDevice>();
        var now = "the start";
        var watch = System.Diagnostics.Stopwatch.StartNew();
        try
        {
            var start = await Start();
            Lap("start");
            foreach (var (i, name) in Names.Index())
            {
                var clock = new Clock(i + 1);
                places[name] = new(clock, await Add(await ChainDevice.CopyOf(start, Path.Combine(folder, name), clock)));
            }
            Lap("copies");
            var included = steps.Where(s => s.StartsWith("with ")).Select(s => chosen[int.Parse(s[5..])]).ToDictionary(c => c.Number);
            foreach (var (i, step) in steps.Index())
            {
                now = step;
                if (!step.StartsWith("with ")) await Do(step, i, included);
            }

            Lap("steps");
            now = "the end";
            var all = before.Concat(included.Values).Select(c => (c.Id, c.Json)).Concat(places.Values.SelectMany(p => p.Edits)).ToArray();
            foreach (var place in places.Values)
            {
                var missing = all.Where(c => !place.Device.Has.Contains(c.Id)).ToArray();
                if (missing.Length > 0) await place.Device.Store(missing);
            }
            Lap("last portions");
            var download = await Add(await ChainDevice.New(Path.Combine(folder, "download"), new Clock(9)));
            await download.Store(all);
            Lap("download");
            var expected = await ProjectTables.Read(download.Database);
            var findings = new List<Finding>();
            Details.Clear();
            foreach (var (name, place) in places)
                findings.AddRange(expected.Compare(FindingKind.DevicesDiffer, await ProjectTables.Read(place.Device.Database), Details));
            Lap("tables");
            // One is enough, if all are the same
            await places["a"].Device.ReplayHistory();
            findings.AddRange(expected.Compare(FindingKind.ReplayDiffers, await ProjectTables.Read(places["a"].Device.Database), Details));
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
                    if (included.TryGetValue(int.Parse(commit), out var found)) place.Arrived.Add((found.Id, found.Json));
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
                    var had = before.Concat(included.Values).Select(c => (c.Id, c.Json)).Concat(places.Values.SelectMany(p => p.Edits))
                        .Where(c => place.Device.Has.Contains(c.Id)).ToArray();
                    place.Device = await Add(await ChainDevice.New(Path.Combine(folder, $"{step[..1]}-{number}"), place.Clock));
                    await place.Device.Store(had);
                    break;
                case ["edits", ..]:
                    var (edit, at) = step.Split(", at ") is [var first, var time] ? (first, time) : (step, null);
                    place.Clock.Now = at is null ? After(chosen.Values, 1 + number)
                        : at == "the future" ? After(chosen.Values, 1_000_000 + number)
                        : TimeOf(chosen[int.Parse(at)]).AddMilliseconds(1);
                    place.Edits.AddRange(await place.Device.CommitsOf(() => DeviceEdits.Make(place.Device.Api, edit.Split(' ')[2..], number)));
                    break;
                default: throw new FormatException(step);
            }
        }
    }

    /// <summary>Where the time goes, in milliseconds</summary>
    public static readonly System.Collections.Concurrent.ConcurrentDictionary<string, double> Time = new();

    /// <summary>Which rows differed in the last run, by id. For the person who looks into it, not for a log.</summary>
    public List<string> Details { get; } = [];

    private static DateTimeOffset After(IEnumerable<ChainCommit> commits, int seconds) => commits.Max(TimeOf).AddSeconds(seconds);

    private static DateTimeOffset TimeOf(ChainCommit commit) =>
        DateTimeOffset.Parse(JsonNode.Parse(commit.Json)!["hybridDateTime"]!["dateTime"]!.ToString(), CultureInfo.InvariantCulture);
}
