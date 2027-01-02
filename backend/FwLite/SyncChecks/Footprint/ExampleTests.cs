using System.Runtime.CompilerServices;
using MiniLcm.Models;
using SIL.LCModel;
using SyncChecks.Projects;
using SyncChecks.RawFwData;
using Xunit.Abstractions;

namespace SyncChecks.Footprint;

public class ExampleTests(ITestOutputHelper output) : FootprintTests(output)
{
    private const string Vernacular = "qaa-x-alpha";

    [Fact]
    public Task ExampleWithAnEmptyReference_CreatedInFwLite() => Check(SyncedProject.Untidy, files =>
    {
        var entry = files.Entry("both lists");
        var (sense, id) = (files.Senses(entry)[0].Id, Guid.NewGuid());
        return new()
        {
            ChosenIds = [id],
            InFwLite = api => api.CreateExampleSentence(entry.Guid, Guid.Parse(sense), new()
            {
                Id = id,
                Sentence = { [Vernacular] = new RichString("example", Vernacular) },
                Reference = new RichString([]),
            }),
            Edited = new($"{id}", $"ExampleSentence.Sentence[{Vernacular}]", "example"),
            Expected =
            [
                new(sense, "LexSense.Examples", $"{id}"),
                new($"{id}", "LexExampleSentence.(created)", sense),
                new($"{id}", $"LexExampleSentence.Example[{Vernacular}]", "example"),
            ],
        };
    });

    [Fact]
    public Task Translation_EditedInFwLite() => Check(SyncedProject.Untidy, files =>
    {
        var entry = files.Entry("translations");
        var translation = files.Owned(files.Owned(files.Senses(entry)[0], "Examples")[0], "Translations").First(t => t.Text("Translation", "en") == "another free translation");
        return new()
        {
            InFwLite = api => api.EditEntry(entry, e =>
                e.Senses[0].ExampleSentences[0].Translations.Single(t => t.Id == translation.Guid).Text["en"] = new RichString("edited", "en")),
            Edited = new(translation.Id, "Translation.Text[en]", "edited"),
            Expected = [new(translation.Id, "CmTranslation.Translation[en]", "edited")],
        };
    });

    [Fact]
    public Task Translation_EditedInFlex() => Check(SyncedProject.Untidy, files =>
    {
        var translation = files.Owned(files.Owned(files.Senses(files.Entry("translations"))[0], "Examples")[0], "Translations")[0].Id;
        return new()
        {
            InFlex = flex => flex.Set(flex.Get<ICmTranslation>(translation), "Translation", ("en", "edited")),
            Edited = new(translation, "CmTranslation.Translation[en]", "edited"),
            Expected = [new(translation, "Translation.Text[en]", "edited")],
            StoredChanges = new Dictionary<string, int> { ["UpdateTranslationChange"] = 1 },
        };
    });

    [Fact]
    public Task Reference_EditedInFwLite() => Check(SyncedProject.Untidy, files =>
    {
        var entry = files.Entry("mixed languages");
        var example = files.Owned(files.Senses(entry)[0], "Examples")[0].Id;
        return new()
        {
            InFwLite = api => api.EditEntry(entry, e => e.Senses[0].ExampleSentences[0].Reference = new RichString("edited", "en")),
            Edited = new(example, "ExampleSentence.Reference", "<ws=en>edited"),
            Expected = [new(example, "LexExampleSentence.Reference", "<ws=en>edited")],
        };
    });

    [Fact]
    public Task Reference_EditedInFlex() => Check(SyncedProject.Untidy, files =>
    {
        var example = files.Owned(files.Senses(files.Entry("mixed languages"))[0], "Examples")[0].Id;
        return new()
        {
            InFlex = flex => flex.Get<ILexExampleSentence>(example).Reference = flex.Text("edited", "en"),
            Edited = new(example, "LexExampleSentence.Reference", "<ws=en>edited"),
            Expected = [new(example, "ExampleSentence.Reference", "<ws=en>edited")],
            StoredChanges = new Dictionary<string, int> { ["jsonPatch:ExampleSentence"] = 1 },
        };
    });

    [Fact]
    public Task Translation_MovedToAnotherExampleInFlex() => Check(SyncedProject.Untidy, files =>
    {
        var from = files.Owned(files.Senses(files.Entry("translations"))[0], "Examples")[0];
        var to = files.Owned(files.Senses(files.Entry("mixed languages"))[0], "Examples")[0];
        var translations = from.References("Translations");
        return new()
        {
            InFlex = flex => flex.Get<ILexExampleSentence>(to.Id).TranslationsOC.Add(flex.Get<ICmTranslation>(translations[0])),
            Edited = new(translations[0], "CmTranslation.(owner)", to.Id),
            Expected =
            [
                new(translations[0], "Translation.(owner)", to.Id),
                new(from.Id, "ExampleSentence.Translations", string.Join(' ', translations[1..])),
                new(to.Id, "ExampleSentence.Translations", translations[0]),
            ],
            StoredChanges = new Dictionary<string, int> { ["RemoveTranslationChange"] = 1, ["AddTranslationChange"] = 1 },
        };
    });

