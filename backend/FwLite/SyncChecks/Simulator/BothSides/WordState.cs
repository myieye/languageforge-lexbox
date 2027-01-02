using MiniLcm;
using MiniLcm.Media;
using MiniLcm.Models;

namespace SyncChecks.Simulator.BothSides;

/// <summary>
/// The words of one case as FwLite's model has them, taken apart into values. An object is a value too: its name, with where it is.
/// "S0" is a meaning, "S0.gloss.en" one of its values, "S0@" the word or meaning it is in, and "M&lt;K" the link to a component.
/// </summary>
/// <param name="Lists">The meanings of each word, and the examples and pictures of each meaning, in order</param>
public record WordState(Dictionary<string, string> Values, Dictionary<string, string[]> Lists)
{
    public string? this[string key] => Values.GetValueOrDefault(key);

    /// <summary>"S0" in "S0.gloss.en"</summary>
    public static string ObjectOf(string key) => key.Split('.', '@', '^')[0];

    public static bool IsObject(string key) => ObjectOf(key) == key;

    /// <summary>What an object is in, from the inside out</summary>
    public IEnumerable<string> OwnersOf(string name)
    {
        for (var owner = this[name + "^"] ?? this[name + "@"]; owner is not null; owner = this[owner + "^"] ?? this[owner + "@"]) yield return owner;
    }

    /// <summary>In FwLite a subsense keeps the id of a parent that is deleted. For what its user did, that is a meaning without a parent.</summary>
    public WordState WithoutAbsentParents() => this with { Values = Values.Where(value => !value.Key.EndsWith('^') || Values.ContainsKey(value.Value)).ToDictionary() };

    /// <param name="files">What is in the pictures and recordings, by their <see cref="MediaUri"/>. The words have that instead of the uri, which isn't the same everywhere.</param>
    public static Dictionary<int, WordState> ReadAll(ProjectSnapshot project, IReadOnlyDictionary<string, string> files, IReadOnlyDictionary<Guid, string> reversalNames)
    {
        var states = new Dictionary<int, WordState>();
        // What liblcm or Chorus gave an id of their own belongs to the word it is in
        foreach (var entry in project.Entries)
        {
            if (SharedWord.Parse(entry.Id) is not { } word)
            {
                // A copy that got an id of its own
                if (entry.LexemeForm["seh"].Split(' ') is [var number, "main" or "other" or "component" or "variant" or "allomorph", ..] && int.TryParse(number, out var copied))
                    Of(copied).AddWord(entry, "new word with " + string.Join("+", entry.Senses.Select(sense => NameOrCopy(sense.Id, sense.Gloss["en"]))), files);
                continue;
            }
            Of(word.Case).AddWord(entry, word.Part.ToString(), files);
        }
        foreach (var entry in project.ReversalEntries ?? [])
        {
            if (entry.Form["en"].Split(' ') is not [var number, ..] || !int.TryParse(number, out var word)) continue;
            var name = "R " + reversalNames.GetValueOrDefault(entry.Id, "copy of " + entry.Form["en"]);
            var state = Of(word);
            state.Add(name, "here");
            state.Add($"{name}.form", entry.Form["en"]);
            foreach (var sense in entry.SenseIds) state.Add($"{name}.sense.{Name(sense)}", "yes");
        }
        return states;

        WordState Of(int word) => states.TryGetValue(word, out var state) ? state : states[word] = new([], []);
    }

    // Two of the same are a finding, and mustn't hide each other
    private void Add(string key, string? value)
    {
        if (string.IsNullOrEmpty(value)) return;
        while (!Values.TryAdd(key, value)) key += " (doubled)";
    }

    private static string Name(Guid? id) => id is null ? "" : SharedWord.Parse(id.Value) is { } known ? known.Part.ToString() : "unknown";

