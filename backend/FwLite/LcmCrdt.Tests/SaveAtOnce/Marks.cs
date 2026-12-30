using System.Text.RegularExpressions;
using Microsoft.Data.Sqlite;

namespace LcmCrdt.Tests.SaveAtOnce;

/// <summary>Texts that say which update they belong to, and how many of them there must be.</summary>
public static partial class Marks
{
    public record Stored(HashSet<int> Found, int Expected)
    {
        public bool IsWhole => Found.Count == Expected;
    }

    public static string Text(string update, int index, int count) => $"mark-{update}-{index}of{count}-";

    [GeneratedRegex(@"mark-(\w+)-(\d+)of(\d+)-")]
    private static partial Regex Pattern();

    /// <summary>What the stored changes contain of each update</summary>
    public static Dictionary<string, Stored> StoredIn(string dbPath)
    {
        var result = new Dictionary<string, Stored>();
        using var connection = new SqliteConnection($"Data Source={dbPath}");
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT json(Change) FROM ChangeEntities";
        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            foreach (Match match in Pattern().Matches(reader.GetString(0)))
            {
                var update = match.Groups[1].Value;
                if (!result.TryGetValue(update, out var stored)) result[update] = stored = new Stored([], int.Parse(match.Groups[3].Value));
                stored.Found.Add(int.Parse(match.Groups[2].Value));
            }
        }
        return result;
    }
}
