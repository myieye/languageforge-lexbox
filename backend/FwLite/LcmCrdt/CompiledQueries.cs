using System.Collections.Concurrent;
using LinqToDB.Internal.Linq;

namespace LcmCrdt;

/// <summary>
/// linq2db keeps compiled queries for the whole process, and separately for each database file. Once it has 10,000, it keeps those that
/// were used often, for up to a day, and drops new ones at once. A project opened after that compiles the same query thousands of times.
/// </summary>
internal static class CompiledQueries
{
    /// <summary>A synced project leaves about 20 queries, one that is used in the app more</summary>
    internal static int MaxProjects { get; set; } = 200;

    private static readonly ConcurrentDictionary<string, byte> Projects = [];

    /// <summary>Forgets the queries of all projects when there are too many. Those still in use compile theirs once more.</summary>
    public static void MakeRoomFor(CrdtProject project)
    {
        if (!Projects.TryAdd(project.DbPath, default) || Projects.Count <= MaxProjects) return;
        Projects.Clear();
        Projects.TryAdd(project.DbPath, default);
        Query.ClearCaches();
    }
}
