using System.Text.Json;
using LcmCrdt.Changes;
using Microsoft.EntityFrameworkCore;
using MiniLcm.Models.FieldWorks;
using MiniLcm.Models.Lcm;
using SIL.Harmony.Changes;
using static LcmCrdt.Tests.StoredFormats.RealFormats;

namespace LcmCrdt.Tests.StoredFormats;

/// <summary>LAB ONLY. Custom fields in formats A and B, the same cases as ForkCustomFieldCasesTests on claude/lab-stored-formats-real-fork</summary>
public class RealCustomFieldTests
{
    private static CustomFieldId Field(string name, CustomFieldType type) => CustomFieldId.FromName(CustomFieldEntityType.Sense, name, type);
    private static readonly CustomFieldId Texts = Field("Speaker", CustomFieldType.SingleLineMultiString);
    private static readonly CustomFieldId Items = Field("Tags", CustomFieldType.MultiItemReference);
    private static readonly CustomFieldId Line = Field("Line", CustomFieldType.SingleLineString);
    private static readonly CustomFieldId Number = Field("Speaker", CustomFieldType.Number);
    private static readonly (Guid A, Guid B, Guid C) Item = (new("a0000000-0000-0000-0000-000000000000"), new("b0000000-0000-0000-0000-000000000000"), new("c0000000-0000-0000-0000-000000000000"));

    private static CustomFields Values(params (CustomFieldId Id, CustomFieldValue Value)[] values)
    {
        var fields = new CustomFields();
        foreach (var (id, value) in values) fields[id] = value;
        return fields;
    }

    private static string Show(CustomFields? fields) => string.Join("|", (fields ?? []).OrderBy(f => f.Key.Name).ThenBy(f => f.Key.Type).Select(f => $"{f.Key.Name}:" + f.Value.Value switch
    {
        MultiString text => RealFormats.Show(text),
        RichMultiString text => RealFormats.Show(text),
        RichString text => text.GetPlainText(),
        Guid[] ids => string.Join(",", ids.Select(id => id.ToString()[..1])),
        var other => other?.ToString(),
    }));

    /// <summary>One sense with custom field values, stored in one of the two formats</summary>
    private abstract class Format
    {
        public abstract Task<Guid> Create(MiniLcmApiFixture device, CustomFields values);
        public abstract IChange Edit(Guid senseId, CustomFields before, CustomFields after);
        public abstract Task<CustomFields?> Read(MiniLcmApiFixture device, Guid senseId);
        public async Task<string[]> ReadText(MiniLcmApiFixture device, Guid senseId) => [Show(await Read(device, senseId))];
    }

    private class FormatA : Format
    {
        private static FieldWorksData Data(Guid senseId, CustomFields values) => DataA(FieldWorksDataType.Sense, senseId, senseId, new FwSense { CustomFields = values });

        public override async Task<Guid> Create(MiniLcmApiFixture device, CustomFields values)
        {
            var senseId = (await device.Word("word")).Senses[0].Id;
            await device.Add(new CreateFieldWorksDataChange(Data(senseId, values)));
            return senseId;
        }
        public override IChange Edit(Guid senseId, CustomFields before, CustomFields after) => EditA(Data(senseId, before), Data(senseId, after));
        public override async Task<CustomFields?> Read(MiniLcmApiFixture device, Guid senseId) => ((FwSense?)await device.ReaderA().GetSense(senseId))?.CustomFields;
    }

    private class FormatB : Format
    {
        private static Sense Sense(Guid senseId, CustomFields? values) => new() { Id = senseId, Details = values is null ? null : new() { CustomFields = values } };

        public override async Task<Guid> Create(MiniLcmApiFixture device, CustomFields values)
        {
            var senseId = (await device.Word("word")).Senses[0].Id;
            await device.Add(EditB(Sense(senseId, null), Sense(senseId, values)));
            return senseId;
        }
        public override IChange Edit(Guid senseId, CustomFields before, CustomFields after) => EditB(Sense(senseId, before), Sense(senseId, after));
        public override async Task<CustomFields?> Read(MiniLcmApiFixture device, Guid senseId) =>
            (await device.DbContext.Senses.AsNoTracking().SingleOrDefaultAsync(s => s.Id == senseId))?.Details?.CustomFields;
    }

