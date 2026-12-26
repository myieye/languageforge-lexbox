using System.Text.Json.Nodes;
using SyncChecks.RawFwData;

namespace SyncChecks.Upgrade;

/// <summary>
/// Edits that all the old releases could make, but that the fixtures don't have. The changes are written by hand, in the form
/// that <c>ChangeDeserializationRegressionData</c> in <c>LcmCrdt.Tests</c> has for them.
/// </summary>
public static class OtherOldEdits
{
    private const string DeletedEntry = "010b10bf-b36b-472c-8048-0bb3349e7b5c";
    private const string SenseOfDeletedEntry = "601deede-c9d4-4d77-aa8e-a2e9ac75d53f";
    private const string EntryOfDeletedSense = "2b425a5e-3e36-4be3-83b8-607e4cb27057";
    private const string DeletedSense = "655975b4-4e7e-4662-9522-8de8465dbcad";
    private const string EntryOfMovedSense = "af8c4882-d0f9-44ae-9bc8-6f0073e2b859";
    private const string MovedSense = "3033d933-d549-4f5e-b519-644f16d2bd2b";
    private const string OtherSense = "089f49ef-98ab-4903-8e66-1872c4fa94e6";
    private const string SenseWithPartOfSpeech = "8f71411f-5cd2-475c-b194-ea8f19a72a58";
    private const string PartOfSpeech = "a8e41fd3-e343-4c7c-aa05-01ea3dd5cfb5";
    private const string SenseWithDomain = "7b0399ba-f65d-4a8d-a58c-123281cd7c74";
    private const string SenseWithNewDomain = "983254a5-8270-438b-8bbc-09cbca7a6611";
    private const string Domain = "36e8f1df-1798-4ae6-904d-600ca6eb4145";
    private const string DeletedExample = "0bf786a4-79ce-47fb-952c-9665228d7d62";
    private const string SenseWithGloss = "97adf28c-c672-4948-8fa6-9a5c480c3d28";

    private static readonly (string EntityId, string Change)[] Changes =
    [
        (DeletedEntry, """{"$type":"delete:Entry"}"""),
        (DeletedSense, """{"$type":"delete:Sense"}"""),
        (DeletedExample, """{"$type":"delete:ExampleSentence"}"""),
        (MovedSense, """{"$type":"SetOrderChange:Sense","Order":0.5}"""),
        (SenseWithPartOfSpeech, $$"""{"$type":"SetPartOfSpeechChange","PartOfSpeechId":"{{PartOfSpeech}}"}"""),
        (SenseWithDomain, $$"""{"$type":"RemoveSemanticDomainChange","SemanticDomainId":"{{Domain}}"}"""),
        (SenseWithNewDomain, $$"""{"$type":"AddSemanticDomainChange","SemanticDomain":{"Id":"{{Domain}}","Name":{"en":"Escape"},"Code":"7.2.6.3","DeletedAt":null,"Predefined":true} }"""),
        (SenseWithGloss, """{"$type":"jsonPatch:Sense","PatchDocument":[{"op":"remove","path":"/Gloss/pt"}]}"""),
    ];

    /// <summary>One commit with all of them, otherwise like the last of these.</summary>
    public static string ToCommit(string release, string commits)
    {
        var commit = JsonNode.Parse(commits)!.AsArray()[^1]!.DeepClone();
        var modelVersion = commit["changeEntities"]![0]!["authoredModelVersion"];
        var id = "5a5a5a5a-0000-4000-8000-000000000006";
        commit["id"] = id;
        commit["changeEntities"] = new JsonArray([.. Changes.Select((edit, index) =>
        {
            var change = JsonNode.Parse(edit.Change)!.AsObject();
            change.Add("EntityId", edit.EntityId);
            // Since September 2026
            if (release is "old-5" or "old-6" && change["SemanticDomain"] is JsonObject domain)
            {
                domain.Add("Abbreviation", new JsonObject { ["en"] = "7.2.6.3" });
                domain.Add("Description", new JsonObject { ["en"] = new JsonObject { ["Spans"] = new JsonArray(new JsonObject { ["Text"] = "Use this domain for words related to escaping from danger.", ["Ws"] = "en" }) } });
            }
            var json = new JsonObject { ["index"] = index, ["commitId"] = id, ["entityId"] = edit.EntityId, ["change"] = change };
            if (modelVersion is not null) json.Add("authoredModelVersion", modelVersion.DeepClone());
            return json;
        })]);
        return new JsonArray(commit).ToJsonString();
    }

    public static IReadOnlyList<ObjectChange> InFwLite { get; } =
    [
        new(DeletedEntry, "Entry.(deleted)", ""),
        new(SenseOfDeletedEntry, "Sense.(deleted)", DeletedEntry),
        new(EntryOfDeletedSense, "Entry.Senses", SenseWithGloss),
        new(DeletedSense, "Sense.(deleted)", EntryOfDeletedSense),
        new(SenseWithNewDomain, "Sense.ExampleSentences", ""),
        new(DeletedExample, "ExampleSentence.(deleted)", SenseWithNewDomain),
        new(EntryOfMovedSense, "Entry.Senses", $"{MovedSense} {OtherSense}"),
        new(SenseWithPartOfSpeech, "Sense.PartOfSpeech", PartOfSpeech),
        new(SenseWithPartOfSpeech, "Sense.PartOfSpeechId", PartOfSpeech),
        new(SenseWithDomain, "Sense.SemanticDomains", ""),
        new(SenseWithNewDomain, "Sense.SemanticDomains", Domain),
        new(SenseWithGloss, "Sense.Gloss[pt]", ""),
    ];

    public static IReadOnlyList<ObjectChange> InFlex { get; } =
    [
        new(DeletedEntry, "LexEntry.(deleted)", ""),
        new(SenseOfDeletedEntry, "LexSense.(deleted)", DeletedEntry),
        new("39eb884b-581d-41da-8315-b5495f37a12a", "MoStemAllomorph.(deleted)", DeletedEntry),
        new("e676b72d-c802-43f2-b2e4-7224a9579476", "MoStemMsa.(deleted)", DeletedEntry),
        // In FLEx it is a subsense
        new(SenseWithGloss, "LexSense.Senses", ""),
        new(DeletedSense, "LexSense.(deleted)", SenseWithGloss),
        new(SenseWithNewDomain, "LexSense.Examples", ""),
        new(DeletedExample, "LexExampleSentence.(deleted)", SenseWithNewDomain),
        new(EntryOfMovedSense, "LexEntry.Senses", $"{MovedSense} {OtherSense}"),
        new(SenseWithPartOfSpeech, "LexSense.(part of speech)", PartOfSpeech),
        new("b0a7993b-1066-4c22-b34d-57f23c4303b8", "MoStemMsa.PartOfSpeech", PartOfSpeech),
        new(SenseWithDomain, "LexSense.SemanticDomains", ""),
        new(SenseWithNewDomain, "LexSense.SemanticDomains", Domain),
        new(SenseWithGloss, "LexSense.Gloss[pt]", ""),
    ];
}
