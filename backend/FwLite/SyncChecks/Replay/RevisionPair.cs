namespace SyncChecks.Replay;

/// <summary>A commit in a FLEx project's history and the one before it, by Mercurial hash.</summary>
public record RevisionPair(string Before, string After)
{
    public string Scenario => $"replay/elawa-dev-flex/{After}";
}
