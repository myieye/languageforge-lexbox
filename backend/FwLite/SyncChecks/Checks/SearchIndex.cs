using MiniLcm;
using MiniLcm.Models;
using SyncChecks.Upgrade;

namespace SyncChecks.Checks;

/// <summary>Checks that a user can find every entry by what it shows. The app fills the index as it writes entries, and never compares the two.</summary>
public static class SearchIndex
{
    public static async Task<IReadOnlyList<Finding>> FindDifferences(string database, ProjectSnapshot shown)
    {
        var findings = new List<Finding>();
        var indexed = (await StoredHistory.ReadRows(database, "SELECT * FROM EntrySearchRecord")).ToLookup(row => Guid.Parse(row["Id"]!.ToString()));
        var audio = shown.WritingSystems.Vernacular.Where(ws => ws.IsAudio).Select(ws => ws.WsId).ToHashSet();
        foreach (var entry in shown.Entries)
        {
            if (indexed[entry.Id].ToArray() is not [var row])
            {
                findings.Add(new(FindingKind.SearchIndexDiffers, "Entry (not once)"));
                continue;
            }
            Check(nameof(Entry.LexemeForm), entry.LexemeForm.Values.Where(v => !audio.Contains(v.Key)).Select(v => v.Value));
            Check(nameof(Entry.CitationForm), entry.CitationForm.Values.Where(v => !audio.Contains(v.Key)).Select(v => v.Value));
            Check(nameof(Sense.Gloss), entry.Senses.SelectMany(s => s.Gloss.Values.Values));
            Check(nameof(Sense.Definition), entry.Senses.SelectMany(s => s.Definition.Values).Select(text => text.GetPlainText()));

            void Check(string column, IEnumerable<string> texts)
            {
                var stored = row[column]!.ToString().Normalize();
                if (!texts.All(text => stored.Contains(text.Normalize()))) findings.Add(new(FindingKind.SearchIndexDiffers, $"Entry.{column}"));
            }
        }
        var extra = indexed.Count - shown.Entries.Length;
        if (extra > 0) findings.Add(new(FindingKind.SearchIndexDiffers, "Entry (extra)", extra));
        return Finding.Sum(findings);
    }
}
