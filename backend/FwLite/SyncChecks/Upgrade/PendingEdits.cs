using System.Text.Json.Nodes;
using SyncChecks.RawFwData;

namespace SyncChecks.Upgrade;

/// <summary>What <c>fixtures/tool/Program.cs</c> edited in the old FwLite after its last sync.</summary>
public static class PendingEdits
{
    public const string Entry = "03830f0e-f6ea-4022-9293-9b1700f8b954";
    private const string Example = "fef0afcb-272a-41ce-a4c8-2cba61d2edd4";
    private const string Translation = "bcb28fdf-eeda-4fbf-a068-2378b022b86d";
    public const string NewEntry = "5a5a5a5a-0000-4000-8000-000000000001";
    private const string NewSense = "5a5a5a5a-0000-4000-8000-000000000002";
    private const string NewExample = "5a5a5a5a-0000-4000-8000-000000000003";
    private const string MainPublication = "70c0a758-5901-4884-b992-94ca31087607";
    private const string OtherPublication = "50637405-33f3-4cda-a53e-2a79470bebc9";
    private const string Stem = "d7f713e8-e8cf-11d3-9764-00c04f186933";
    private const string Form = "pendingentry";
    private const string Gloss = "pending gloss";
    private const string Sentence = "pending example";
    private const string Note = "pending note from old FW Lite";
    private const string TranslationText = "pending translation from old FW Lite";

    public static readonly IReadOnlySet<string> ChosenIds = new HashSet<string> { NewEntry, NewSense, NewExample };

    public static IReadOnlyList<ObjectChange> InFwLite(string release) =>
    [
        new(Entry, "Entry.Note[en]", Note),
        new(Translation, "Translation.Text[en]", TranslationText),
        new(NewEntry, "Entry.(created)", ""),
        new(NewEntry, "Entry.LexemeForm[seh]", Form),
        new(NewEntry, "Entry.MorphType", "Stem"),
        new(NewEntry, "Entry.Senses", NewSense),
        .. IsNewEntryPublished(release) ? [new ObjectChange(NewEntry, "Entry.PublishIn", MainPublication)] : Array.Empty<ObjectChange>(),
        new(NewSense, "Sense.(created)", NewEntry),
        new(NewSense, "Sense.Gloss[en]", Gloss),
        new(NewSense, "Sense.ExampleSentences", NewExample),
        new(NewExample, "ExampleSentence.(created)", NewSense),
        new(NewExample, "ExampleSentence.Sentence[seh]", Sentence),
    ];

    public static IReadOnlyList<ObjectChange> InFlex(string release)
    {
        var form = ObjectChange.NewId("MoStemAllomorph");
        var grammaticalInfo = ObjectChange.NewId("MoStemMsa");
        return
        [
            new(Entry, "LexEntry.Comment[en]", Note),
            new(Translation, "CmTranslation.Translation[en]", TranslationText),
            new(NewEntry, "LexEntry.(created)", ""),
            new(NewEntry, "LexEntry.LexemeForm", form),
            new(NewEntry, "LexEntry.Senses", NewSense),
            new(NewEntry, "LexEntry.DoNotPublishIn", IsNewEntryPublished(release) ? OtherPublication : $"{OtherPublication} {MainPublication}"),
            new(form, "MoStemAllomorph.(created)", NewEntry),
            new(form, "MoStemAllomorph.Form[seh]", Form),
            new(form, "MoStemAllomorph.MorphType", Stem),
            new(NewSense, "LexSense.(created)", NewEntry),
            new(NewSense, "LexSense.Gloss[en]", Gloss),
            new(NewSense, "LexSense.Examples", NewExample),
            new(grammaticalInfo, "MoStemMsa.(created)", NewEntry),
            new(NewEntry, "LexEntry.MorphoSyntaxAnalyses", grammaticalInfo),
            new(NewSense, "LexSense.MorphoSyntaxAnalysis", grammaticalInfo),
            new(NewExample, "LexExampleSentence.(created)", NewSense),
            new(NewExample, "LexExampleSentence.Example[seh]", Sentence),
        ];
    }

    // Releases before main publications left a new entry out of all of them
    private static bool IsNewEntryPublished(string release) => release is not ("old-1" or "old-2" or "old-3" or "old-4");

    /// <summary>Makes the same edits in a synced state of the old release.</summary>
    public static void AddTo(JsonObject state)
    {
        var entries = state["Entries"]!.AsArray();
        var entry = ById(entries, Entry);
        entry["Note"]!["en"] = RichText(Note, "en");
        var example = ById(entry["Senses"]!.AsArray().SelectMany(sense => sense!["ExampleSentences"]!.AsArray()), Example);
        example["Translations"]![0]!["Text"]!["en"] = RichText(TranslationText, "en");
        entries.Add(new JsonObject
        {
            ["Id"] = NewEntry,
            ["LexemeForm"] = new JsonObject { ["seh"] = Form },
            ["Senses"] = new JsonArray(new JsonObject
            {
                ["Id"] = NewSense,
                ["Gloss"] = new JsonObject { ["en"] = Gloss },
                ["ExampleSentences"] = new JsonArray(new JsonObject
                {
                    ["Id"] = NewExample,
                    ["Sentence"] = new JsonObject { ["seh"] = RichText(Sentence, "seh") },
                }),
            }),
        });

        static JsonNode ById(IEnumerable<JsonNode?> items, string id) => items.Single(item => item!["Id"]!.ToString() == id)!;
        static JsonObject RichText(string text, string ws) => new() { ["Spans"] = new JsonArray(new JsonObject { ["Text"] = text, ["Ws"] = ws }) };
    }
}
