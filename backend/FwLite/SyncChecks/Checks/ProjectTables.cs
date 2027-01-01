using System.Text;
using Microsoft.Data.Sqlite;

namespace SyncChecks.Checks;

/// <summary>
/// Everything a device stores of a project, table by table. Two devices that have the same commits must have the same rows, however the commits arrived.
/// A new table or column is compared without a change here.
/// </summary>
public sealed class ProjectTables
{
    /// <summary>What belongs to one device only</summary>
    private static readonly IReadOnlyDictionary<string, string> Local = new Dictionary<string, string>
    {
        ["ProjectData"] = "Names this device and its user",
        ["LocalState"] = "Harmony's notes about this database",
        ["LocalResource"] = "Files on this device",
        ["UnreadComments"] = "What this user has read",
        ["EntrySearchRow"] = "Where in the search index an entry is. The index itself is compared.",
        ["__EFMigrationsHistory"] = "The order of the updates of this database",
        ["__EFMigrationsLock"] = "Used while the database is updated",
    };

    /// <summary>Random in each database: the snapshot itself is compared, by its object and commit.</summary>
    private const string SnapshotId = "SnapshotId";

    private const string Snapshots = "Snapshots";
    private const string NewestSnapshots = "Snapshots, the newest of each object";

    private readonly Dictionary<string, Dictionary<string, UInt128>> _rows = [];

    private ProjectTables() { }

    public static async Task<ProjectTables> Read(string database)
    {
        var tables = new ProjectTables();
        await using var connection = new SqliteConnection($"Data Source={database};Mode=ReadOnly;Pooling=False");
        await connection.OpenAsync();
        var names = new List<string>();
        await using (var list = connection.CreateCommand())
        {
            // The tables behind the search index have rows that depend on the order of writing
            list.CommandText = """
                SELECT name FROM sqlite_master t WHERE type = 'table' AND name NOT LIKE 'sqlite~_%' ESCAPE '~'
                AND NOT EXISTS (SELECT 1 FROM sqlite_master v WHERE v.sql LIKE 'CREATE VIRTUAL TABLE%' AND t.name LIKE replace(v.name, '_', '~_') || '~_%' ESCAPE '~')
                """;
            await using var reader = await list.ExecuteReaderAsync();
            while (await reader.ReadAsync()) names.Add(reader.GetString(0));
        }
        foreach (var name in names.Where(name => !Local.ContainsKey(name))) tables._rows[name] = await ReadTable(connection, name);
        tables._rows[NewestSnapshots] = await ReadTable(connection, NewestSnapshots);
        return tables;
    }

    private static async Task<Dictionary<string, UInt128>> ReadTable(SqliteConnection connection, string table)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = table switch
        {
            Snapshots => "SELECT s.EntityId || ' at ' || s.CommitId AS Key, s.TypeName, s.EntityIsDeleted, s.IsRoot, json(s.Entity) AS Entity, s.\"References\" FROM Snapshots s",
            NewestSnapshots => """
                SELECT EntityId AS Key, CommitId, max(printf('%s %010d %s', c.DateTime, c.Counter, c.Id)) AS Newest
                FROM Snapshots s JOIN Commits c ON c.Id = s.CommitId GROUP BY EntityId
                """,
            "ChangeEntities" => "SELECT CommitId || ' ' || \"Index\" AS Key, * FROM ChangeEntities",
            "ReversalEntrySense" => "SELECT SenseId || ' ' || ReversalEntryId AS Key FROM ReversalEntrySense",
            _ => $"SELECT Id AS Key, * FROM \"{table}\"",
        };
        await using var reader = await command.ExecuteReaderAsync();
        var columns = Enumerable.Range(1, reader.FieldCount - 1)
            // A checkpoint only says which snapshots this device keeps
            .Where(i => reader.GetName(i) is not (SnapshotId or "IsSnapshotCheckpoint")).ToArray();
        var rows = new Dictionary<string, UInt128>();
        while (await reader.ReadAsync())
        {
            var text = new StringBuilder();
            foreach (var i in columns)
            {
                var value = reader.GetValue(i) is byte[] bytes ? Convert.ToHexString(bytes) : Convert.ToString(reader.GetValue(i), System.Globalization.CultureInfo.InvariantCulture)!;
                // The index is meant to keep a record when only the order of writing systems changes, because no search looks at the order of the texts in it
                if (table == "EntrySearchRecord") value = string.Join(' ', value.Split(' ', '\n').Order(StringComparer.Ordinal));
                text.Append(reader.GetName(i)).Append('\u001f').Append(value).Append('\u001e');
            }
            var hash = System.IO.Hashing.XxHash128.HashToUInt128(Encoding.UTF8.GetBytes(text.ToString()));
            if (!rows.TryAdd(reader.GetString(0), hash)) rows[$"{reader.GetString(0)} (twice)"] = hash;
        }
        return rows;
    }

    /// <summary>The differences by table. Each is an id, a commit or both, and no project text.</summary>
    public IEnumerable<(string Table, string Key)> DifferencesFrom(ProjectTables other)
    {
        foreach (var table in _rows.Keys.Union(other._rows.Keys))
        {
            var (x, y) = (_rows.GetValueOrDefault(table, []), other._rows.GetValueOrDefault(table, []));
            // Which older snapshots a device keeps depends on how the commits arrived. Those that both have must be the same.
            foreach (var key in x.Keys.Union(y.Keys))
            {
                var both = x.TryGetValue(key, out var a) & y.TryGetValue(key, out var b);
                if (both ? a != b : table != Snapshots) yield return (both ? table : $"{table} (on one side only)", key);
            }
        }
    }

    public IReadOnlyList<Finding> Compare(FindingKind kind, ProjectTables other, List<string>? details = null)
    {
        var differences = DifferencesFrom(other).ToArray();
        details?.AddRange(differences.Take(20).Select(d => $"{d.Table}: {d.Key}"));
        return [.. differences.CountBy(d => d.Table).Select(d => new Finding(kind, $"Table {d.Key}", d.Value))];
    }
}
