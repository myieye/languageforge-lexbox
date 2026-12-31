using System.Text.Json;
using LcmCrdt.Changes;
using Microsoft.EntityFrameworkCore;
using SIL.Harmony.Changes;
using static LcmCrdt.Tests.StoredFormats.ForkFormats;

namespace LcmCrdt.Tests.StoredFormats;

/// <summary>LAB ONLY. The same cases as RealCustomFieldTests on claude/lab-stored-formats-real</summary>
public class ForkCustomFieldCasesTests
{
    private static CustomFieldDefinition Field(string name, string type) => new()
    {
        Id = CustomFieldDefinition.MakeId(CustomFieldClass.Sense, type, name), Class = CustomFieldClass.Sense, Type = type, Name = name, Label = name, WsSelector = -3, ValuesAreSynced = true,
    };
    private static readonly CustomFieldDefinition Texts = Field("Speaker", CustomFieldType.PlainMultiText);
    private static readonly CustomFieldDefinition Rich = Field("Rich", CustomFieldType.RichMultiText);
    private static readonly CustomFieldDefinition Line = Field("Line", CustomFieldType.SingleText);
    private static readonly CustomFieldDefinition Items = Field("Tags", "RC") with { ListId = Guid.NewGuid(), DestinationClass = "CmPossibility", ValuesAreSynced = false };
    private static readonly CustomFieldDefinition Remade = Field("Speaker", CustomFieldType.RichMultiText);

    private static IChange Create(CustomFieldDefinition f) => new CreateCustomFieldDefinitionChange(f.Id, f.Class, f.Type, f.Name, f.Label, f.Help, f.WsSelector, f.DestinationClass, f.ListId, f.ValuesAreSynced);
    private static IChange Set(Guid senseId, CustomFieldDefinition field, string ws, string? text) => new SetCustomFieldTextChange<Sense>(senseId, field.Id, ws, text is null ? null : new RichString(text, ws));

    private static async Task<string[]> Read(MiniLcmApiFixture device, Guid senseId)
    {
        var names = new[] { Texts, Rich, Line, Items, Remade }.ToDictionary(f => f.Id, f => f == Remade ? "Speaker(rich)" : f.Name);
        var sense = await device.Api.GetSense(senseId);
        return [string.Join("|", (sense?.CustomFields?.Texts ?? []).OrderBy(t => names[t.Key]).Select(t => $"{names[t.Key]}:{Show(t.Value)}"))];
    }

    private static async Task<(TwoDevices, Guid)> Start(params CustomFieldDefinition[] fields)
    {
        var devices = await TwoDevices.Create();
        var senseId = (await devices.First.Word("word")).Senses[0].Id;
        await devices.First.Add([.. fields.Select(Create)]);
        return (devices, senseId);
    }

    private static async Task TwoEdits(bool firstIsEarlier, IChange[] start, IChange[] onFirst, IChange[] onSecond, string expected, Guid senseId, TwoDevices devices)
    {
        await using var _ = devices;
        await devices.First.Add(start);
        await devices.Sync();
        await devices.AtOnce(firstIsEarlier, onFirst, onSecond);
        await devices.ShouldBothHave(d => Read(d, senseId), expected);
    }

    /// <summary>Texts only. The other kinds have a definition and no place for a value</summary>
    [Fact]
    public async Task RoundTrip_EveryKindOfValue()
    {
        var other = new[] { "Integer", "GenDate", "RA", "RC", "OA" }.Select(type => Field(type, type) with { ListId = Guid.NewGuid(), DestinationClass = "CmPossibility", ValuesAreSynced = false, Help = "why" }).ToArray();
        var (devices, s) = await Start([Line, Texts, Rich, .. other]);
        await using var _ = devices;
        await devices.First.Add(Set(s, Line, "fr", "line"), Set(s, Texts, "en", "a"), Set(s, Texts, "fr", "b"), Set(s, Rich, "en", "a"), Set(s, Rich, "fr", "b"));
        await devices.First.Add([.. other.Select(f => Set(s, f, "en", "7"))]);

        await devices.ShouldBothHaveAfterSync(d => Read(d, s), "Line:fr=line|Rich:en=a,fr=b|Speaker:en=a,fr=b");
        await devices.ShouldBothHave(async d => (await d.Api.GetCustomFieldDefinitions().ToArrayAsync()).Where(f => other.Any(o => o.Id == f.Id)).OrderBy(f => f.Type).ToArray(), [.. other.OrderBy(f => f.Type)]);
    }

