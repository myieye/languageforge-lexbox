using System.Text.Json;
using System.Text.Json.Nodes;
using MiniLcm.SyncHelpers;
using SIL.Harmony;

namespace LcmCrdt.Lab;

public enum LabApproveOutcome
{
    Applied,
    /// <summary>Something the suggestion changes has changed since it was written.</summary>
    Conflict,
    /// <summary>The entry is gone, or was never live because it is waiting itself.</summary>
    EntryNotLive,
    /// <summary>It links to an entry that isn't live.</summary>
    NeedsOtherEntry
}

public record LabApproveResult(LabApproveOutcome Outcome, string[] Paths);

/// <summary>
/// Experiment, never to be merged. Suggestions are kept beside the dictionary; approving one runs the diff
/// that saving an entry already uses, so the result is ordinary commits by the manager.
/// </summary>
public class LabReview(IMiniLcmApi api, DataModel dataModel, Guid clientId)
{
    public async Task<Guid> Suggest(Entry? before, Entry? after, string authorId)
    {
        var entryId = after?.Id ?? before!.Id;
        var id = Guid.NewGuid();
        await dataModel.AddChange(clientId, new LabSuggestChange(id, entryId, Serialize(before), Serialize(after), authorId));
        return id;
    }

    public Task Revise(Guid suggestionId, Entry? after) =>
        dataModel.AddChange(clientId, new LabReviseSuggestionChange(suggestionId, Serialize(after)));

    public Task Decline(Guid suggestionId, string manager) =>
        dataModel.AddChange(clientId, new LabDecideSuggestionChange(suggestionId, LabSuggestionStatus.Declined, manager));

    public async Task<LabSuggestion> Get(Guid suggestionId) =>
        await dataModel.GetLatest<LabSuggestion>(suggestionId) ?? throw new InvalidOperationException("No such suggestion");

    /// <param name="useSuggestion">apply it although the entry changed in the meantime</param>
    public async Task<LabApproveResult> Approve(Guid suggestionId, string manager, bool useSuggestion = false)
    {
        var suggestion = await Get(suggestionId);
        var (before, after) = (suggestion.Before, suggestion.After);
        var live = await api.GetEntry(suggestion.EntryId);

        if (before is not null && live is null)
            return new(LabApproveOutcome.EntryNotLive, []);

        var missing = new List<string>();
        foreach (var linkedId in LinkedEntries(after).Except(LinkedEntries(before)))
        {
            if (await api.GetEntry(linkedId) is null) missing.Add(linkedId.ToString());
        }
        if (missing.Count > 0) return new(LabApproveOutcome.NeedsOtherEntry, [.. missing]);

        // a new entry that is live already: another device approved it first
        var conflicts = before is null && live is null ? [] : Conflicts(before, after, live);
        if (conflicts.Length > 0 && !useSuggestion) return new(LabApproveOutcome.Conflict, conflicts);

        if (after is null) await api.DeleteEntry(suggestion.EntryId);
        else if (before is not null) await EntrySync.SyncFull(before, after, api);
        else if (live is null) await api.CreateEntry(after);

        await dataModel.AddChange(clientId, new LabDecideSuggestionChange(suggestionId, LabSuggestionStatus.Approved, manager));
        return new(LabApproveOutcome.Applied, conflicts);
    }

    /// <summary>Paths the suggestion changes that are no longer what its author saw, nor already what they want.</summary>
    public static string[] Conflicts(Entry? before, Entry? after, Entry? live)
    {
        var (was, wanted, now) = (Flatten(before), Flatten(after), Flatten(live));
        return was.Keys.Union(wanted.Keys)
            .Where(path => was.GetValueOrDefault(path) != wanted.GetValueOrDefault(path))
            .Where(path => IsConflict(path))
            .Order().ToArray();

        bool IsConflict(string path)
        {
            if (now.GetValueOrDefault(path) == wanted.GetValueOrDefault(path)) return false;
            if (now.GetValueOrDefault(path) != was.GetValueOrDefault(path)) return true;
            // adding something below a meaning or example that is gone
            return Parents(path).Any(parent => was.ContainsKey(parent) && !now.ContainsKey(parent));
        }
    }

    private static IEnumerable<string> Parents(string path)
    {
        for (var i = path.LastIndexOf('/'); i > 0; i = path.LastIndexOf('/', i - 1)) yield return path[..i];
    }

    private static IEnumerable<Guid> LinkedEntries(Entry? entry) =>
        entry is null ? [] : entry.Components.Select(c => c.ComponentEntryId)
            .Concat(entry.ComplexForms.Select(c => c.ComplexFormEntryId))
            .Where(id => id != entry.Id);

    private static string? Serialize(Entry? entry) => entry is null ? null : JsonSerializer.Serialize(entry);

    // computed or positional, so not something a person changed
    private static readonly HashSet<string> Ignored =
        ["Order", "Headword", "HomographNumber", "ComponentHeadword", "ComplexFormHeadword", "MaybeId", "DeletedAt"];

    /// <summary>One line per value, with list items named by their id instead of their position.</summary>
    private static Dictionary<string, string> Flatten(Entry? entry)
    {
        var values = new Dictionary<string, string>();
        if (entry is not null) Add("", JsonSerializer.SerializeToNode(entry));
        return values;

        void Add(string path, JsonNode? node)
        {
            switch (node)
            {
                case null: break;
                case JsonObject obj:
                    foreach (var (name, value) in obj)
                    {
                        if (!Ignored.Contains(name)) Add($"{path}/{name}", value);
                    }
                    break;
                case JsonArray array:
                    for (var i = 0; i < array.Count; i++)
                    {
                        var itemPath = $"{path}/{(array[i] as JsonObject)?["Id"]?.ToString() ?? i.ToString()}";
                        values[itemPath] = "exists";
                        Add(itemPath, array[i]);
                    }
                    break;
                default: values[path] = node.ToJsonString(); break;
            }
        }
    }
}