    private static Format Of(string format) => format == "A" ? new FormatA() : new FormatB();

    private static async Task TwoEdits(string name, bool firstIsEarlier, CustomFields start, CustomFields onFirst, CustomFields onSecond, string whenFirstIsEarlier, string whenSecondIsEarlier)
    {
        await using var devices = await TwoDevices.Create();
        var format = Of(name);
        var senseId = await format.Create(devices.First, start);
        await devices.Sync();
        await devices.AtOnce(firstIsEarlier, format.Edit(senseId, start, onFirst), format.Edit(senseId, start, onSecond));
        await devices.ShouldBothHave(d => format.ReadText(d, senseId), firstIsEarlier ? whenFirstIsEarlier : whenSecondIsEarlier);
    }

    [Theory, InlineData("A"), InlineData("B")]
    public async Task RoundTrip_EveryKindOfValue(string name)
    {
        await using var devices = await TwoDevices.Create();
        var values = Values(
            (Line, new(new RichString("line", "fr"))),
            (Texts, new(Plain(("en", "a"), ("fr", "b")))),
            (Field("Rich", CustomFieldType.SingleLineRichMultiString), new(Rich(("en", "a"), ("fr", "b")))),
            (Field("Count", CustomFieldType.Number), new(7m)),
            (Field("Zero", CustomFieldType.Number), new(0m)),
            (Field("Date", CustomFieldType.Date), new(new CustomFieldDate(44, 3, 15, CustomFieldDatePrecision.Approximate, true))),
            (Field("One", CustomFieldType.SingleItemReference), new(Item.A)),
            (Items, new([Item.B, Item.A])));
        var senseId = await Of(name).Create(devices.First, values);

        await devices.ShouldBothHaveAfterSync(async d => [JsonSerializer.Serialize(await Of(name).Read(d, senseId))], JsonSerializer.Serialize(values));
    }

    [Theory, InlineData("A", true), InlineData("A", false), InlineData("B", true), InlineData("B", false)]
    public Task TwoPeople_TheSameLanguage_TheLaterWins(string name, bool firstIsEarlier) => TwoEdits(name, firstIsEarlier,
        Values((Texts, new(Plain(("en", "old"))))), Values((Texts, new(Plain(("en", "one"))))), Values((Texts, new(Plain(("en", "two"))))),
        "Speaker:en=two", "Speaker:en=one");

    [Theory, InlineData("B", true), InlineData("B", false)]
    public Task TwoPeople_TwoLanguages_BothStay(string name, bool firstIsEarlier) => TwoEdits(name, firstIsEarlier,
        Values((Texts, new(Plain(("en", "old"))))), Values((Texts, new(Plain(("en", "old"), ("fr", "one"))))), Values((Texts, new(Plain(("en", "two"))))),
        "Speaker:en=two,fr=one", "Speaker:en=two,fr=one");

    [Theory, InlineData("A", true), InlineData("A", false)]
    public Task TwoPeople_TwoLanguages_TheEarlierIsLost(string name, bool firstIsEarlier) => TwoEdits(name, firstIsEarlier,
        Values((Texts, new(Plain(("en", "old"))))), Values((Texts, new(Plain(("en", "old"), ("fr", "one"))))), Values((Texts, new(Plain(("en", "two"))))),
        "Speaker:en=two", "Speaker:en=old,fr=one");

    [Theory, InlineData("B", true), InlineData("B", false)]
    public Task TwoPeople_TwoFields_BothStay(string name, bool firstIsEarlier) => TwoEdits(name, firstIsEarlier,
        Values((Texts, new(Plain(("en", "old"))))),
        Values((Texts, new(Plain(("en", "one"))))),
        Values((Texts, new(Plain(("en", "old")))), (Items, new([Item.A]))),
        "Speaker:en=one|Tags:a", "Speaker:en=one|Tags:a");