    /// <summary>
    /// The example goes to an entry with a lower id, which syncs before the one it comes from.
    /// Only then would sync delete it after creating it in its new place (#2577).
    /// </summary>
    [Fact]
    public Task Example_MovedToAnEarlierEntryInFlex() => Check(SyncedProject.Untidy, files =>
    {
        var to = files.Senses(files.PlainEntries()[0])[0];
        var from = files.PlainEntries().Skip(1).Select(e => files.Senses(e)[0]).First(s => s.References("Examples").Length > 0);
        var example = files.Owned(from, "Examples")[0];
        return new()
        {
            InFlex = flex => flex.Get<ILexSense>(to.Id).ExamplesOS.Add(flex.Get<ILexExampleSentence>(example.Id)),
            Edited = new(example.Id, "LexExampleSentence.(owner)", to.Id),
            Expected =
            [
                new(example.Id, "ExampleSentence.(owner)", to.Id),
                new(from.Id, "Sense.ExampleSentences", string.Join(' ', from.References("Examples")[1..])),
                new(to.Id, "Sense.ExampleSentences", string.Join(' ', [.. to.References("Examples"), example.Id])),
            ],
            StoredChanges = new Dictionary<string, int> { ["MoveExampleSentenceToSenseChange"] = 1 },
        };
    });

    [Fact]
    public Task EntryWithTranslationsWithoutIds_CreatedInFwLite() => EntryWithTranslationsWithoutIds(alsoEdited: false);

    [Fact]
    public Task EntryWithTranslationsWithoutIds_CreatedAndEditedInFwLite() => EntryWithTranslationsWithoutIds(alsoEdited: true);

    private Task EntryWithTranslationsWithoutIds(bool alsoEdited, [CallerMemberName] string name = "") => Check(SyncedProject.Untidy, files =>
    {
        var (id, sense, example1, example2) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        var gloss = alsoEdited ? "edited" : "gloss";
        return new()
        {
            ChosenIds = [id, sense, example1, example2],
            InFwLite = async api =>
            {
                var created = await api.CreateEntry(new()
                {
                    Id = id,
                    LexemeForm = { [Vernacular] = "new" },
                    Senses = [new() { Id = sense, Gloss = { ["en"] = "gloss" }, ExampleSentences = [Example(example1), Example(example2)] }],
                });
                if (!alsoEdited) return;
                var edited = created.Copy();
                edited.Senses[0].Gloss["en"] = "edited";
                await api.UpdateEntry(created, edited);
            },
            Edited = new($"{sense}", "Sense.Gloss[en]", gloss),
            Expected =
            [
                new($"{id}", "LexEntry.(created)", ""),
                new($"{id}", "LexEntry.LexemeForm", "new MoStemAllomorph"),
                new($"{id}", "LexEntry.Senses", $"{sense}"),
                new($"{id}", "LexEntry.DoNotPublishIn", files.AllButTheMainPublication),
                new("new MoStemAllomorph", "MoStemAllomorph.(created)", $"{id}"),
                new("new MoStemAllomorph", $"MoStemAllomorph.Form[{Vernacular}]", "new"),
                new("new MoStemAllomorph", "MoStemAllomorph.MorphType", $"{MoMorphTypeTags.kguidMorphStem}"),
                new($"{sense}", "LexSense.(created)", $"{id}"),
                new($"{sense}", "LexSense.Gloss[en]", gloss),
                new($"{sense}", "LexSense.Examples", $"{example1} {example2}"),
                new("new MoStemMsa", "MoStemMsa.(created)", $"{id}"),
                new($"{id}", "LexEntry.MorphoSyntaxAnalyses", "new MoStemMsa"),
                new($"{sense}", "LexSense.MorphoSyntaxAnalysis", "new MoStemMsa"),
                .. new[] { example1, example2 }.SelectMany(example => new ObjectChange[]
                {
                    new($"{example}", "LexExampleSentence.(created)", $"{sense}"),
                    new($"{example}", $"LexExampleSentence.Example[{Vernacular}]", "example"),
                    new($"{example}", "LexExampleSentence.Translations", "new CmTranslation"),
                    new("new CmTranslation", "CmTranslation.(created)", $"{example}"),
                    new("new CmTranslation", "CmTranslation.Translation[en]", "translation"),
                    new("new CmTranslation", "CmTranslation.Type", $"{CmPossibilityTags.kguidTranFreeTranslation}"),
                }),
            ],
        };

        static ExampleSentence Example(Guid id) => new()
        {
            Id = id,
            Sentence = { [Vernacular] = new RichString("example", Vernacular) },
            Translations = [new Translation { Text = { ["en"] = new RichString("translation", "en") } }],
        };
    }, name);
}
