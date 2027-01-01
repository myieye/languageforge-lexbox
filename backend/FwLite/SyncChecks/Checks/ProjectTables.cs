using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Data.Sqlite;
using SIL.Harmony.Config;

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

    /// <summary>Made from the other columns of the record, which <see cref="SearchIndex"/> checks text by text. Here they can only be compared without the order of their words.</summary>
    private static readonly string[] DerivedSearchColumns = ["Headword", "FoldedCore", "FoldedExtra"];

    private readonly Dictionary<string, Dictionary<string, UInt128>> _rows = [];

    /// <summary>The commits by the order that they apply in, and whether a replay may start after one</summary>
    private readonly Dictionary<string, (int Place, bool IsCheckpoint)> _commits = [];

    private ProjectTables() { }

    /// <param name="times">If the commits in this database got other times than they have elsewhere: the real time and counter of each of those.</param>
    public static async Task<ProjectTables> Read(string database, IReadOnlyDictionary<DateTime, (DateTime Time, long Counter)>? times = null)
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
        foreach (var name in names.Where(name => !Local.ContainsKey(name))) tables._rows[name] = await ReadTable(connection, name, times);
        tables._rows[NewestSnapshots] = await ReadTable(connection, NewestSnapshots, times);
        await using var order = connection.CreateCommand();
        order.CommandText = "SELECT Id, IsSnapshotCheckpoint FROM Commits ORDER BY DateTime, Counter, Id";
        await using var commits = await order.ExecuteReaderAsync();
        while (await commits.ReadAsync()) tables._commits.Add(commits.GetString(0), (tables._commits.Count, commits.GetBoolean(1)));
        return tables;
    }

    private static async Task<Dictionary<string, UInt128>> ReadTable(SqliteConnection connection, string table, IReadOnlyDictionary<DateTime, (DateTime Time, long Counter)>? times)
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
            "EntrySearchRecord" => $"SELECT Id AS Key, {string.Join(", ", DerivedSearchColumns)} FROM EntrySearchRecord",
            _ => $"SELECT Id AS Key, * FROM \"{table}\"",
        };
        await using var reader = await command.ExecuteReaderAsync();
        var columns = Enumerable.Range(1, reader.FieldCount - 1)
            // A checkpoint only says which snapshots this device keeps. The one with the order key of a snapshot is for the query alone.
            .Where(i => reader.GetName(i) is not (SnapshotId or "IsSnapshotCheckpoint" or "Newest")).ToArray();
        var rows = new Dictionary<string, UInt128>();
        while (await reader.ReadAsync())
        {
            var text = new StringBuilder();
            foreach (var i in columns)
            {
                var value = reader.GetValue(i) is byte[] bytes ? Convert.ToHexString(bytes) : Convert.ToString(reader.GetValue(i), CultureInfo.InvariantCulture)!;
                if (table == "EntrySearchRecord") value = string.Join(' ', value.Split(' ', '\n').Order(StringComparer.Ordinal));
                if (times is not null)
                {
                    if (table == "Commits" && reader.GetName(i) == "Counter") value = times.TryGetValue(ToTime(reader.GetString(reader.GetOrdinal("DateTime"))), out var real) ? real.Counter.ToString(CultureInfo.InvariantCulture) : value;
                    else value = AnyTime.Replace(value, m => times.TryGetValue(ToTime(m.Value), out var real) ? real.Time.ToString($"yyyy-MM-dd{m.Value[10]}HH:mm:ss.FFFFFFF", CultureInfo.InvariantCulture) : m.Value);
                }
                text.Append(reader.GetName(i)).Append('\u001f').Append(value).Append('\u001e');
            }
            var hash = System.IO.Hashing.XxHash128.HashToUInt128(Encoding.UTF8.GetBytes(text.ToString()));
            if (!rows.TryAdd(reader.GetString(0), hash)) rows[$"{reader.GetString(0)} (twice)"] = hash;
        }
        return rows;

        static DateTime ToTime(string text) => DateTime.Parse(text, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal);
    }

    private static readonly Regex AnyTime = new(@"\b\d{4}-\d\d-\d\d[ T]\d\d:\d\d:\d\d(\.\d+)?");

    /// <summary>The differences by table. Each is an id, a commit or both, and no project text.</summary>
    /// <param name="expected">Of a device that keeps every snapshot, <see cref="KeepEverySnapshot"/></param>
    public IEnumerable<(string Table, string Key)> DifferencesFrom(ProjectTables expected)
    {
        foreach (var table in _rows.Keys.Union(expected._rows.Keys))
        {
            var (x, y) = (_rows.GetValueOrDefault(table, []), expected._rows.GetValueOrDefault(table, []));
            foreach (var key in x.Keys.Union(y.Keys))
            {
                var both = x.TryGetValue(key, out var a) & y.TryGetValue(key, out var b);
                // Which older snapshots a device keeps depends on how the commits arrived, so it may lack some, see below. What it has must be right.
                if (both ? a != b : table != Snapshots || x.ContainsKey(key)) yield return (both ? table : $"{table} (on one side only)", key);
            }
        }
        // A commit that arrives late is replayed from the last checkpoint before it. So at each checkpoint the device has to have the snapshot of every object that was the newest one then.
        var checkpoints = _commits.Values.Where(c => c.IsCheckpoint).Select(c => c.Place).Order().ToArray();
        var kept = _rows[Snapshots];
        foreach (var ofObject in expected._rows[Snapshots].Keys.Select(key => key.Split(" at ")).GroupBy(key => key[0], key => key[1]))
        {
            var commits = ofObject.Where(_commits.ContainsKey).OrderBy(id => _commits[id].Place).ToArray();
            foreach (var (i, commit) in commits.Index())
            {
                if (kept.ContainsKey($"{ofObject.Key} at {commit}")) continue;
                var next = Array.BinarySearch(checkpoints, _commits[commit].Place) is var found && found < 0 ? ~found : found;
                if (next < checkpoints.Length && (i == commits.Length - 1 || checkpoints[next] < _commits[commits[i + 1]].Place)) yield return ($"{Snapshots} (missing at a checkpoint)", $"{ofObject.Key} at {commit}");
            }
        }
    }

    /// <summary>For the device that others are compared with</summary>
    public static void KeepEverySnapshot(HarmonyConfig config) => config.MaxChangesBetweenSnapshotCheckpoints = 1;

    /// <inheritdoc cref="DifferencesFrom"/>
    public IReadOnlyList<Finding> CompareWith(ProjectTables expected, FindingKind kind, List<string>? details = null)
    {
        var differences = DifferencesFrom(expected).ToArray();
        details?.AddRange(differences.Take(20).Select(d => $"{d.Table}: {d.Key}"));
        return [.. differences.CountBy(d => d.Table).Select(d => new Finding(kind, $"Table {d.Key}", d.Value))];
    }
}
