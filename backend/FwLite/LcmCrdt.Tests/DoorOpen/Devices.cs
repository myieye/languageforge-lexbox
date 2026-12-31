using System.Diagnostics;
using System.Text.Json.Nodes;

namespace DoorOpen;

/// <summary>What the tests need of a device. The older one runs in a process of its own</summary>
public interface IDevice : IAsyncDisposable
{
    Task<JsonArray> Send();
    Task Receive(JsonArray commits);
    Task Edit(string what);
    Task<string> Read();
}

public sealed class NewDevice(DeviceApp app) : IDevice
{
    public DeviceApp App { get; } = app;
    public Task<JsonArray> Send() => App.Send();
    public Task Receive(JsonArray commits) => App.Receive(commits);
    public Task Edit(string what) => App.Edit(what);
    public Task<string> Read() => App.Read();
    public Task Change(params SIL.Harmony.Changes.IChange[] changes) => App.DataModel.AddChanges(App.ClientId, changes);
    public ValueTask DisposeAsync() => App.DisposeAsync();
}

/// <summary>The program that README.md builds from 61408af01</summary>
public sealed class OldDevice : IDevice
{
    private static readonly string Program = Environment.GetEnvironmentVariable("OLD_APP") ?? "/root/wt/old61408/backend/FwLite/OldApp/bin/Debug/net11.0/OldApp.dll";
    private readonly Process _process;
    private bool _closed;

    private OldDevice()
    {
        if (!File.Exists(Program)) throw new InvalidOperationException($"No older app at {Program}, see README.md");
        _process = Process.Start(new ProcessStartInfo("dotnet", Program) { RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true })!;
        _process.ErrorDataReceived += (_, _) => { };
        _process.BeginErrorReadLine();
    }

    public static async Task<OldDevice> Open(string db, Guid projectId)
    {
        var device = new OldDevice();
        await device.Run(new JsonObject { ["op"] = "open", ["text"] = db, ["project"] = projectId });
        return device;
    }

    private async Task<JsonNode?> Run(JsonObject command)
    {
        await _process.StandardInput.WriteLineAsync(command.ToJsonString());
        await _process.StandardInput.FlushAsync();
        var line = await _process.StandardOutput.ReadLineAsync() ?? throw new InvalidOperationException("The older app stopped");
        var answer = JsonNode.Parse(line)!;
        if (answer["error"]?.GetValue<string>() is { } error) throw new InvalidOperationException($"The older app: {error}");
        return answer["result"];
    }

    private Task<JsonNode?> Run(string op) => Run(new JsonObject { ["op"] = op });

    public async Task<JsonArray> Send() => (JsonArray)(await Run("send"))!;
    public Task Receive(JsonArray commits) => Run(new JsonObject { ["op"] = "receive", ["commits"] = commits.DeepClone() });
    public Task Edit(string what) => Run(new JsonObject { ["op"] = "edit", ["text"] = what });
    public async Task<string> Read() => (await Run("read"))!.GetValue<string>();
    public async Task<string> Stored() => (await Run("stored"))!.GetValue<string>();
    public async Task<string> Skipped() => (await Run("skipped"))!.GetValue<string>();
    public Task Regenerate() => Run("regenerate");

    public async ValueTask DisposeAsync()
    {
        if (_closed) return;
        _closed = true;
        await Run("close");
        _process.StandardInput.Close();
        await _process.WaitForExitAsync();
        _process.Dispose();
    }
}

/// <summary>Keeps commits as the server does: as JSON, with the properties sorted. Fails when a device sends back a commit that isn't what was sent</summary>
public sealed class Server
{
    private readonly Dictionary<string, (string Text, JsonNode Commit)> _commits = [];

    public async Task Sync(IDevice device)
    {
        var known = new HashSet<string>();
        foreach (var commit in await device.Send())
        {
            var id = commit!["id"]!.GetValue<string>();
            known.Add(id);
            var sorted = Sorted(commit)!;
            var text = sorted["changeEntities"]!.ToJsonString();
            if (!_commits.TryAdd(id, (text, sorted)) && _commits[id].Text != text)
                throw new InvalidOperationException($"{device.GetType().Name} stores another commit than was sent.\nSent:   {_commits[id].Text}\nStored: {text}");
        }
        var missing = _commits.Where(c => !known.Contains(c.Key)).Select(c => c.Value.Commit)
            .OrderBy(c => c["hybridDateTime"]!["dateTime"]!.GetValue<DateTimeOffset>()).ThenBy(c => c["hybridDateTime"]!["counter"]!.GetValue<long>());
        var toSend = new JsonArray([.. missing.Select(c => c.DeepClone())]);
        if (toSend.Count > 0) await device.Receive(toSend);
    }

    private static JsonNode? Sorted(JsonNode? node) => node switch
    {
        JsonObject o => new JsonObject(o.OrderBy(p => p.Key != "$type").ThenBy(p => p.Key.Length).ThenBy(p => p.Key, StringComparer.Ordinal).Select(p => KeyValuePair.Create(p.Key, Sorted(p.Value)))),
        JsonArray a => new JsonArray([.. a.Select(Sorted)]),
        _ => node?.DeepClone()
    };
}