    private void AddWord(Entry entry, string name, IReadOnlyDictionary<string, string> files)
    {
        Add(name, "here");
        foreach (var (ws, text) in entry.LexemeForm.Values) Add($"{name}.lexeme.{ws.Code}", TextOrFile(text));
        foreach (var (ws, text) in entry.CitationForm.Values) Add($"{name}.citation.{ws.Code}", TextOrFile(text));
        foreach (var (ws, text) in entry.LiteralMeaning) Add($"{name}.literal.{ws.Code}", text.GetPlainText());
        foreach (var (ws, text) in entry.Note) Add($"{name}.note.{ws.Code}", text.GetPlainText());
        foreach (var (ws, text) in entry.CustomFields?.Texts.GetValueOrDefault(FinalState.CustomFieldId) ?? []) Add($"{name}.custom.{ws.Code}", text.GetPlainText());
        foreach (var publication in entry.PublishIn) Add($"{name}.publication.{publication.Id}", "yes");
        foreach (var type in entry.ComplexFormTypes) Add($"{name}.type.{type.Id}", "yes");
        foreach (var component in entry.Components) Add($"{name}<{Name(component.ComponentEntryId)}{Name(component.ComponentSenseId)}", "here");
        foreach (var variant in entry.VariantOf)
        {
            var link = $"{name}~{Name(variant.MainEntryId)}{Name(variant.MainSenseId)}";
            Add(link, "here");
            foreach (var type in variant.Types) Add($"{link}.type.{type.Id}", "yes");
            foreach (var (ws, text) in variant.Comment) Add($"{link}.comment.{ws.Code}", text.GetPlainText());
        }
        Lists[name] = [.. entry.Senses.Select(sense => NameOrCopy(sense.Id, sense.Gloss["en"]))];
        foreach (var sense in entry.Senses) AddSense(sense, name, TextOrFile);

        string TextOrFile(string text) => text.StartsWith($"{MediaUri.Scheme}:") ? files.GetValueOrDefault(text, "no file") : text;
    }

    private void AddSense(Sense sense, string word, Func<string, string> textOrFile)
    {
        var name = NameOrCopy(sense.Id, sense.Gloss["en"]);
        Add(name, "here");
        Add($"{name}@", word);
        Add($"{name}^", Name(sense.ParentSenseId));
        foreach (var (ws, text) in sense.Gloss.Values) Add($"{name}.gloss.{ws.Code}", text);
        foreach (var (ws, text) in sense.Definition) Add($"{name}.definition.{ws.Code}", text.GetPlainText());
        Add($"{name}.pos", sense.PartOfSpeechId?.ToString());
        foreach (var domain in sense.SemanticDomains) Add($"{name}.domain.{domain.Id}", "yes");
        Lists[$"{name} pictures"] = [.. sense.Pictures.Select(picture => NameOrCopy(picture.Id, picture.Caption["en"].GetPlainText()))];
        foreach (var picture in sense.Pictures)
        {
            var pictureName = NameOrCopy(picture.Id, picture.Caption["en"].GetPlainText());
            Add(pictureName, "here");
            Add($"{pictureName}@", name);
            Add($"{pictureName}.file", textOrFile(picture.MediaUri.ToString()));
            foreach (var (ws, text) in picture.Caption) Add($"{pictureName}.caption.{ws.Code}", text.GetPlainText());
        }
        Lists[name] = [.. sense.ExampleSentences.Select(example => NameOrCopy(example.Id, example.Sentence["seh"].GetPlainText()))];
        foreach (var example in sense.ExampleSentences)
        {
            var exampleName = NameOrCopy(example.Id, example.Sentence["seh"].GetPlainText());
            Add(exampleName, "here");
            Add($"{exampleName}@", name);
            foreach (var (ws, text) in example.Sentence) Add($"{exampleName}.sentence.{ws.Code}", textOrFile(text.GetPlainText()));
            foreach (var translation in example.Translations)
                foreach (var (ws, text) in translation.Text) Add($"{exampleName}.{NameOrCopy(translation.Id, "translation")}.{ws.Code}", text.GetPlainText());
        }
    }

    private static string NameOrCopy(Guid id, string text) => SharedWord.Parse(id) is { } known ? known.Part.ToString() : $"copy of {text}".Replace('.', ' ');
}