    /// <summary>All custom fields of an object are one property of A's data</summary>
    [Theory, InlineData("A", true), InlineData("A", false)]
    public Task TwoPeople_TwoFields_TheEarlierIsLost(string name, bool firstIsEarlier) => TwoEdits(name, firstIsEarlier,
        Values((Texts, new(Plain(("en", "old"))))),
        Values((Texts, new(Plain(("en", "one"))))),
        Values((Texts, new(Plain(("en", "old")))), (Items, new([Item.A]))),
        "Speaker:en=old|Tags:a", "Speaker:en=one");

    [Theory, InlineData("A", true), InlineData("A", false), InlineData("B", true), InlineData("B", false)]
    public Task TwoPeople_AddTwoItemsToOneListField_TheEarlierIsLost(string name, bool firstIsEarlier) => TwoEdits(name, firstIsEarlier,
        Values((Items, new([Item.A]))), Values((Items, new([Item.A, Item.B]))), Values((Items, new([Item.A, Item.C]))),
        "Tags:a,c", "Tags:a,b");

    [Theory, InlineData("A", true), InlineData("A", false), InlineData("B", true), InlineData("B", false)]
    public async Task ASenseDeletedByOneAndEditedByAnother_IsDeleted(string name, bool deleteIsEarlier)
    {
        await using var devices = await TwoDevices.Create();
        var start = Values((Texts, new(Plain(("en", "old")))));
        var senseId = await Of(name).Create(devices.First, start);
        await devices.Sync();
        await devices.AtOnce(deleteIsEarlier, new DeleteChange<Sense>(senseId), Of(name).Edit(senseId, start, Values((Texts, new(Plain(("en", "new")))))));
        await devices.ShouldBothHave(async d => [await Of(name).Read(d, senseId) is null], true);
    }

    [Theory, InlineData("A", true, ""), InlineData("A", false, ""), InlineData("B", true, "Speaker:en=new"), InlineData("B", false, "Speaker:en=new")]
    public async Task ASenseDeletedAndEdited_ThenRestored_HasWhat(string name, bool deleteIsEarlier, string expected)
    {
        await using var devices = await TwoDevices.Create();
        var start = Values((Texts, new(Plain(("en", "old")))));
        var senseId = await Of(name).Create(devices.First, start);
        await devices.Sync();
        await devices.AtOnce(deleteIsEarlier, new DeleteChange<Sense>(senseId), Of(name).Edit(senseId, start, Values((Texts, new(Plain(("en", "new")))))));
        await devices.First.Add(Undelete<Sense>(senseId));
        await devices.Sync();
        await devices.ShouldBothHave(d => Of(name).ReadText(d, senseId), expected);
    }

    /// <summary>Restored by creating it again with the same id, as the sync does for what came back in FieldWorks: the create change carries neither format's values</summary>
    [Theory, InlineData("A"), InlineData("B")]
    public async Task CreatingADeletedSenseAgain_LosesTheValues(string name)
    {
        await using var devices = await TwoDevices.Create();
        var senseId = await Of(name).Create(devices.First, Values((Texts, new(Plain(("en", "old"))))));
        var sense = (await devices.First.Api.GetSense(senseId))!;
        await devices.First.Add(new DeleteChange<Sense>(senseId));
        await devices.First.Add(new CreateSenseChange(sense, sense.EntryId));
        (await devices.First.Api.GetSense(senseId)).Should().NotBeNull();
        await devices.ShouldBothHaveAfterSync(d => Of(name).ReadText(d, senseId), "");
    }

