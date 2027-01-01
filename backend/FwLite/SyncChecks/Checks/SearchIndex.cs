using LcmCrdt.FullTextSearch;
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
        // Forms, glosses and definitions are indexed only in the writing systems that FwLite has. FLEx data can hold texts in others, which FwLite doesn't show.
        var vernacular = shown.WritingSystems.Vernacular.Where(ws => !ws.IsAudio).Select(ws => ws.WsId).ToHashSet();
        var analysis = shown.WritingSystems.Analysis.Where(ws => !ws.IsAudio).Select(ws => ws.WsId).ToHashSet();
        foreach (var entry in shown.Entries)
        {
            if (indexed[entry.Id].ToArray() is not [var row])
            {
                findings.Add(new(FindingKind.SearchIndexDiffers, "Entry (not once)"));
                continue;
            }
            Check(nameof(Entry.LexemeForm), entry.LexemeForm.Values.Where(v => vernacular.Contains(v.Key)).Select(v => v.Value));
            Check(nameof(Entry.CitationForm), entry.CitationForm.Values.Where(v => vernacular.Contains(v.Key)).Select(v => v.Value));
            Check(nameof(Sense.Gloss), entry.Senses.SelectMany(s => s.Gloss.Values).Where(v => analysis.Contains(v.Key)).Select(v => v.Value));
            Check(nameof(Sense.Definition), entry.Senses.SelectMany(s => s.Definition).Where(v => analysis.Contains(v.Key)).Select(v => v.Value.GetPlainText()));
            // these are indexed in every writing system, but not the addresses of recordings
            var examples = entry.Senses.SelectMany(s => s.ExampleSentences).ToArray();
            Check(nameof(EntrySearchRecord.Example), examples.SelectMany(e => Plain(e.Sentence)));
            Check(nameof(EntrySearchRecord.Translation), examples.SelectMany(e => e.Translations).SelectMany(t => Plain(t.Text)));
            Check(nameof(EntrySearchRecord.Note), Plain(entry.Note));
            IEnumerable<IHasCustomFields> objects = [entry, .. entry.Senses, .. examples];
            Check(nameof(EntrySearchRecord.CustomFields), objects.SelectMany(o => o.CustomFields?.Texts.Values ?? Enumerable.Empty<RichMultiString>()).SelectMany(Plain));

            void Check(string column, IEnumerable<string> texts)
            {
                var stored = row[column]!.ToString().Normalize();
                if (!texts.All(text => stored.Contains(text.Normalize()))) findings.Add(new(FindingKind.SearchIndexDiffers, $"Entry.{column}"));
            }
        }
        var extra = indexed.Count - shown.Entries.Length;
        if (extra > 0) findings.Add(new(FindingKind.SearchIndexDiffers, "Entry (extra)", extra));
        return Finding.Sum(findings);

        static IEnumerable<string> Plain(RichMultiString texts) => texts.Where(t => !t.Key.IsAudio).Select(t => t.Value.GetPlainText());
    }
}
