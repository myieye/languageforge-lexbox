using SyncChecks.RawFwData;

namespace SyncChecks.Replay;

/// <summary>A commit in a FLEx project's history and its first parent, by Mercurial hash.</summary>
/// <param name="Changes">What FLEx users changed, as named by <see cref="ChangeKinds"/></param>
public record RevisionPair(string Before, string After, IReadOnlyList<string> Changes)
{
    public string Scenario => ScenarioOf(After);

    public static string ScenarioOf(string commit) => $"replay/elawa-dev-flex/{commit}";

    /// <summary>The changes FwLite has to sync.</summary>
    public IEnumerable<string> SupportedChanges => Changes.Where(c => FwLiteSupport.Of(ChangeKinds.Subject(c)) == Support.Supported);
}
