using System.Text.Json;
using System.Text.Json.Nodes;
using LcmCrdt.Changes;
using Microsoft.EntityFrameworkCore;
using SIL.Harmony;
using SIL.Harmony.Changes;
using SIL.Harmony.Config;
using SIL.Harmony.Core;

namespace LcmCrdt.Tests;

/// <summary>
/// Makes a test database look like one that an older app wrote. Upgrade tests have to store changes the way this does:
/// an app stores a change it doesn't know as it came from the server, in camelCase, and not as it stores its own.
/// </summary>
public static class OlderApp
{
    private const string ModelVersionsKey = "harmony:modelVersions";

    public static async Task StoreModelVersion(DataModel dataModel, int version)
    {
        var stored = (await dataModel.GetLocalState<JsonNode>(ModelVersionsKey))!;
        stored["Version"] = version;
        stored["Versions"] = new JsonArray([.. stored["Versions"]!.AsArray().Take(version + 1).Select(v => v!.DeepClone())]);
        await dataModel.SetLocalState(ModelVersionsKey, stored);
    }

    /// <summary>
    /// Stores the changes that this version doesn't know as it would, and says that it wrote the others.
    /// The caller has to undo what the unknown ones did to snapshots and tables.
    /// </summary>
    /// <returns>the types that this version doesn't know</returns>
    public static async Task<HashSet<string>> StoreChanges(MiniLcmApiFixture app, int version)
    {
        var storeUnknown = UnknownChanges(app.HarmonyConfig, version);
        var unknown = new HashSet<string>();
        foreach (var commit in (await app.DataModel.GetChanges(new SyncState(new Dictionary<Guid, long>()))).MissingFromClient)
        {
            foreach (var entity in commit.ChangeEntities)
            {
                if (storeUnknown(entity.Change) is { } stored)
                {
                    unknown.Add(TypeName(stored));
                    await StoreChange(app, entity, stored);
                }
                else
                {
                    (await app.DbContext.Database.ExecuteSqlAsync(
                        $"UPDATE ChangeEntities SET AuthoredModelVersion = {version} WHERE CommitId = {entity.CommitId} AND \"Index\" = {entity.Index}")).Should().Be(1);
                }
            }
        }
        return unknown;
    }

    /// <summary>
    /// A change as the server returns it. That keeps changes in a jsonb column, which sorts the properties at every level by length and then name.
    /// Only $type of the change itself comes first again
    /// </summary>
    public static string FromServer(IChange change)
    {
        var stored = Sorted(JsonSerializer.SerializeToNode(change, TestJsonOptions.Sync()))!;
        return JsonSerializer.Serialize(stored.Deserialize<ServerJsonChange>());

        static JsonNode? Sorted(JsonNode? node) => node switch
        {
            JsonObject o => new JsonObject(o.OrderBy(p => p.Key.Length).ThenBy(p => p.Key, StringComparer.Ordinal).Select(p => KeyValuePair.Create(p.Key, Sorted(p.Value)))),
            JsonArray a => new JsonArray([.. a.Select(Sorted)]),
            _ => node?.DeepClone()
        };
    }

    /// <returns>what an app at this version stores for a change it receives and doesn't know, or null if it knows it</returns>
    public static Func<IChange, string?> UnknownChanges(HarmonyConfig config, int version)
    {
        var known = config.ModelVersions.Where(v => v.Number <= version).SelectMany(v => v.Changes).Select(c => c.ChangeType).ToHashSet();
        var knowsNoChanges = new HarmonyConfig { UnknownChangeHandling = UnknownChangeHandling.Fallback }.JsonSerializerOptions;
        return change =>
        {
            var received = FromServer(change);
            if (known.Contains(TypeName(received))) return null;
            var stored = JsonSerializer.Serialize(JsonSerializer.Deserialize<IChange>(received, knowsNoChanges), knowsNoChanges);
            stored.Should().Contain("\"entityId\"");
            return stored;
        };
    }

    public static async Task StoreChange(MiniLcmApiFixture app, ChangeEntity<IChange> entity, string stored) =>
        (await app.DbContext.Database.ExecuteSqlAsync(
            $"UPDATE ChangeEntities SET \"Change\" = {stored} WHERE CommitId = {entity.CommitId} AND \"Index\" = {entity.Index}")).Should().Be(1);

    private static string TypeName(string change) => JsonNode.Parse(change)!["$type"]!.GetValue<string>();
}
