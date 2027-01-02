using System.Text;
using MiniLcm.Models;
using SyncChecks.Checks;
using SyncChecks.RawFwData;

namespace SyncChecks.Simulator;

/// <summary>
/// Reads what one place holds into the form the oracle compares: all entries, senses and example sentences, and the values that scenarios edit.
/// FLEx projects are read from the raw files, so the two readers have no code in common.
/// </summary>
public static class FinalState
{
    public const string LexemeForm = nameof(LexemeForm);
    public const string CitationForm = nameof(CitationForm);
    public const string Gloss = nameof(Gloss);
    public const string Definition = nameof(Definition);
    public const string PartOfSpeech = nameof(PartOfSpeech);
    public const string Example = nameof(Example);
    /// <summary>Each domain of a sense counts as a value of its own, because two people can add one each. Its id takes the place of the writing system.</summary>
    public const string SemanticDomains = nameof(SemanticDomains);
    public const string Added = "added";
    /// <summary>The text of entries that the known entries' custom field has, called as in the files</summary>
    public const string CustomText = "Custom:Singular";
    public static readonly Guid CustomFieldId = CustomFieldDefinition.MakeId(CustomFieldClass.Entry, CustomFieldType.SingleText, "Singular");

    public static PlaceState Read(RawProject files)
    {
        var state = new Builder();
        foreach (var entry in files.All("LexEntry"))
        {
            var name = Name(entry);
            state.Objects.Add(name);
            foreach (var form in files.Owned(entry, LexemeForm)) AddTexts(name, LexemeForm, form, "Form");
            AddTexts(name, CitationForm, entry, CitationForm);
            AddTexts(name, CustomText, entry, CustomText);
            var senses = files.Senses(entry).SelectMany(WithSubsenses).ToArray();
            state.Lists[name] = [.. senses.Select(Name)];
            foreach (var sense in senses) AddSense(sense, name);
        }
        return state.Build();

        // FwLite shows subsenses as senses of the entry
        IEnumerable<RawObject> WithSubsenses(RawObject sense) => files.Senses(sense).SelectMany(WithSubsenses).Prepend(sense);

        void AddSense(RawObject sense, string entry)
        {
            var name = Name(sense);
            state.AddOwned(name, entry);
            AddTexts(name, Gloss, sense, Gloss);
            AddTexts(name, Definition, sense, Definition);
            state.Values[new(name, PartOfSpeech)] = sense.Parts.GetValueOrDefault(RawObject.PartOfSpeech)?.Element("objsur")?.Attribute("guid")!.Value;
            foreach (var domain in sense.Parts.GetValueOrDefault(new(SemanticDomains))?.Elements("objsur") ?? []) state.Values[new(name, SemanticDomains, domain.Attribute("guid")!.Value)] = Added;
            var examples = files.Owned(sense, "Examples");
            state.Lists[name] = [.. examples.Select(Name)];
            foreach (var example in examples)
            {
                state.AddOwned(Name(example), name);
                AddTexts(Name(example), Example, example, Example);
            }
        }

        void AddTexts(string name, string field, RawObject owner, string property)
        {
            foreach (var (part, value) in owner.Parts.Where(part => part.Key.Property == property))
            {
                // Older files have the only text of a custom field like this, without naming its writing system
                var text = part.WritingSystem is null ? value.Element("Str") : value;
                var runs = text?.Elements("Run").ToArray() ?? [];
                if ((part.WritingSystem ?? runs.FirstOrDefault()?.Attribute("ws")?.Value) is not { } writingSystem) continue;
                state.AddText(name, field, writingSystem, runs.Length == 0
                    ? text!.Value
                    : string.Concat(runs.Select(run => Format(run.Value, run.Attribute("bold") is not null, run.Attribute("italic") is not null))));
            }
        }
    }

