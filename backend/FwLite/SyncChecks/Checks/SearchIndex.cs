using LcmCrdt.FullTextSearch;
using MiniLcm;
using MiniLcm.Models;
using SyncChecks.Upgrade;

namespace SyncChecks.Checks;

/// <summary>Checks that a user can find every entry by what it shows, and by nothing else. The app fills the index as it writes entries, and never compares the two.</summary>
public static class SearchIndex
{
    public static async Task<IReadOnlyList<Finding>> FindDifferences(string database, ProjectSnapshot shown)
    {
        var findings = new List<Finding>();
        var indexed = (await StoredHistory.ReadRows(database, "SELECT * FROM EntrySearchRecord")).ToLookup(row => Guid.Parse(row["Id"]!.ToString()));
        // FLEx data can hold texts in writing systems that FwLite doesn't have. Forms, glosses and definitions in one of those must not be in the index:
        // FwLite doesn't show them, so nobody would see why the entry was found.
        var vernacular = shown.WritingSystems.Vernacular.Where(ws => !ws.IsAudio).Select(ws => ws.WsId).ToHashSet();
        var analysis = shown.WritingSystems.Analysis.Where(ws => !ws.IsAudio).Select(ws => ws.WsId).ToHashSet();
        foreach (var entry in shown.Entries)
        {
            if (indexed[entry.Id].ToArray() is not [var row])
            {
                findings.Add(new(FindingKind.SearchIndexDiffers, "Entry (not once)"));
                continue;
            }
            Check(nameof(Entry.LexemeForm), ' ', entry.LexemeForm.Values.Where(v => vernacular.Contains(v.Key)).Select(v => v.Value));
            Check(nameof(Entry.CitationForm), ' ', entry.CitationForm.Values.Where(v => vernacular.Contains(v.Key)).Select(v => v.Value));
            Check(nameof(Sense.Gloss), ' ', entry.Senses.SelectMany(s => s.Gloss.Values).Where(v => analysis.Contains(v.Key)).Select(v => v.Value));
            Check(nameof(Sense.Definition), '\n', entry.Senses.SelectMany(s => s.Definition).Where(v => analysis.Contains(v.Key)).Select(v => v.Value.GetPlainText()));
            // these are indexed in every writing system, but not the addresses of recordings
            var examples = entry.Senses.SelectMany(s => s.ExampleSentences).ToArray();
            Check(nameof(EntrySearchRecord.Example), '\n', examples.SelectMany(e => Plain(e.Sentence)));
            Check(nameof(EntrySearchRecord.Translation), '\n', examples.SelectMany(e => e.Translations).SelectMany(t => Plain(t.Text)));
            Check(nameof(EntrySearchRecord.Note), '\n', Plain(entry.Note));
            IEnumerable<IHasCustomFields> objects = [entry, .. entry.Senses, .. examples];
            Check(nameof(EntrySearchRecord.CustomFields), '\n', objects.SelectMany(o => o.CustomFields?.Texts.Values ?? Enumerable.Empty<RichMultiString>()).SelectMany(Plain));

            void Check(string column, char separator, IEnumerable<string> texts)
            {
                if (!IsSomeOrderOf([.. texts.Where(t => t.Length > 0).Select(t => t.Normalize())], separator, row[column]!.ToString().Normalize()))
                    findings.Add(new(FindingKind.SearchIndexDiffers, $"Entry.{column}"));
            }
        }
        var extra = indexed.Count - shown.Entries.Length;
        if (extra > 0) findings.Add(new(FindingKind.SearchIndexDiffers, "Entry (extra)", extra));
        return Finding.Sum(findings);

        static IEnumerable<string> Plain(RichMultiString texts) => texts.Where(t => !t.Key.IsAudio).Select(t => t.Value.GetPlainText());
    }

    /// <summary>
    /// Whether these are exactly the texts in a column: none is missing, and none is left that the entry no longer has. Their order is free, because the app keeps a record
    /// when only the order of senses or writing systems changes. No search result depends on that: the index only finds candidates, and each is then compared text by text.
    /// </summary>
    private static bool IsSomeOrderOf(string[] texts, char separator, string stored)
    {
        if (string.Join(separator, texts) == stored) return true;
        if (texts.Sum(t => t.Length) + Math.Max(0, texts.Length - 1) != stored.Length) return false;
        return Fits(texts.CountBy(t => t).ToDictionary(), 0);

        bool Fits(Dictionary<string, int> left, int at)
        {
            if (left.Values.All(count => count == 0)) return at == stored.Length + 1;
            foreach (var text in left.Where(t => t.Value > 0).Select(t => t.Key).ToArray())
            {
                var end = at + text.Length;
                if (end > stored.Length || (end < stored.Length && stored[end] != separator) || string.CompareOrdinal(stored, at, text, 0, text.Length) != 0) continue;
                left[text]--;
                if (Fits(left, end + 1)) return true;
                left[text]++;
            }
            return false;
        }
    }
}
