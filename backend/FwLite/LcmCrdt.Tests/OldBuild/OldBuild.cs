#:property PublishAot=false
#:project LcmCrdt/LcmCrdt.csproj

// Runs inside a checkout of an older build, see README.md. Not compiled with the tests.
using System.Text.Json;
using LcmCrdt;
using SIL.Harmony.Changes;
using SIL.Harmony.Config;

if (args is not ["changes", var input, var output]) throw new ArgumentException("changes <received> <stored>");

var config = new HarmonyConfig();
LcmCrdtKernel.ConfigureCrdt(config);
var syncOptions = config.MakeLcmCrdtSyncJsonOptions();
var stored = JsonSerializer.Deserialize<JsonElement[]>(File.ReadAllText(input))!
    .Select(json => json.Deserialize<IChange>(syncOptions)!)
    .Select(change => JsonSerializer.Serialize(change, config.JsonSerializerOptions));
File.WriteAllText(output, $"[\n{string.Join(",\n", stored)}\n]\n");
