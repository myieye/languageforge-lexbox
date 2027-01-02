#:property PublishAot=false
#:property EnforceCodeStyleInBuild=false
#:project ../LcmCrdt/LcmCrdt.csproj

// A device of an older build for RandomRestoreWithOldAppTests: a command on each line, as JSON. Runs inside a checkout of that build,
// see README.md. Not compiled with the tests.
using System.Text.Json;
using System.Text.Json.Nodes;
using LcmCrdt;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using MiniLcm;
using MiniLcm.Models;
using MiniLcm.Project;
using MiniLcm.SyncHelpers;
using SIL.Harmony;
using SIL.Harmony.Config;
using SIL.Harmony.Core;

if (args is not [var dbPath, var projectId]) throw new ArgumentException("<database> <project id>");

var answers = new StreamWriter(Console.OpenStandardOutput()) { AutoFlush = true };
Console.SetOut(Console.Error);
var services = new ServiceCollection();
services.AddLogging();
services.AddSingleton<IConfiguration>(new ConfigurationBuilder().Build());
services.AddLcmCrdtClient();
services.AddScoped<IServerHttpClientProvider, NoServer>();
services.Configure<LcmCrdtConfig>(c => c.ProjectPath = Path.GetDirectoryName(dbPath)!);
await using var provider = services.BuildServiceProvider();
await using var scope = provider.CreateAsyncScope();
var app = scope.ServiceProvider;
var project = await app.GetRequiredService<CrdtProjectsService>().CreateProject(new("Old", Path.GetFileNameWithoutExtension(dbPath), Guid.Parse(projectId)));
await app.GetRequiredService<CurrentProjectService>().SetupProjectContext(project);
var api = app.GetRequiredService<IMiniLcmApi>();
ISyncable model = app.GetRequiredService<DataModel>();
var syncOptions = app.GetRequiredService<IOptions<HarmonyConfig>>().Value.MakeLcmCrdtSyncJsonOptions();
await answers.WriteLineAsync("started");

while (await Console.In.ReadLineAsync() is { } line)
{
    JsonObject answer;
    try { answer = new() { ["result"] = await Do(JsonNode.Parse(line)!.AsObject()) }; }
    catch (Exception e) { answer = new() { ["error"] = e.ToString() }; }
    await answers.WriteLineAsync(answer.ToJsonString());
}

async Task<JsonNode?> Do(JsonObject command)
{
    switch ((string)command["op"]!)
    {
        case "state": return JsonSerializer.SerializeToNode(await model.GetSyncState(), syncOptions);
        case "changes":
            var changes = await model.GetChanges(command["state"].Deserialize<SyncState>(syncOptions)!);
            return JsonSerializer.SerializeToNode(changes.MissingFromClient.ToArray(), syncOptions);
        case "receive":
            await model.AddRangeFromSync(command["commits"].Deserialize<Commit[]>(syncOptions)!);
            return null;
        case "read": return JsonSerializer.SerializeToNode(await api.GetEntries().ToArrayAsync());
    }

    var (entry, sense, example) = (Id("entry"), Id("sense"), Id("example"));
    var between = new BetweenPosition(MaybeId("previous"), MaybeId("next"));
    var kind = Enum.Parse<MoveKind>((string)command["kind"]!);
    await ((string)command["op"]! switch
    {
        "delete-word" => api.DeleteEntry(entry),
        "delete-sense" => api.DeleteSense(entry, sense),
        "delete-example" => api.DeleteExampleSentence(entry, sense, example),
        "add-sense" => api.CreateSense(entry, command["value"].Deserialize<Sense>()!, between),
        "add-example" => api.CreateExampleSentence(entry, sense, command["value"].Deserialize<ExampleSentence>()!, between),
        "move-sense" => api.MoveSense(entry, sense, between, kind),
        "move-example" => api.MoveExampleSentence(entry, sense, example, between, kind),
        "define" => api.UpdateSense(entry, sense, new UpdateObjectInput<Sense>().Set(s => s.Definition["en"], new RichString((string)command["text"]!, "en"))),
        _ => throw new ArgumentException(command.ToJsonString()),
    });
    return null;

    Guid? MaybeId(string name) => command[name]?.GetValue<Guid>();
    Guid Id(string name) => MaybeId(name) ?? Guid.Empty;
}

internal class NoServer : IServerHttpClientProvider
{
    public ValueTask<HttpClient> GetHttpClient() => throw new NotSupportedException();
    public ValueTask<ConnectionStatus> ConnectionStatus(bool forceRefresh = false) => throw new NotSupportedException();
}