    [Theory, InlineData(true, "Speaker:en=two"), InlineData(false, "Speaker:en=one")]
    public async Task TwoPeople_TheSameLanguage_TheLaterWins(bool firstIsEarlier, string expected)
    {
        var (devices, s) = await Start(Texts);
        await TwoEdits(firstIsEarlier, [Set(s, Texts, "en", "old")], [Set(s, Texts, "en", "one")], [Set(s, Texts, "en", "two")], expected, s, devices);
    }

    [Theory, InlineData(true), InlineData(false)]
    public async Task TwoPeople_TwoLanguages_BothStay(bool firstIsEarlier)
    {
        var (devices, s) = await Start(Texts);
        await TwoEdits(firstIsEarlier, [Set(s, Texts, "en", "old")], [Set(s, Texts, "fr", "one")], [Set(s, Texts, "en", "two")], "Speaker:en=two,fr=one", s, devices);
    }

    [Theory, InlineData(true), InlineData(false)]
    public async Task TwoPeople_TwoFields_BothStay(bool firstIsEarlier)
    {
        var (devices, s) = await Start(Texts, Rich);
        await TwoEdits(firstIsEarlier, [Set(s, Texts, "en", "old")], [Set(s, Texts, "en", "one")], [Set(s, Rich, "en", "r")], "Rich:en=r|Speaker:en=one", s, devices);
    }

    /// <summary>There is no change that sets items, so this case can't be run on this side</summary>
    [Fact]
    public void TwoPeople_AddTwoItemsToOneListField_CantBeStored()
    {
        typeof(CustomFieldValues).GetProperties().Select(p => p.Name).Should().Equal(nameof(CustomFieldValues.Texts));
    }

    [Theory, InlineData(true), InlineData(false)]
    public async Task ASenseDeletedAndEdited_ThenRestored_HasWhat(bool deleteIsEarlier)
    {
        var (devices, s) = await Start(Texts);
        await using var _ = devices;
        await devices.First.Add(Set(s, Texts, "en", "old"));
        await devices.Sync();
        await devices.AtOnce(deleteIsEarlier, [new DeleteChange<Sense>(s)], [Set(s, Texts, "en", "new")]);
        await devices.ShouldBothHave(async d => [await d.Api.GetSense(s) is null], true);
        await devices.First.Add(Undelete<Sense>(s));
        await devices.ShouldBothHaveAfterSync(d => Read(d, s), "Speaker:en=new");
    }

    [Theory, InlineData(true), InlineData(false)]
    public async Task AFieldDeletedByOneAndEditedByAnother(bool deleteIsEarlier)
    {
        var (devices, s) = await Start(Texts);
        await TwoEdits(deleteIsEarlier, [Set(s, Texts, "en", "old"), Set(s, Texts, "fr", "x")], [new DeleteChange<CustomFieldDefinition>(Texts.Id)], [Set(s, Texts, "en", "new")], "", s, devices);
    }

    /// <summary>The type is in the id of the field, so the old one and the new one are two fields</summary>
    [Theory, InlineData(true), InlineData(false)]
    public async Task AFieldRemadeAsAnotherType_WhileSomeoneEditsTheOldOne(bool remakeIsEarlier)
    {
        var (devices, s) = await Start(Texts);
        await TwoEdits(remakeIsEarlier, [Set(s, Texts, "en", "old")], [new DeleteChange<CustomFieldDefinition>(Texts.Id), Create(Remade), Set(s, Remade, "en", "7")], [Set(s, Texts, "en", "new")],
            "Speaker(rich):en=7", s, devices);
    }

