namespace SyncChecks.Replay;

/// <summary>Chooses which commits to replay from elawa-dev-flex.tsv, which <see cref="HistorySurvey"/> writes.</summary>
public static class ReplayPairs
{
    /// <summary>How many commits a normal run replays.</summary>
    public const int PairsPerRun = 25;

    /// <summary>Every commit in which FLEx users changed something FwLite supports, oldest first.</summary>
    public static IReadOnlyList<RevisionPair> All { get; } =
    [
        .. File.ReadLines(Path.Combine(AppContext.BaseDirectory, "Replay", "elawa-dev-flex.tsv"))
            .Select(line => line.Split('\t'))
            .Select(columns => new RevisionPair(columns[0], columns[1], columns[2].Split(", ")))
            .Where(pair => pair.SupportedChanges.Any()),
    ];

    /// <summary>
    /// The most varied commits: each time one with the rarest kind of change that isn't covered yet, and of those the one
    /// that covers the most other new kinds. Once every kind is covered, it starts over with the commits that are left.
    /// </summary>
    public static IReadOnlyList<RevisionPair> Varied { get; } = [.. ChooseVaried(All, PairsPerRun)];

    public static IEnumerable<RevisionPair> ChooseVaried(IEnumerable<RevisionPair> pairs, int count)
    {
        var left = pairs.ToList();
        var uncovered = new Dictionary<string, int>();
        for (; count > 0 && left.Count > 0; count--)
        {
            if (uncovered.Count == 0) uncovered = left.SelectMany(p => p.SupportedChanges).CountBy(c => c).ToDictionary();
            var rarest = uncovered.OrderBy(c => c.Value).ThenBy(c => c.Key, StringComparer.Ordinal).First().Key;
            var pair = left.Where(p => p.Changes.Contains(rarest)).MaxBy(p => p.SupportedChanges.Count(uncovered.ContainsKey))!;
            left.Remove(pair);
            foreach (var change in pair.SupportedChanges) uncovered.Remove(change);
            yield return pair;
        }
    }
}
