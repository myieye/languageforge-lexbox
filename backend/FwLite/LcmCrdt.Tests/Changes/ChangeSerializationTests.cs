using System.Text.Json;
using System.Text.Json.Nodes;
using FluentAssertions.Execution;
using LcmCrdt.Changes;
using LcmCrdt.Changes.Merging;
using LcmCrdt.Tests.Data;
using MiniLcm.Media;
using SIL.Harmony.Changes;
using SIL.Harmony.Config;
using SIL.Harmony.Core;

namespace LcmCrdt.Tests.Changes;

public class ChangeSerializationTests : BaseSerializationTest
{
    private static IChange GenerateChangeForType(Type type)
    {
        object change;
        try
        {
            change = Faker.Generate(type);
        }
        catch (Exception e)
        {
            throw new Exception($"Failed to generate change of type {type.Name}", e);
        }

        change.Should().NotBeNull($"change type {type.Name} should have been generated").And.BeAssignableTo<IChange>();
        return (IChange)change;
    }

    private static IEnumerable<IChange> GeneratedChanges()
    {
        return LcmCrdtKernel.AllChangeTypes().Select(GenerateChangeForType);
    }

    public static IEnumerable<object[]> Changes()
    {
        foreach (var change in GeneratedChanges())
        {
            yield return [change];
        }
    }

    [Theory]
    [MemberData(nameof(Changes))]
    public void CanRoundTripChanges(IChange change)
    {
        var type = change.GetType();
        var json = JsonSerializer.Serialize(change, HarmonyJsonOptions);
        var newChange = JsonSerializer.Deserialize(json, type, HarmonyJsonOptions);
        newChange.Should().BeEquivalentTo(change);
    }

    [Theory]
    [MemberData(nameof(Changes))]
    public void CanRoundTripChangesAsIChangeWithSyncOptions(IChange change)
    {
        // The sync client and debugger (de)serialize change fields as the abstract IChange
        // using the sync (Web) options. That relies on Harmony's polymorphic converter, not just the
        // type resolver — regression guard against the "Deserialization of interface or abstract types is
        // not supported. Type 'IChange'" break when only the resolver was wired onto the sync options.
        var options = TestJsonOptions.Sync();
        var json = JsonSerializer.Serialize(change, options);
        var newChange = JsonSerializer.Deserialize<IChange>(json, options);
        newChange.Should().BeEquivalentTo(change);
    }

    /// <summary>
    /// An app keeps a change that it doesn't know as it came from the server, which is in camelCase. After its update, it has to read that from its database.
    /// </summary>
    [Theory]
    [MemberData(nameof(Changes))]
    public void CanReadAChangeThatWasStoredByAnAppThatDidNotKnowIt(IChange change)
    {
        var received = JsonSerializer.Serialize(change, TestJsonOptions.Sync());
        var oldAppOptions = new HarmonyConfig { UnknownChangeHandling = UnknownChangeHandling.Fallback }.JsonSerializerOptions;
        var opaqueChange = JsonSerializer.Deserialize<IChange>(received, oldAppOptions);
        opaqueChange.Should().BeOfType<OpaqueChange>();
        var stored = JsonSerializer.Serialize(opaqueChange, oldAppOptions);

        JsonSerializer.Deserialize<IChange>(stored, HarmonyJsonOptions).Should().BeEquivalentTo(change);
        // and what the old app sends on reaches others, over HTTP
        var sent = JsonSerializer.Serialize(JsonSerializer.Deserialize<IChange>(stored, oldAppOptions), TestJsonOptions.Sync());
        JsonSerializer.Deserialize<IChange>(sent, TestJsonOptions.Sync()).Should().BeEquivalentTo(change);
    }

    /// <summary>The server keeps changes in a jsonb column, which sorts the properties at every level by length and then name. Only $type of the change itself comes first again</summary>
    [Theory]
    [MemberData(nameof(Changes))]
    public void CanReadAChangeAsTheServerReturnsIt(IChange change)
    {
        var options = TestJsonOptions.Sync();
        var stored = Sorted(JsonSerializer.SerializeToNode(change, options))!;
        var returned = JsonSerializer.Serialize(stored.Deserialize<ServerJsonChange>());

        JsonSerializer.Deserialize<IChange>(returned, options).Should().BeEquivalentTo(change);

        static JsonNode? Sorted(JsonNode? node) => node switch
        {
            JsonObject o => new JsonObject(o.OrderBy(p => p.Key.Length).ThenBy(p => p.Key, StringComparer.Ordinal).Select(p => KeyValuePair.Create(p.Key, Sorted(p.Value)))),
            JsonArray a => new JsonArray([.. a.Select(Sorted)]),
            _ => node?.DeepClone()
        };
    }

