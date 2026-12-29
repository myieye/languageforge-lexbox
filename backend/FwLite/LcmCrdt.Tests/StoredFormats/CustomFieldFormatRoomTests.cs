using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using LcmCrdt.Changes;
using Microsoft.EntityFrameworkCore;

namespace LcmCrdt.Tests.StoredFormats;

/// <summary>
/// Lab tests for the choice of stored formats (lab-notes/stored-formats). They ask what today's custom field format
/// can take later without converting what is stored: other value types, other classes, a list for a list field.
/// The Future* classes are prototypes that exist only here.
/// </summary>
public class CustomFieldFormatRoomTests
{
    private static readonly JsonSerializerOptions Options = TestJsonOptions.Harmony();

    private static CustomFieldDefinition Field(string @class, string type, string name) => new()
    {
        Id = CustomFieldDefinition.MakeId(@class, type, name), Class = @class, Type = type, Name = name, Label = name, WsSelector = -3, ValuesAreSynced = type == CustomFieldType.PlainMultiText
    };

    /// <summary>A container with a place for every type FieldWorks has. <see cref="Texts"/> is today's member, unchanged</summary>
    private class FutureValues
    {
        public Dictionary<Guid, RichMultiString> Texts { get; set; } = [];
        public Dictionary<Guid, int>? Integers { get; set; }
        public Dictionary<Guid, DateTimeOffset>? Dates { get; set; }
        /// <summary>Generic dates as FieldWorks writes them: a number such as 201905160 with its precision inside</summary>
        public Dictionary<Guid, int>? GenDates { get; set; }
        /// <summary>One list item (RA) is a list of one, several (RC, RS) keep their order</summary>
        public Dictionary<Guid, List<Guid>>? Items { get; set; }
        public Dictionary<Guid, List<FutureParagraph>>? Paragraphs { get; set; }
    }

    private record FutureParagraph(string? Style, RichString Text);

    private static FutureValues EveryType(Guid field) => new()
    {
        Texts = { [field] = new() { ["en"] = new RichString("text", "en") } },
        Integers = new() { [Guid.NewGuid()] = 42 },
        Dates = new() { [Guid.NewGuid()] = new DateTimeOffset(2026, 12, 29, 0, 0, 0, TimeSpan.Zero) },
        GenDates = new() { [Guid.NewGuid()] = 201905160 },
        Items = new() { [Guid.NewGuid()] = [Guid.NewGuid()], [Guid.NewGuid()] = [Guid.NewGuid(), Guid.NewGuid()] },
        Paragraphs = new() { [Guid.NewGuid()] = [new("Normal", new RichString("first", "en")), new(null, new RichString("second", "en"))] },
    };

    [Fact]
    public void TextsStoredToday_AreReadUnchangedByAContainerWithEveryFieldWorksType()
    {
        var field = Guid.NewGuid();
        var today = new CustomFieldValues { Texts = { [field] = new() { ["en"] = new RichString("text", "en"), ["fr"] = new RichString("texte", "fr") } } };
        var stored = JsonSerializer.Serialize(today, Options);

        var later = JsonSerializer.Deserialize<FutureValues>(stored, Options)!;

        JsonNode.DeepEquals(JsonNode.Parse(stored)!["Texts"], JsonSerializer.SerializeToNode(later, Options)!["Texts"]).Should().BeTrue("no stored text needs converting");
        later.Integers.Should().BeNull("a kind that was never stored reads as not known, not as empty");
    }

    [Fact]
    public void ValuesOfEveryFieldWorksType_HaveAPlaceBesideTheTexts_AndTodaysAppStillReadsItsTexts()
    {
        var field = Guid.NewGuid();
        var stored = JsonSerializer.Serialize(EveryType(field), Options);

        var again = JsonSerializer.Deserialize<FutureValues>(stored, Options)!;
        JsonSerializer.Serialize(again, Options).Should().Be(stored, "every kind comes back as it was written");
        JsonSerializer.Deserialize<CustomFieldValues>(stored, Options)!.Texts[field]["en"].GetPlainText().Should().Be("text");
    }