    /// <summary>
    /// The field is deleted in FieldWorks: the save takes the value out of the sense. Someone else edits the value at the same time.
    /// Neither format looks at the definition when it applies an edit, so the value is back if the edit is later.
    /// </summary>
    [Theory, InlineData("A", true, "Speaker:en=new,fr=x"), InlineData("A", false, ""), InlineData("B", true, "Speaker:en=new"), InlineData("B", false, "")]
    public async Task AFieldDeletedByOneAndEditedByAnother(string name, bool deleteIsEarlier, string expected)
    {
        await using var devices = await TwoDevices.Create();
        var start = Values((Texts, new(Plain(("en", "old"), ("fr", "x")))));
        var senseId = await Of(name).Create(devices.First, start);
        await devices.Sync();
        await devices.AtOnce(deleteIsEarlier, Of(name).Edit(senseId, start, []), Of(name).Edit(senseId, start, Values((Texts, new(Plain(("en", "new"), ("fr", "x")))))));
        await devices.ShouldBothHave(d => Of(name).ReadText(d, senseId), expected);
    }

    /// <summary>The id of a field is made of its class and name, without its type. So the later of the two is the only value, of whatever type</summary>
    [Theory]
    [InlineData("A", true, "Speaker:en=new"), InlineData("A", false, "Speaker:7")]
    [InlineData("B", true, "Speaker:en=new"), InlineData("B", false, "Speaker:7")]
    public async Task AFieldRemadeAsAnotherType_WhileSomeoneEditsTheOldOne(string name, bool remakeIsEarlier, string expected)
    {
        Number.Should().Be(Texts, "the type doesn't count for equality");
        await using var devices = await TwoDevices.Create();
        var start = Values((Texts, new(Plain(("en", "old")))));
        var senseId = await Of(name).Create(devices.First, start);
        await devices.Sync();
        var remade = Values((Number, new(7m)));
        // Diff keeps the key of the new type, so the two ways to write it (remove and set, or only set) are the same
        await devices.AtOnce(remakeIsEarlier, Of(name).Edit(senseId, start, remade), Of(name).Edit(senseId, start, Values((Texts, new(Plain(("en", "new")))))));
        await devices.ShouldBothHave(d => Of(name).ReadText(d, senseId), expected);
    }

    private const int Now = LcmCrdtKernelVersions.Current;

    private static string EditOfAnUnknownType(string name, Guid senseId)
    {
        const string values = """{"Speaker_11111111-1111-1111-1111-111111111111_Colour":{"rgb":1}}""";
        return name == "A"
            ? $$"""{"$type":"EditFieldWorksDataChange","EntityId":"{{FieldWorksData.IdFor(FieldWorksDataType.Sense, senseId)}}","OwnerId":"{{senseId}}","Index":0,"SetProperties":{"CustomFields":{{values}},"LiftResidue":"other"},"RemovedProperties":[]}"""
            : $$$"""{"$type":"editFields:Sense","EntityId":"{{{senseId}}}","Fields":{"Details":{"CustomFields":{{{values}}},"LiftResidue":"other"} } }""";
    }

    /// <summary>A newer app has another kind of field and says so with a newer model version. B: the whole change waits for the upgrade, the rest of the sense is as it was</summary>
    [Fact]
    public async Task B_AnUnknownKindOfField_FromANewerModelVersion_LeavesOutTheWholeChange()
    {
        await using var devices = await TwoDevices.Create();
        var senseId = await Of("B").Create(devices.First, Values((Texts, new(Plain(("en", "old"))))));
        await devices.First.Receive(senseId, EditOfAnUnknownType("B", senseId), Now + 1);

        await devices.ShouldBothHaveAfterSync(async d =>
        {
            var details = (await d.DbContext.Senses.AsNoTracking().SingleAsync(s => s.Id == senseId)).Details!;
            return [$"{Show(details.CustomFields)} {details.LiftResidue ?? "null"}"];
        }, "Speaker:en=old null");
    }

    /// <summary>The same without a newer model version, if somebody forgets it: this device can't take the commit at all</summary>
    [Fact]
    public async Task B_AnUnknownKindOfField_OfTheSameModelVersion_StopsTheSync()
    {
        await using var devices = await TwoDevices.Create();
        var senseId = await Of("B").Create(devices.First, Values((Texts, new(Plain(("en", "old"))))));
        var receive = () => devices.First.Receive(senseId, EditOfAnUnknownType("B", senseId), Now);
        await receive.Should().ThrowAsync<FormatException>();
    }

