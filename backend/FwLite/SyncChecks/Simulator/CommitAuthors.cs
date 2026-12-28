using SIL.Harmony.Core;
using SyncChecks.Checks;

namespace SyncChecks.Simulator;

/// <summary>Checks who the history says made each edit. FW Lite shows that to its users, and nothing else depends on it, so nobody would notice.</summary>
public static class CommitAuthors
{
    public const string FieldWorks = "FieldWorks";

    /// <param name="authors">Who works on each device, by the id that its commits have</param>
    public static IEnumerable<Finding> Check(IEnumerable<ServerCommit> commits, IReadOnlyDictionary<Guid, string> authors)
    {
        var wrong = commits.Count(commit => authors.GetValueOrDefault(commit.ClientId) is not { } author || commit.Metadata.AuthorName != author);
        if (wrong > 0) yield return new Finding(FindingKind.WrongAuthor, "(commit)", wrong);
    }
}