    /// <summary>
    /// Measured, not wished for: today's container forgets a member it doesn't know. See the note for why that is right
    /// for snapshots (they are a cache of replay) and what it means for the places that aren't replayed.
    /// </summary>
    [Fact]
    public void AKindThatTodaysAppDoesNotKnow_IsGoneOnceItWritesTheValuesAgain()
    {
        var stored = JsonSerializer.Serialize(EveryType(Guid.NewGuid()), Options);

        var rewritten = JsonSerializer.SerializeToNode(JsonSerializer.Deserialize<CustomFieldValues>(stored, Options), Options)!.AsObject();

        rewritten.Select(p => p.Key).Should().Equal("Texts");
    }

    /// <summary>The same in a real project: a snapshot that already has a later kind, as after a downgrade of the app on one device</summary>
    [Fact]
    public async Task ASnapshotWithALaterKind_LosesItAtTheNextEditOfThatObject()
    {
        await using var fixture = MiniLcmApiFixture.Create();
        await fixture.InitializeAsync();
        var field = Field(CustomFieldClass.Sense, CustomFieldType.PlainMultiText, "Speaker");
        await fixture.Api.CreateCustomFieldDefinition(field);
        var entry = await fixture.Api.CreateEntry(new() { LexemeForm = { ["en"] = "word" }, Senses = [new Sense { Id = Guid.NewGuid(), Gloss = { ["en"] = "gloss" } }] });
        var senseId = entry.Senses[0].Id;
        await fixture.Api.SetCustomFieldTexts<Sense>(entry.Id, senseId, [new(field.Id, "en", new RichString("text", "en"))]);
        await fixture.DbContext.Database.ExecuteSqlAsync(
            $"""UPDATE "Snapshots" SET "Entity" = json_set("Entity", '$.Obj.CustomFields.Integers', json_object('x', 42)) WHERE "EntityId" = {senseId}""");
        (await LatestSnapshot(fixture, senseId)).Should().Contain("Integers");

        await fixture.Api.UpdateSense(entry.Id, senseId, new UpdateObjectInput<Sense>().Set(s => s.Gloss["en"], "edited"));

        var latest = await LatestSnapshot(fixture, senseId);
        latest.Should().Contain("edited").And.Contain("text").And.NotContain("Integers");
    }

    private static async Task<string> LatestSnapshot(MiniLcmApiFixture fixture, Guid entityId)
    {
        var rows = await fixture.DbContext.Database.SqlQuery<string>(
            $"""SELECT "Entity" AS "Value" FROM "Snapshots" WHERE "EntityId" = {entityId} ORDER BY rowid DESC LIMIT 1""").ToArrayAsync();
        return rows.Single();
    }

    /// <summary>What a catch-all member would do instead. Prototype only: see the note for why it isn't recommended for snapshots</summary>
    private class ValuesWithCatchAll
    {
        public Dictionary<Guid, RichMultiString> Texts { get; set; } = [];
        [JsonExtensionData]
        public Dictionary<string, JsonElement>? Unknown { get; set; }
    }

    [Fact]
    public void Prototype_ACatchAllMember_KeepsAKindItDoesNotKnow()
    {
        var stored = JsonSerializer.Serialize(EveryType(Guid.NewGuid()), Options);

        var rewritten = JsonSerializer.Serialize(JsonSerializer.Deserialize<ValuesWithCatchAll>(stored, Options), Options);

        JsonNode.DeepEquals(JsonNode.Parse(stored), JsonNode.Parse(rewritten)).Should().BeTrue();
    }

    public static TheoryData<string, string> ClassesAndTypesThatFwLiteDoesNotShow() => new()
    {
        { "MoForm", CustomFieldType.PlainMultiText }, // allomorphs
        { "MoStemAllomorph", "String" },
        { "RnGenericRec", "GenDate" }, // notebook records
        { CustomFieldClass.Sense, "Integer" },
        { CustomFieldClass.Sense, "GenDate" },
        { CustomFieldClass.Entry, "RA" }, // one list item
        { CustomFieldClass.Entry, "RC" }, // several
        { CustomFieldClass.Sense, "OA" }, // paragraphs (a StText)
        { CustomFieldClass.Sense, "ATypeOfANewerFieldWorks" },
    };