    /// <summary>A stores it, whatever the model version, and the rest of the change is there. But the reader can't read the sense any more, or the entry with it</summary>
    [Theory, InlineData(Now), InlineData(Now + 1)]
    public async Task A_AnUnknownKindOfField_IsStored_ButTheSenseCantBeRead(int modelVersion)
    {
        await using var devices = await TwoDevices.Create();
        var senseId = await Of("A").Create(devices.First, Values((Texts, new(Plain(("en", "old"))))));
        await devices.First.Receive(FieldWorksData.IdFor(FieldWorksDataType.Sense, senseId), EditOfAnUnknownType("A", senseId), modelVersion);

        await devices.ShouldBothHaveAfterSync(async d =>
            (await d.DbContext.FieldWorksData.AsNoTracking().SingleAsync(s => s.ObjectId == senseId)).Data.Select(p => p.Key).Order().ToArray(), "CustomFields", "LiftResidue");
        foreach (var device in new[] { devices.First, devices.Second })
        {
            var read = () => Of("A").Read(device, senseId);
            await read.Should().ThrowAsync<JsonException>();
            (await device.Api.GetSense(senseId))!.Gloss["en"].Should().Be("word1", "FW Lite's own API doesn't read this");
        }
    }

    /// <summary>A snapshot with an unknown kind, as after a downgrade of the app without replaying</summary>
    [Fact]
    public void B_ASenseSnapshotWithAnUnknownKindOfField_CantBeRead()
    {
        var read = () => JsonSerializer.Deserialize<Sense>("""{"Id":"11111111-1111-1111-1111-111111111111","Details":{"CustomFields":{"X_11111111-1111-1111-1111-111111111111_Colour":1}}}""");
        read.Should().Throw<JsonException>();
    }

    /// <summary>An unknown value for a kind of field that is known</summary>
    [Fact]
    public async Task B_AnUnknownKindOfValue_FromANewerModelVersion_LeavesOutTheWholeChange()
    {
        await using var devices = await TwoDevices.Create();
        var senseId = await Of("B").Create(devices.First, Values((Texts, new(Plain(("en", "old"))))));
        var change = $$$"""{"$type":"editFields:Sense","EntityId":"{{{senseId}}}","Fields":{"Details":{"CustomFields":{"{{{Number}}}":{"value":7,"unit":"kg"} } } } }""";
        await devices.First.Receive(senseId, change, Now + 1);
        await devices.ShouldBothHaveAfterSync(d => Of("B").ReadText(d, senseId), "Speaker:en=old");
    }

    /// <summary>Both formats: a property that this version doesn't know is kept in the stored change, and passed on</summary>
    [Fact]
    public async Task B_AnUnknownProperty_IsLeftOutOfTheSense_AndKeptInTheChange()
    {
        await using var devices = await TwoDevices.Create();
        var senseId = await Of("B").Create(devices.First, Values((Texts, new(Plain(("en", "old"))))));
        await devices.First.Receive(senseId, $$$"""{"$type":"editFields:Sense","EntityId":"{{{senseId}}}","Fields":{"Details":{"Future":1,"LiftResidue":"x"} } }""", Now + 1);
        await devices.ShouldBothHaveAfterSync(async d => [(await d.DbContext.Senses.AsNoTracking().SingleAsync(s => s.Id == senseId)).Details!.LiftResidue!], "x");
        (await devices.Second.DbContext.Database.SqlQuery<string>($"SELECT \"Change\" AS \"Value\" FROM ChangeEntities").ToListAsync()).Should().ContainSingle(c => c.Contains("Future"));
    }

