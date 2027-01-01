using SyncChecks.Checks;

namespace SyncChecks.Replay;

/// <summary>
/// What <see cref="ChainDetours.TurnRound"/> may find, in chain-back.tsv. Each line excuses one kind of finding about one object. So it holds for portions of any size, and nothing else is excused.
/// A finding that has no object is excused for a portion with the commit that brings it, up to that number.
/// </summary>
public static class ChainBackKnown
{
    private static readonly Lazy<Dictionary<(FindingKind, string, string), int>> Lines = new(() => File.ReadLines(Path.Combine(AppContext.BaseDirectory, "Replay", "chain-back.tsv"))
        .Where(line => line.Length > 0 && line[0] != '#').Select(line => line.Split('\t'))
        .ToDictionary(columns => (Enum.Parse<FindingKind>(columns[0]), columns[1], columns[2]), columns => columns is [_, _, _, var count] ? int.Parse(count) : 1));

    public static bool Explains(FindingKind kind, string subject, string objectId) => Lines.Value.ContainsKey((kind, subject, objectId));

    public static bool Explains(Finding finding, IEnumerable<string> commits) =>
        finding.Count <= commits.Sum(commit => Lines.Value.GetValueOrDefault((finding.Kind, finding.Subject, commit)));
}