    /// <summary>The kind of field is a name, whatever model version the author has. A text for it does nothing</summary>
    [Theory, InlineData(Now), InlineData(Now + 1)]
    public async Task AnUnknownKindOfField(int modelVersion)
    {
        var (devices, s) = await Start(Texts);
        await using var _ = devices;
        await devices.First.Add(Set(s, Texts, "en", "old"));
        var id = CustomFieldDefinition.MakeId("LexSense", "Colour", "Paint");
        await devices.First.Receive(id, $$"""{"$type":"CreateCustomFieldDefinitionChange","EntityId":"{{id}}","Class":"LexSense","Type":"Colour","Name":"Paint","Label":"Paint","WsSelector":0,"ValuesAreSynced":true}""", modelVersion);
        await devices.First.Add(new SetCustomFieldTextChange<Sense>(s, id, "en", new RichString("7", "en")));
        await devices.ShouldBothHaveAfterSync(d => Read(d, s), "Speaker:en=old");
        await devices.ShouldBothHave(async d => (await d.Api.GetCustomFieldDefinitions().Select(f => f.Type).ToArrayAsync()).Order().ToArray(), "Colour", CustomFieldType.PlainMultiText);
    }

    /// <summary>A snapshot with another kind of value, as after a downgrade of the app without replaying</summary>
    [Fact]
    public void ASenseSnapshotWithAnUnknownKindOfValue_IsReadWithoutIt()
    {
        var sense = JsonSerializer.Deserialize<Sense>("""{"Id":"11111111-1111-1111-1111-111111111111","CustomFields":{"Texts":{"11111111-1111-1111-1111-111111111111":{"en":{"Spans":[{"Text":"a","Ws":"en"}]}}},"Colours":{"x":1}}}""")!;
        Show(sense.CustomFields!.Texts.Single().Value).Should().Be("en=a");
        JsonSerializer.Serialize(sense).Should().NotContain("Colours");
    }

    /// <summary>A member that this version doesn't know, in a change that it does. It stays in what the device stores of the change: this Harmony keeps extension data</summary>
    [Fact]
    public async Task AnUnknownProperty_IsLeftOut_AndKeptInTheChange()
    {
        var (devices, s) = await Start(Texts);
        await using var _ = devices;
        await devices.First.Receive(s, $$"""{"$type":"SetCustomFieldText:Sense","EntityId":"{{s}}","FieldId":"{{Texts.Id}}","Ws":"en","Text":{"Spans":[{"Text":"x","Ws":"en"}]},"Future":1}""", Now + 1);
        await devices.ShouldBothHaveAfterSync(d => Read(d, s), "Speaker:en=x");
        (await devices.Second.DbContext.Database.SqlQuery<string>($"SELECT \"Change\" AS \"Value\" FROM ChangeEntities").ToListAsync()).Should().ContainSingle(c => c.Contains("\"Future\""));
    }

    [Fact]
    public async Task AnUnknownTypeOfChange_IsKeptAndPassedOn_AndDoesNothing()
    {
        var (devices, s) = await Start(Texts);
        await using var _ = devices;
        await devices.First.Add(Set(s, Texts, "en", "old"));
        await devices.First.Receive(s, $$"""{"$type":"SetCustomFieldColour:Sense","EntityId":"{{s}}","Rgb":1}""", Now + 1);
        await devices.ShouldBothHaveAfterSync(d => Read(d, s), "Speaker:en=old");
        (await devices.Second.DbContext.Database.SqlQuery<string>($"SELECT \"Change\" AS \"Value\" FROM ChangeEntities").ToListAsync()).Should().ContainSingle(c => c.Contains("Rgb"));
    }

    /// <summary>A field deleted by one and relabelled by another</summary>
    [Theory, InlineData(true), InlineData(false)]
    public async Task ADefinitionDeletedByOneAndChangedByAnother(bool deleteIsEarlier)
    {
        var (devices, _) = await Start(Texts);
        await using var __ = devices;
        await devices.Sync();
        await devices.AtOnce(deleteIsEarlier, [new DeleteChange<CustomFieldDefinition>(Texts.Id)], [new EditCustomFieldDefinitionChange(Texts.Id, label: "Who")]);
        await devices.ShouldBothHave(async d => [await d.Api.GetCustomFieldDefinitions().CountAsync()], 0);
    }
}
