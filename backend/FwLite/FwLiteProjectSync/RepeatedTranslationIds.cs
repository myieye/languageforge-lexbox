using MiniLcm;
using MiniLcm.Models;

namespace FwLiteProjectSync;

/// <summary>
/// A translation can be in two examples of the CRDT, for example when someone restores an example whose translation is in another one by now.
/// FieldWorks can have an object only once, so it would take it from one example to give it to the other.
/// </summary>
internal static class RepeatedTranslationIds
{
    /// <summary>The example that has it in FieldWorks keeps the id, and the others get a new one.</summary>
    public static async Task<int> Replace(Entry[] fwData, Entry[] crdt, IMiniLcmApi crdtApi)
    {
        var repeated = Translations(crdt).GroupBy(t => t.Translation.Id).Where(g => g.Key != Guid.Empty && g.Count() > 1).ToArray();
        if (repeated.Length == 0) return 0;

        var changes = 0;
        var owners = Translations(fwData).ToLookup(t => t.Translation.Id, t => t.Example.Id);
        foreach (var translations in repeated)
        {
            var kept = translations.FirstOrDefault(t => owners[translations.Key].Contains(t.Example.Id), translations.First());
            foreach (var (entry, sense, example, translation) in translations.Where(t => t != kept))
            {
                translation.Id = Guid.NewGuid();
                await crdtApi.AddTranslation(entry.Id, sense.Id, example.Id, translation);
                await crdtApi.RemoveTranslation(entry.Id, sense.Id, example.Id, translations.Key);
                changes++;
            }
        }
        return changes;
    }

    private static IEnumerable<(Entry Entry, Sense Sense, ExampleSentence Example, Translation Translation)> Translations(Entry[] entries) =>
        from entry in entries
        from sense in entry.Senses
        from example in sense.ExampleSentences
        from translation in example.Translations
        select (entry, sense, example, translation);
}