    public static PlaceState Read(IEnumerable<Entry> entries)
    {
        var state = new Builder();
        foreach (var entry in entries)
        {
            var name = SimulatedProject.NameOf("LexEntry", entry.Id);
            state.Objects.Add(name);
            foreach (var (ws, text) in entry.LexemeForm.Values) state.AddText(name, LexemeForm, ws.Code, text);
            foreach (var (ws, text) in entry.CitationForm.Values) state.AddText(name, CitationForm, ws.Code, text);
            AddRichTexts(name, CustomText, entry.CustomFields?.Texts.GetValueOrDefault(CustomFieldId) ?? []);
            state.Lists[name] = [.. entry.Senses.Select(sense => SimulatedProject.NameOf("LexSense", sense.Id))];
            foreach (var sense in entry.Senses) AddSense(sense, name);
        }
        return state.Build();

        void AddSense(Sense sense, string entry)
        {
            var name = SimulatedProject.NameOf("LexSense", sense.Id);
            state.AddOwned(name, entry);
            foreach (var (ws, text) in sense.Gloss.Values) state.AddText(name, Gloss, ws.Code, text);
            AddRichTexts(name, Definition, sense.Definition);
            state.Values[new(name, PartOfSpeech)] = sense.PartOfSpeechId?.ToString();
            foreach (var domain in sense.SemanticDomains) state.Values[new(name, SemanticDomains, domain.Id.ToString())] = Added;
            state.Lists[name] = [.. sense.ExampleSentences.Select(example => SimulatedProject.NameOf("LexExampleSentence", example.Id))];
            foreach (var example in sense.ExampleSentences)
            {
                var exampleName = SimulatedProject.NameOf("LexExampleSentence", example.Id);
                state.AddOwned(exampleName, name);
                AddRichTexts(exampleName, Example, example.Sentence);
            }
        }

        void AddRichTexts(string name, string field, IEnumerable<KeyValuePair<WritingSystemId, RichString>> texts)
        {
            foreach (var (ws, text) in texts)
                state.AddText(name, field, ws.Code, string.Concat(text.Spans.Select(span => Format(span.Text, span.Bold is not null, span.Italic is not null))));
        }
    }

    /// <summary>Lists in FwLite with two items in the same position, whose order is then up to chance.</summary>
    public static IEnumerable<Finding> FindEqualOrder(IEnumerable<Entry> entries)
    {
        foreach (var entry in entries)
        {
            if (HasEqual(entry.Senses)) yield return new Finding(FindingKind.EqualOrder, "LexEntry.(order)");
            foreach (var sense in entry.Senses.Where(sense => HasEqual(sense.ExampleSentences))) yield return new Finding(FindingKind.EqualOrder, "LexSense.(order)");
        }

        static bool HasEqual(IEnumerable<IOrderable> items) => items.GroupBy(item => item.Order).Any(same => same.Count() > 1);
    }

    private static string Name(RawObject obj) => SimulatedProject.NameOf(obj.Class, obj.Guid);

    private static string Format(string text, bool bold, bool italic) => $"{(bold ? "_" : "")}{(italic ? "*" : "")}{text}{(italic ? "*" : "")}{(bold ? "_" : "")}";

    private sealed class Builder
    {
        public HashSet<string> Objects { get; } = [];
        public Dictionary<Field, string?> Values { get; } = [];
        public Dictionary<string, string[]> Lists { get; } = [];

        // FLEx stores composed characters and FwLite decomposed ones. Recordings are named differently, and media isn't covered.
        public void AddText(string name, string field, string writingSystem, string text)
        {
            if (!writingSystem.EndsWith("-audio")) Values[new(name, field, writingSystem)] = text.Normalize(NormalizationForm.FormD);
        }

        // An object that is in two places gets an owner that nobody can have entered
        public void AddOwned(string name, string owner)
        {
            Objects.Add(name);
            if (!Values.TryAdd(new(name, Field.Owner), owner)) Values[new(name, Field.Owner)] += $" and {owner}";
        }

        public PlaceState Build() => new(Objects, Values, Lists);
    }
}
