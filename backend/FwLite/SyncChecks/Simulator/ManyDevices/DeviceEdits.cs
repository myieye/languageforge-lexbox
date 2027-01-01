using MiniLcm.Models;
using MiniLcm.SyncHelpers;
using SyncChecks.Upgrade;

namespace SyncChecks.Simulator.ManyDevices;

/// <summary>Edits that users make between the real ones. One whose object isn't on the device any more, or not yet, does nothing.</summary>
public static class DeviceEdits
{
    public static readonly string[] Kinds =
        ["gloss", "form", "form", "form", "note", "new-sense", "first", "move", "delete-sense", "delete-entry", "domain", "part-of-speech", "component", "component", "remove-component", "variant", "variant", "remove-variant", "example", "publication", "restore-form"];

    /// <param name="words">The kind, and the start of the ids of a sense or entry and of another entry</param>
    /// <param name="number">Makes the texts and new ids, so that a plan does the same each time</param>
    /// <param name="database">To look up the ids, because the API would have to read all entries for that</param>
    public static async Task Make(IMiniLcmApi api, string database, string[] words, int number)
    {
        var entry = await Find(words[1]);
        var other = await Find(words[2]);
        if (entry is null) return;
        var sense = entry.Senses.FirstOrDefault(s => Is(s.Id, words[1])) ?? entry.Senses.FirstOrDefault();
        var writingSystems = await api.GetWritingSystems();
        var vernacular = writingSystems.Vernacular.First(ws => !ws.IsAudio).WsId;
        var analysis = writingSystems.Analysis.First(ws => !ws.IsAudio).WsId;
        var id = new Guid(number, 1, 1, [0, 0, 0, 0, 0, 0, 0, 1]);
        switch (words[0])
        {
            case "gloss" when sense is not null: await Change(after => after.Senses.Single(s => s.Id == sense.Id).Gloss[analysis] = $"gloss {number}"); break;
            // Only three, so that many words are homographs: numbering them changes words that the commit itself doesn't name
            case "form": await Change(after => after.LexemeForm[vernacular] = $"form {number % 3}"); break;
            // The same form as another word has, for the homograph numbers
            case "restore-form" when other is not null: await Change(after => after.LexemeForm = other.LexemeForm.Copy()); break;
            case "note": await Change(after => after.Note[analysis] = new RichString($"note {number}", analysis)); break;
            case "new-sense": await api.CreateSense(entry.Id, new Sense { Id = id, EntryId = entry.Id, Gloss = { [analysis] = $"new {number}" } }); break;
            case "first" when entry.Senses.Count > 1:
                await api.MoveSense(entry.Id, entry.Senses[^1].Id, new BetweenPosition(null, entry.Senses[0].Id));
                break;
            case "move" when sense is not null && other is not null && other.Id != entry.Id:
                await api.MoveSense(other.Id, sense.Id, new BetweenPosition(other.Senses.LastOrDefault()?.Id, null), MoveKind.Reparent);
                break;
            case "delete-sense" when sense is not null: await api.DeleteSense(entry.Id, sense.Id); break;
            case "delete-entry": await api.DeleteEntry(entry.Id, null); break;
            case "domain" when sense is not null:
                var domains = await api.GetSemanticDomains().OrderBy(d => d.Id).ToArrayAsync();
                if (domains.Length > 0 && domains[number % domains.Length] is var domain && sense.SemanticDomains.All(d => d.Id != domain.Id)) await api.AddSemanticDomainToSense(sense.Id, domain);
                break;
            case "part-of-speech" when sense is not null:
                var parts = await api.GetPartsOfSpeech().OrderBy(p => p.Id).ToArrayAsync();
                if (parts.Length > 0) await api.SetSensePartOfSpeech(sense.Id, parts[number % parts.Length].Id);
                break;
            case "component" when other is not null && other.Id != entry.Id && entry.Components.All(c => c.ComponentEntryId != other.Id) && !await IsPartOf(entry, other):
                await api.CreateComplexFormComponent(ComplexFormComponent.FromEntries(entry, other));
                break;
            case "variant" when other is not null && other.Id != entry.Id && entry.VariantOf.All(v => v.MainEntryId != other.Id) && !await IsPartOf(entry, other):
                await api.CreateVariant(Variant.FromEntries(entry, other));
                break;
            case "example" when sense is not null:
                await api.CreateExampleSentence(entry.Id, sense.Id, new ExampleSentence { Id = id, SenseId = sense.Id, Sentence = { [vernacular] = new RichString($"example {number}", vernacular) } });
                break;
            case "remove-component" when entry.Components.Count > 0: await api.DeleteComplexFormComponent(entry.Components[0]); break;
            case "remove-variant" when entry.VariantOf.Count > 0: await api.DeleteVariant(entry.VariantOf[0]); break;
            case "publication" when entry.PublishIn.Count > 0: await api.RemovePublication(entry.Id, entry.PublishIn[0].Id); break;
        }

        // The app refuses links that make a loop
        async Task<bool> IsPartOf(Entry part, Entry whole)
        {
            var seen = new HashSet<Guid>();
            var open = new Queue<Guid>([whole.Id]);
            while (open.TryDequeue(out var id))
            {
                if (id == part.Id) return true;
                if (seen.Add(id) && await api.GetEntry(id) is { } found)
                    foreach (var next in found.Components.Select(c => c.ComponentEntryId).Concat(found.VariantOf.Select(v => v.MainEntryId))) open.Enqueue(next);
            }
            return false;
        }

        Task Change(Action<Entry> change)
        {
            var after = entry.Copy();
            change(after);
            return api.UpdateEntry(entry, after);
        }

        async Task<Entry?> Find(string start)
        {
            var ids = await StoredHistory.ReadRows(database, $"SELECT Id FROM Entry WHERE Id LIKE '{start}%' UNION SELECT EntryId FROM Sense WHERE Id LIKE '{start}%' ORDER BY 1 LIMIT 1");
            return ids is [var row] ? await api.GetEntry(Guid.Parse(row["Id"]!.ToString())) : null;
        }

        static bool Is(Guid id, string start) => id.ToString("N").StartsWith(start);
    }
}
