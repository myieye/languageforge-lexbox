using System.Globalization;
using MiniLcm;
using MiniLcm.Models;
using static SyncChecks.Simulator.RandomRuns.PlanObjects;

namespace SyncChecks.Simulator.RandomRuns;

/// <summary>What one device shows, in the form that <see cref="ExpectedProject"/> predicts</summary>
public static class DeviceState
{
    public const string SentenceField = FinalState.Example;

    public static string DomainField(string domain) => $"SemanticDomains {domain}";

    public static PlaceState Read(ProjectSnapshot project)
    {
        var objects = new HashSet<string>();
        var values = new Dictionary<Field, string?>();
        var lists = new Dictionary<string, string[]>();
        foreach (var partOfSpeech in project.PartsOfSpeech) objects.Add(LogName(PartOfSpeechClass, partOfSpeech.Id));
        foreach (var entry in project.Entries)
        {
            var name = LogName(EntryClass, entry.Id);
            objects.Add(name);
            AddTexts(name, FinalState.LexemeForm, entry.LexemeForm);
            AddTexts(name, FinalState.CitationForm, entry.CitationForm);
            foreach (var sense in entry.Senses) AddSense(sense, name);
            AddList(SenseClass, name, entry.Senses);
            foreach (var link in entry.Components)
            {
                var linkName = LogName(ComponentClass, link.Id);
                AddOwned(linkName, name, link.Order);
                values[new(linkName, ExpectedProject.ComponentEntry)] = LogName(EntryClass, link.ComponentEntryId);
            }
            AddList(ComponentClass, name, entry.Components);
        }
        // Both entries have to know of the link
        if (!project.Entries.SelectMany(entry => entry.ComplexForms).Select(link => link.Id).ToHashSet().SetEquals(project.Entries.SelectMany(entry => entry.Components).Select(link => link.Id)))
            objects.Add($"{ComponentClass} (on one side only)");
        return new PlaceState(objects, values, lists);

        void AddSense(Sense sense, string entry)
        {
            var name = LogName(SenseClass, sense.Id);
            AddOwned(name, entry, sense.Order);
            AddTexts(name, FinalState.Gloss, sense.Gloss);
            AddRichTexts(name, FinalState.Definition, sense.Definition);
            if (sense.PartOfSpeechId is { } partOfSpeech) values[new(name, FinalState.PartOfSpeech)] = LogName(PartOfSpeechClass, partOfSpeech);
            if (sense.PartOfSpeech?.Id != sense.PartOfSpeechId) objects.Add($"{PartOfSpeechClass} (other than its id)");
            foreach (var domain in sense.SemanticDomains) values[new(name, DomainField(PlanName(LogName("CmSemanticDomain", domain.Id))))] = "yes";
            foreach (var example in sense.ExampleSentences)
            {
                AddOwned(LogName(ExampleClass, example.Id), name, example.Order);
                AddRichTexts(LogName(ExampleClass, example.Id), SentenceField, example.Sentence);
            }
            AddList(ExampleClass, name, sense.ExampleSentences);
        }

        void AddOwned(string name, string owner, double position)
        {
            if (!objects.Add(name)) objects.Add($"{Field.ClassOf(name)} (in two places)");
            values[new(name, Field.Owner)] = owner;
            values[new(name, ExpectedProject.Order)] = Position(position);
        }

        void AddList(string className, string owner, IEnumerable<IObjectWithId> items)
        {
            if (items.Any()) lists[$"{className} of {owner}"] = [.. items.Select(item => LogName(className, item.Id))];
        }

        void AddTexts(string name, string field, MultiString texts)
        {
            foreach (var (ws, text) in texts.Values) values[new(name, field, ws.Code)] = text;
        }

        void AddRichTexts(string name, string field, RichMultiString texts)
        {
            foreach (var (ws, text) in texts) values[new(name, field, ws.Code)] = text.GetPlainText();
        }
    }

    public static string Position(double position) => position.ToString("R", CultureInfo.InvariantCulture);
}