    /// <summary>A member of the change itself, not of its Fields: that depends on the Harmony version, not on the format</summary>
    [Theory, InlineData("A"), InlineData("B")]
    public async Task AnUnknownMemberOfTheChange_IsKeptInTheChange(string name)
    {
        await using var devices = await TwoDevices.Create();
        var senseId = await Of(name).Create(devices.First, Values((Texts, new(Plain(("en", "old"))))));
        if (name == "A") await devices.First.Receive(FieldWorksData.IdFor(FieldWorksDataType.Sense, senseId), $$"""{"$type":"EditFieldWorksDataChange","EntityId":"{{FieldWorksData.IdFor(FieldWorksDataType.Sense, senseId)}}","OwnerId":"{{senseId}}","Index":0,"SetProperties":{},"RemovedProperties":[],"Future":1}""", Now + 1);
        else await devices.First.Receive(senseId, $$"""{"$type":"editFields:Sense","EntityId":"{{senseId}}","Fields":{},"Future":1}""", Now + 1);
        await devices.ShouldBothHaveAfterSync(d => Of(name).ReadText(d, senseId), "Speaker:en=old");
        (await devices.Second.DbContext.Database.SqlQuery<string>($"SELECT \"Change\" AS \"Value\" FROM ChangeEntities").ToListAsync()).Should().ContainSingle(c => c.Contains("\"Future\""));
    }

    [Fact]
    public async Task AnUnknownTypeOfChange_IsKeptAndPassedOn_AndDoesNothing()
    {
        await using var devices = await TwoDevices.Create();
        var senseId = await Of("B").Create(devices.First, Values((Texts, new(Plain(("en", "old"))))));
        await devices.First.Receive(senseId, $$"""{"$type":"SetCustomFieldColour:Sense","EntityId":"{{senseId}}","Rgb":1}""", Now + 1);
        await devices.ShouldBothHaveAfterSync(d => Of("B").ReadText(d, senseId), "Speaker:en=old");
        (await devices.Second.DbContext.Database.SqlQuery<string>($"SELECT \"Change\" AS \"Value\" FROM ChangeEntities").ToListAsync()).Should().ContainSingle(c => c.Contains("Rgb"));
    }

    /// <summary>B's definitions: one record for the project, a map by class and name. A field deleted by one and edited by another is back if the edit is later</summary>
    [Theory, InlineData(true, "LexSense/Speaker"), InlineData(false, "")]
    public async Task B_ADefinitionDeletedByOneAndChangedByAnother(bool deleteIsEarlier, string expected)
    {
        await using var devices = await TwoDevices.Create();
        var field = new LcmCustomField("LexSense", "Speaker", "Speaker", "MultiUnicode", 0, -3, null, Guid.Empty);
        await devices.First.Add(new SaveLcmProjectInfoChange { ModelVersion = 1, CustomFields = new() { ["LexSense/Speaker"] = field } });
        await devices.Sync();
        await devices.AtOnce(deleteIsEarlier, new SaveLcmProjectInfoChange { CustomFields = new() { ["LexSense/Speaker"] = null } },
            new SaveLcmProjectInfoChange { CustomFields = new() { ["LexSense/Speaker"] = field with { Label = "Who" } } });
        await devices.ShouldBothHave(async d => [string.Join(",", (await d.DataModel.GetLatest<LcmProjectInfo>(LcmProjectInfo.ProjectInfoId))!.CustomFields.Keys)], expected);
    }

    /// <summary>A's definitions are records like the rest of its data. Deleting one leaves the values where they are until the sync takes them out</summary>
    [Fact]
    public async Task A_ADeletedDefinition_LeavesTheValues()
    {
        await using var devices = await TwoDevices.Create();
        var senseId = await Of("A").Create(devices.First, Values((Texts, new(Plain(("en", "old"))))));
        var definition = DataA(FieldWorksDataType.CustomFieldDefinition, Texts.Id, null, new CustomFieldDefinition { Id = Texts, EntityType = CustomFieldEntityType.Sense, ListId = Item.A, Label = "Speaker" });
        await devices.First.Add(new CreateFieldWorksDataChange(definition));
        (await devices.First.ReaderA().GetCustomFieldDefinitions().ToListAsync()).Should().ContainSingle().Which.ListId.Should().Be(Item.A);
        await devices.First.Add(new DeleteChange<FieldWorksData>(definition.Id));
        await devices.ShouldBothHaveAfterSync(d => Of("A").ReadText(d, senseId), "Speaker:en=old");
    }
}