    /// <summary>
    /// A later app can choose texts of a kind that this one doesn't know. Then the merge or undo as a whole is a change this one can't read,
    /// so it is applied after the next update. Reading only the edit as unknown would drop it for good.
    /// </summary>
    [Fact]
    public void AMergeWithAnEditOfALaterApp_IsUnknownAsAWhole_AndKept()
    {
        IChange[] edits = [new SetPartOfSpeechChange(Guid.NewGuid(), null)];
        IChange[] changes = [new MergeChange<Entry>(Guid.NewGuid(), Guid.NewGuid(), edits: edits), new UndoMergeChange<Entry>(Guid.NewGuid(), Guid.NewGuid(), edits)];
        foreach (var change in changes)
        {
            var json = JsonSerializer.Serialize(change, HarmonyJsonOptions);
            JsonSerializer.Deserialize<IChange>(json, HarmonyJsonOptions).Should().BeEquivalentTo(change);
            json = json.Replace(nameof(SetPartOfSpeechChange), "SetSomethingNew");

            var read = JsonSerializer.Deserialize<IChange>(json, HarmonyJsonOptions);

            read.Should().BeOfType<OpaqueChange>().Which.EntityId.Should().Be(change.EntityId);
            JsonSerializer.Serialize(read, HarmonyJsonOptions).Should().Be(json);
        }
    }

    /// <summary>The JSON comes from the database of an older build. Only the property names may be read without case, and not the keys of a dictionary</summary>
    [Theory]
    [InlineData("""{"$type":"CreateSenseChange","entryId":"e0000000-0000-4000-8000-000000000000","order":1,"definition":{"en":{"spans":[{"text":"plain ","ws":"en"},{"text":"bold","ws":"en","bold":"On"}]}},"gloss":{"en":"lower","en-x-Abc":"mixed","en-x-abc":"other"},"partOfSpeechId":null,"semanticDomains":[],"pictures":[],"entityId":"5e000000-0000-4000-8000-000000000000"}""")]
    // An app that knew the type, but read it with case, keeps what it doesn't find behind the empty property
    [InlineData("""{"$type":"CreateSenseChange","EntryId":"e0000000-0000-4000-8000-000000000000","Order":1,"Definition":null,"Gloss":null,"PartOfSpeechId":null,"SemanticDomains":null,"Pictures":null,"EntityId":"5e000000-0000-4000-8000-000000000000","definition":{"en":{"spans":[{"text":"plain ","ws":"en"},{"text":"bold","ws":"en","bold":"On"}]}},"gloss":{"en":"lower","en-x-Abc":"mixed","en-x-abc":"other"}}""")]
    public void CanReadStoredCamelCase(string stored)
    {
        var change = JsonSerializer.Deserialize<IChange>(stored, HarmonyJsonOptions);
        ShouldBeComplete(change);
        ShouldBeComplete(JsonSerializer.Deserialize<IChange>(JsonSerializer.Serialize(change, HarmonyJsonOptions), HarmonyJsonOptions));
        ShouldBeComplete(JsonSerializer.Deserialize<IChange>(JsonSerializer.Serialize(change, TestJsonOptions.Sync()), TestJsonOptions.Sync()));

        static void ShouldBeComplete(IChange? change)
        {
            var sense = change.Should().BeOfType<CreateSenseChange>().Subject;
            sense.EntityId.Should().Be(new Guid("5e000000-0000-4000-8000-000000000000"));
            sense.EntryId.Should().Be(new Guid("e0000000-0000-4000-8000-000000000000"));
            sense.Gloss!.Values.Should().BeEquivalentTo(new Dictionary<WritingSystemId, string> { ["en"] = "lower", ["en-x-Abc"] = "mixed", ["en-x-abc"] = "other" });
            sense.Definition!["en"].Spans.Select(s => (s.Text, s.Bold)).Should().Equal(("plain ", null), ("bold", RichTextToggle.On));
        }
    }

