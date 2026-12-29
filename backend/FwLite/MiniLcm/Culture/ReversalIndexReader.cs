using System.Globalization;
using System.Text;
using MiniLcm.Models;

namespace MiniLcm.Culture;

/// <summary>
/// The order, search and nesting of a reversal index, shared by all implementations of <see cref="IMiniLcmReadApi"/>.
/// </summary>
public static class ReversalIndexReader
{
    public readonly record struct Node(Guid Id, Guid? ParentId, MultiString Form);

    /// <summary>
    /// The top-level entries that match, or have a subentry that does, best match first and then alphabetically.
    /// Entries without text come last.
    /// </summary>
    /// <param name="nodes">Every entry of the index. An entry whose parent isn't among them counts as top-level.</param>
    public static Guid[] Find(IReadOnlyCollection<Node> nodes, WritingSystemId writingSystem, IComparer<string> comparer, string? query, bool matchDiacritics)
    {
        query = query?.Trim();
        var byId = nodes.ToDictionary(n => n.Id);
        var ranks = new Dictionary<Guid, int>();
        foreach (var node in nodes)
        {
            var rank = 0;
            if (!string.IsNullOrEmpty(query))
            {
                if (PickText(node.Form, writingSystem)?.Text is not { } text || MatchRank(text, query, matchDiacritics) is not { } match) continue;
                rank = match * 2;
            }

            var root = node;
            // the count only guards against a loop, which the storage should never have
            for (var i = 0; i < nodes.Count && root.ParentId is { } parentId && byId.TryGetValue(parentId, out var parent); i++) root = parent;
            // at equal rank, a match in the entry itself goes before one in a subentry
            if (root.Id != node.Id) rank++;
            if (!ranks.TryGetValue(root.Id, out var best) || rank < best) ranks[root.Id] = rank;
        }

        return [.. ranks
            .Select(r => (Id: r.Key, Rank: string.IsNullOrEmpty(query) ? 0 : r.Value, PickText(byId[r.Key].Form, writingSystem)?.Text))
            .OrderBy(r => r.Rank)
            .ThenBy(r => r.Text is null)
            .ThenBy(r => r.Text ?? string.Empty, comparer)
            .ThenBy(r => r.Id)
            .Select(r => r.Id)];
    }

    /// <summary>The rows for these entries, in the given order and with all their subentries. Leaves out ids that aren't found.</summary>
    /// <param name="entries">The entries themselves and everything below them</param>
    public static ReversalIndexRow[] ToRows(IEnumerable<Guid> ids, IReadOnlyCollection<ReversalEntry> entries, IReadOnlyDictionary<Guid, ReversalWord> wordsBySense, WritingSystemId writingSystem)
    {
        var byId = entries.DistinctBy(e => e.Id).ToDictionary(e => e.Id);
        var byParent = byId.Values.ToLookup(e => e.ParentId);
        var path = new HashSet<Guid>();
        return [.. ids.Where(byId.ContainsKey).Select(id => ToRow(byId[id]))];

        ReversalIndexRow ToRow(ReversalEntry entry)
        {
            path.Add(entry.Id);
            var text = PickText(entry.Form, writingSystem);
            var row = new ReversalIndexRow
            {
                Id = entry.Id,
                Text = text?.Text,
                TextWritingSystem = text?.WritingSystem == writingSystem ? null : text?.WritingSystem,
                Words = [.. entry.SenseIds.Where(wordsBySense.ContainsKey).Select(id => wordsBySense[id])],
                Subentries = [.. byParent[entry.Id].Where(e => !path.Contains(e.Id)).OrderBy(e => e.Order).ThenBy(e => e.Id).Select(ToRow)],
            };
            path.Remove(entry.Id);
            return row;
        }
    }

    private static (string Text, WritingSystemId WritingSystem)? PickText(MultiString form, WritingSystemId writingSystem)
    {
        if (form.Values.TryGetValue(writingSystem, out var text) && !string.IsNullOrWhiteSpace(text)) return (text, writingSystem);
        var other = form.Values.Where(f => !f.Key.IsAudio && !string.IsNullOrWhiteSpace(f.Value))
            .OrderBy(f => f.Key.Code, StringComparer.Ordinal).FirstOrDefault();
        return other.Value is null ? null : (other.Value, other.Key);
    }

    /// <summary>0 the whole text, 1 its start, 2 the start of a word in it, 3 elsewhere, null no match</summary>
    private static int? MatchRank(string text, string query, bool matchDiacritics)
    {
        var compareInfo = CultureInfo.InvariantCulture.CompareInfo;
        var options = StringExtensions.DiacriticMatchOptions(matchDiacritics);
        int? rank = null;
        for (var start = 0; start < text.Length; start++)
        {
            var index = compareInfo.IndexOf(text.AsSpan(start), query, options, out var length);
            if (index < 0) break;
            start += index;
            if (start == 0) return length == text.Length ? 0 : 1;
            Rune.DecodeLastFromUtf16(text.AsSpan(0, start), out var previous, out _);
            if (!Rune.IsLetterOrDigit(previous) && Rune.GetUnicodeCategory(previous) is not (UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark)) return 2;
            rank = 3;
        }
        return rank;
    }
}
