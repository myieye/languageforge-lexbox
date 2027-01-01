using System.Text.Json.Nodes;
using Microsoft.Data.Sqlite;
using SyncChecks.Checks;

namespace SyncChecks.Upgrade;

/// <param name="Row">The commit's columns, as stored</param>
/// <param name="Changes">The rows of its changes, in order</param>
public record StoredCommit(string Id, JsonObject Row, IReadOnlyList<JsonObject> Changes);

/// <summary>Reads an FwLite database without any FwLite or Harmony code.</summary>
public static class StoredHistory
{
    // Harmony no longer has the hashes, and marks other commits as checkpoints when it replays
    private static readonly string[] Bookkeeping = ["Hash", "ParentHash", "IsSnapshotCheckpoint"];

    /// <summary>All commits in the order they apply.</summary>
    /// <param name="withBookkeeping">Whether to include the columns that an update may change</param>
    /// <param name="only">The ids of the commits to read, if not all</param>
    public static async Task<IReadOnlyList<StoredCommit>> Read(string database, bool withBookkeeping = false, IEnumerable<string>? only = null)
    {
        var ids = only is null ? "SELECT Id FROM Commits" : string.Join(',', only.Select(id => $"'{id}'"));
        var changes = (await ReadRows(database, $"SELECT * FROM ChangeEntities WHERE CommitId IN ({ids}) ORDER BY CommitId, [Index]")).ToLookup(row => row["CommitId"]!.ToString());
        var commits = (await ReadRows(database, $"SELECT * FROM Commits WHERE Id IN ({ids}) ORDER BY DateTime, Counter, Id"))
            .Select(row => new StoredCommit(row["Id"]!.ToString(), row, [.. changes[row["Id"]!.ToString()]])).ToArray();
        if (withBookkeeping) return commits;
        foreach (var commit in commits)
            foreach (var column in Bookkeeping) commit.Row.Remove(column);
        return commits;
    }

    /// <summary>The project's own data, such as its FLEx project and the id of this client.</summary>
    public static async Task<JsonObject> ReadProjectData(string database) => (await ReadRows(database, "SELECT * FROM ProjectData")).Single();

    public static async Task<IReadOnlyList<JsonObject>> ReadRows(string database, string query)
    {
        await using var connection = new SqliteConnection($"Data Source={database};Mode=ReadOnly;Pooling=False");
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = query;
        await using var reader = await command.ExecuteReaderAsync();
        var rows = new List<JsonObject>();
        while (await reader.ReadAsync())
            rows.Add(new(Enumerable.Range(0, reader.FieldCount).Select(i => KeyValuePair.Create<string, JsonNode?>(reader.GetName(i), reader.GetValue(i).ToString()))));
        return rows;
    }

    /// <summary>Finds commits that an update removed, added, moved or changed. A column that is new isn't a difference.</summary>
    public static IReadOnlyList<Finding> Compare(IReadOnlyList<StoredCommit> before, IReadOnlyList<StoredCommit> after)
    {
        var differences = new List<string>();
        if (!before.Select(c => c.Id).SequenceEqual(after.Select(c => c.Id))) differences.Add("Commits (other commits, or in another order)");
        var afterById = after.ToDictionary(c => c.Id);
        foreach (var commit in before)
        {
            if (!afterById.TryGetValue(commit.Id, out var now)) continue;
            AddDifferences("Commits", commit.Row, now.Row);
            if (commit.Changes.Count != now.Changes.Count) differences.Add("ChangeEntities (count)");
            foreach (var (change, changeNow) in commit.Changes.Zip(now.Changes)) AddDifferences("ChangeEntities", change, changeNow);
        }
        return [.. differences.CountBy(d => d).Select(d => new Finding(FindingKind.ChangedByOpening, $"History, {d.Key}", d.Value))];

        void AddDifferences(string table, JsonObject row, JsonObject rowNow) => differences.AddRange(ChangedColumns(row, rowNow).Select(column => $"{table}.{column}"));
    }

    public static IEnumerable<string> ChangedColumns(JsonObject before, JsonObject after) =>
        before.Where(column => !JsonNode.DeepEquals(column.Value, after[column.Key])).Select(column => column.Key);

    /// <summary>These commits as an app sends them to Lexbox.</summary>
    public static string ToJson(IEnumerable<StoredCommit> commits) => new JsonArray([
        .. commits.Select(commit => new JsonObject
        {
            ["id"] = commit.Row["Id"]!.DeepClone(),
            ["clientId"] = commit.Row["ClientId"]!.DeepClone(),
            ["hash"] = commit.Row["Hash"]?.DeepClone(),
            ["parentHash"] = commit.Row["ParentHash"]?.DeepClone(),
            ["hybridDateTime"] = new JsonObject
            {
                ["dateTime"] = $"{commit.Row["DateTime"]!.ToString().Replace(' ', 'T')}+00:00",
                ["counter"] = long.Parse(commit.Row["Counter"]!.ToString()),
            },
            ["metadata"] = JsonNode.Parse(commit.Row["Metadata"]!.ToString()),
            ["changeEntities"] = new JsonArray([.. commit.Changes.Select(ChangeToJson)]),
        }),
    ]).ToJsonString();

    private static JsonObject ChangeToJson(JsonObject change)
    {
        var json = new JsonObject
        {
            ["index"] = int.Parse(change["Index"]!.ToString()),
            ["commitId"] = change["CommitId"]!.DeepClone(),
            ["entityId"] = change["EntityId"]!.DeepClone(),
            ["change"] = JsonNode.Parse(change["Change"]!.ToString()),
        };
        if (change["AuthoredModelVersion"] is { } version) json.Add("authoredModelVersion", int.Parse(version.ToString()));
        return json;
    }
}
