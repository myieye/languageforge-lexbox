using System.Text.Json;
using SIL.Harmony.Core;

namespace LcmCrdt.Lab;

/// <summary>
/// Experiment, never to be merged. What Lexbox could refuse for a member whose work needs approval, using only
/// what it has: the type name and the JSON of each change.
/// </summary>
public static class LabServerRule
{
    private static readonly HashSet<string> AllowedWithoutApproval =
    [
        "LabSuggestChange", "LabReviseSuggestionChange",
        "CreateCommentThreadChange", "CreateUserCommentChange", "EditUserCommentChange"
    ];

    public static bool Accepts(ServerCommit commit, string userId, bool needsApproval)
    {
        if (!needsApproval) return true;
        return commit.ChangeEntities.All(entity =>
            entity.Change is { } change && AllowedWithoutApproval.Contains(change.Type)
            && (change.Type != "LabSuggestChange" || Text(change, "AuthorId") == userId));
    }

    private static string? Text(ServerJsonChange change, string name) =>
        change.ExtensionData?.TryGetValue(name, out var value) == true && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;
}
