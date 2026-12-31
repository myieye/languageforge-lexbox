// The older app: takes one command a line, as JSON. Not compiled with the tests, see README.md
using System.Text.Json;
using System.Text.Json.Nodes;
using DoorOpen;

var stdout = new StreamWriter(Console.OpenStandardOutput()) { AutoFlush = true };
Console.SetOut(Console.Error);
DeviceApp? app = null;
while (Console.ReadLine() is { } line)
{
    JsonNode? result = null;
    string? error = null;
    try
    {
        var command = JsonNode.Parse(line)!;
        var text = command["text"]?.GetValue<string>();
        switch (command["op"]!.GetValue<string>())
        {
            case "open": app = await DeviceApp.Open(text!, command["project"]!.GetValue<Guid>()); break;
            case "close": await app!.DisposeAsync(); break;
            case "send": result = await app!.Send(); break;
            case "receive": await app!.Receive(command["commits"]!.AsArray()); break;
            case "read": result = await app!.Read(); break;
            case "stored": result = await app!.StoredChanges(); break;
            case "regenerate": await app!.Regenerate(); break;
            case "skipped": result = await app!.Skipped(); break;
            case "edit": await app!.Edit(text!); break;
            default: throw new ArgumentException(line);
        }
    }
    catch (Exception e) { error = e.ToString(); }
    stdout.WriteLine(new JsonObject { ["result"] = result, ["error"] = error }.ToJsonString());
}