    [Theory]
    [MemberData(nameof(ClassesAndTypesThatFwLiteDoesNotShow))]
    public async Task ADefinitionOfAnyClassAndType_IsStoredAndSynced_AndTakesNoText(string @class, string type)
    {
        await using var devices = await TwoDevices.Create();
        var field = Field(@class, type, "Later");
        var entry = await devices.First.Api.CreateEntry(new() { LexemeForm = { ["en"] = "word" }, Senses = [new Sense { Id = Guid.NewGuid() }] });
        await devices.First.Api.CreateCustomFieldDefinition(field);
        // Straight into the history, as a change from a newer or a faulty app would arrive
        await devices.First.DataModel.AddChange(Guid.NewGuid(), new SetCustomFieldTextChange<Sense>(entry.Senses[0].Id, field.Id, "en", new RichString("text", "en")));
        await devices.Sync();

        await devices.ShouldBothHave(async d => (await d.Api.GetCustomFieldDefinitions().ToArrayAsync()).Select(f => $"{f.Class}/{f.Type}/{f.Name}/{f.Id}").ToArray(),
            $"{@class}/{type}/Later/{field.Id}");
        var takesText = @class == CustomFieldClass.Sense && field.IsText;
        await devices.ShouldBothHave(async d => new[] { (await d.Api.GetEntry(entry.Id))!.Senses[0].CustomFields!.Texts.Count }, takesText ? 1 : 0);
    }

    /// <summary>
    /// Measured: the record and its create change say that a field is a list field (RA, RC, RS), and not which list.
    /// FieldWorks needs that to show or check a value, so it has to be added before the first release or by a later model version.
    /// </summary>
    [Fact]
    public void ADefinitionOfAListField_HasNoPlaceForItsList()
    {
        var field = Field(CustomFieldClass.Sense, "RA", "Dialect");
        var change = new CreateCustomFieldDefinitionChange(field.Id, field.Class, field.Type, field.Name, field.Label, null, 0, false);

        JsonSerializer.SerializeToNode(change, Options)!.AsObject().Select(p => p.Key).Should().BeEquivalentTo(
            "$type", "EntityId", "Class", "Type", "Name", "Label", "Help", "WsSelector", "ValuesAreSynced");
        JsonSerializer.SerializeToNode(field, Options)!.AsObject().Select(p => p.Key).Should().BeEquivalentTo(
            "Id", "DeletedAt", "Class", "Type", "Name", "Label", "Help", "WsSelector", "ValuesAreSynced");
    }

    /// <summary>The same create change with the list added: a change stored today is read by it, so adding the member converts nothing</summary>
    private record FutureCreateDefinition(Guid EntityId, string Class, string Type, string Name, string Label, string? Help, int WsSelector, bool ValuesAreSynced, Guid? ListId);

    [Fact]
    public void Prototype_ACreateChangeStoredToday_IsReadByOneThatAlsoNamesTheList()
    {
        var field = Field(CustomFieldClass.Sense, "RA", "Dialect");
        var stored = JsonSerializer.SerializeToNode(new CreateCustomFieldDefinitionChange(field.Id, field.Class, field.Type, field.Name, field.Label, null, 0, false), Options)!.AsObject();
        stored.Remove("$type");

        var later = stored.Deserialize<FutureCreateDefinition>(Options)!;

        later.Should().Be(new FutureCreateDefinition(field.Id, field.Class, "RA", "Dialect", "Dialect", null, 0, false, null));
    }

    /// <summary>The id says class, type and name. Two list fields that differ only in their list can't exist in FieldWorks: a class has one field per name</summary>
    [Fact]
    public void TheIdOfAField_SeparatesClassesAndTypes_AndNothingElse()
    {
        var ids = new[]
        {
            CustomFieldDefinition.MakeId("LexSense", "RA", "Dialect"), CustomFieldDefinition.MakeId("LexSense", "RC", "Dialect"),
            CustomFieldDefinition.MakeId("LexEntry", "RA", "Dialect"), CustomFieldDefinition.MakeId("MoForm", "RA", "Dialect"),
        };
        ids.Should().OnlyHaveUniqueItems();
        CustomFieldDefinition.MakeId("LexSense", "RA", "Dialect").Should().Be(ids[0], "every device computes the same id");
    }
}