    [Fact]
    public void CreateSenseChangeKeepsPictureOrderWithSyncOptions()
    {
        // The faker zeroes every Order, so the round-trip theory above can't see a dropped Picture.Order
        var sense = new Sense
        {
            Id = Guid.NewGuid(),
            Pictures =
            [
                new Picture { Id = Guid.NewGuid(), Order = 1, MediaUri = MediaUri.NotFound },
                new Picture { Id = Guid.NewGuid(), Order = 2, MediaUri = MediaUri.NotFound },
            ]
        };
        var change = new CreateSenseChange(sense, Guid.NewGuid());
        var options = TestJsonOptions.Sync();
        var json = JsonSerializer.Serialize<IChange>(change, options);
        var newChange = JsonSerializer.Deserialize<IChange>(json, options);
        newChange.Should().BeOfType<CreateSenseChange>()
            .Which.Pictures.Should().BeEquivalentTo(sense.Pictures, o => o.WithStrictOrdering());
    }

    [Fact]
    public void ChangesIncludesAllValidChangeTypes()
    {
        var allChangeTypes = LcmCrdtKernel.AllChangeTypes().ToArray();
        allChangeTypes.Should().NotBeEmpty();
        var testedTypes = Changes().Select(c => c[0].GetType()).ToArray();
        using (new AssertionScope())
        {
            foreach (var allChangeType in allChangeTypes)
            {
                testedTypes.Should().Contain(allChangeType);
            }
        }
    }

    [Fact]
    public void CanDeserializeLatestRegressionData()
    {
        //nothing should ever be removed from this file except by moving it to the legacy file!
        //it represents changes that could be out in the wild and we need to support
        //changes are updated and appended by RegressionDataUpToDate() whenever it finds a "latest" change that doesn't stably round-trip
        //or when it finds a change type that isn't represented
        using var jsonFile = File.OpenRead(GetJsonFilePath("ChangeDeserializationRegressionData.latest.verified.txt"));
        var changes = JsonSerializer.Deserialize<List<IChange>>(jsonFile, HarmonyJsonOptions);
        changes.Should().NotBeNullOrEmpty().And.NotContainNulls();

        //ensure that all change types are represented and none should be removed from AllChangeTypes
        using (new AssertionScope())
        {
            var changesSet = changes.Select(c => c.GetType()).Distinct().ToHashSet();
            foreach (var changeType in LcmCrdtKernel.AllChangeTypes())
            {
                changesSet.Should().Contain(changeType);
            }
        }
    }

    [Fact]
    public void CanDeserializeLegacyRegressionData()
    {
        //nothing should ever be removed from this file!
        //the input fields represent changes that could be out in the wild and we need to support
        //the output fields represent what these legacy changes currently "reserialize" to
        //RegressionDataUpToDate()
        // (1) moves changes here from RegressionDeserializationData.latest.verified.txt
        // when it detects that they don't stably round-trip and
        // (2) keeps the round-trip output of the changes up to date
        using var jsonFile = File.OpenRead(GetJsonFilePath("ChangeDeserializationRegressionData.legacy.verified.txt"));
        var changes = JsonSerializer.Deserialize<List<LegacyRecord<IChange>>>(jsonFile, HarmonyJsonOptions);
        changes.Should().NotBeNullOrEmpty().And.NotContainNulls();
        changes.SelectMany(c => new[] { c.Input, c.Output })
            .Should().NotContainNulls()
            .And.HaveCount(changes.Count * 2);
    }

    [Fact]
    [Trait("Category", "Verified")]
    public Task RegressionDataUpToDate()
    {
        return VerifyRegressionDataUpToDate<IChange>(
            "ChangeDeserializationRegressionData",
            LcmCrdtKernel.AllChangeTypes(),
            change => change.GetType(),
            GenerateChangeForType);
    }

    //helper method, can be called manually to regenerate the json file
    //Note: RegressionDataUpToDate() should generate new changes as necessary
    [Fact(Skip = "Only run manually")]
    public static void GenerateNewJsonFile()
    {
        using var jsonFile = File.Open(GetJsonFilePath("NewJson.json"), FileMode.Create);
        JsonSerializer.Serialize(jsonFile, GeneratedChanges(), IndentedHarmonyJsonOptions);
    }
}
