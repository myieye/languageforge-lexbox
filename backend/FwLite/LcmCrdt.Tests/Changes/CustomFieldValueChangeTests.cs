using System.Text.Json;
using LcmCrdt.Changes;
using Microsoft.EntityFrameworkCore;
using SIL.Harmony;
using SIL.Harmony.Changes;
using SIL.Harmony.Core;

namespace LcmCrdt.Tests.Changes;

public class CustomFieldValueChangeTests
{
    private static readonly Guid List = new("d7f713e8-e8cf-11d3-9764-00c04f186933");

    private static CustomFieldDefinition Field(string type) => new()
    {
        Id = CustomFieldDefinition.MakeId(CustomFieldClass.Sense, type, "F"), Class = CustomFieldClass.Sense, Type = type, Name = "F", Label = "F", ValuesAreSynced = true,
        ListId = type is "RA" or "RC" ? List : null
    };

    private static readonly CustomFieldDefinition Number = Field("Integer"), One = Field("RA"), Many = Field("RC");
    private readonly Guid _a = Guid.NewGuid(), _b = Guid.NewGuid(), _child = Guid.NewGuid();

    private async Task<Guid> Seed(MiniLcmApiFixture device)
    {
        foreach (var field in new[] { Number, One, Many }) await device.Api.CreateCustomFieldDefinition(field);
        await Do(device, new CreateListItemChange(_a, List, null, new() { ["en"] = "a" }, []));
        await Do(device, new CreateListItemChange(_b, List, null, new() { ["en"] = "b" }, []));
        await Do(device, new CreateListItemChange(_child, List, _a, new() { ["en"] = "child" }, []));
        var entry = await device.Api.CreateEntry(new Entry { LexemeForm = { ["en"] = "word" }, Senses = [new Sense { Id = Guid.NewGuid(), Gloss = { ["en"] = "gloss" } }] });
        return entry.Senses[0].Id;
    }

    private static Task Do(MiniLcmApiFixture device, IChange change) => device.DataModel.AddChange(Guid.NewGuid(), change);

    private static Task Items(MiniLcmApiFixture device, Guid sense, CustomFieldDefinition field, Guid[] add, params Guid[] remove) =>
        Do(device, new ChangeCustomFieldItemsChange<Sense>(sense, field.Id, add, remove));

    private async Task<string> Read(MiniLcmApiFixture device, Guid senseId)
    {
        var sense = (await device.Api.GetAllEntries().SelectMany(e => e.Senses.ToAsyncEnumerable()).ToArrayAsync()).SingleOrDefault(s => s.Id == senseId);
        if (sense is null) return "no sense";
        string Names(CustomFieldDefinition field) => string.Join("+", (sense.CustomFields!.Items?.GetValueOrDefault(field.Id) ?? []).Select(i => i == _a ? "a" : i == _b ? "b" : i == _child ? "child" : "?").Order());
        return $"{sense.CustomFields!.Numbers?.GetValueOrDefault(Number.Id) ?? 0} [{Names(One)}] [{Names(Many)}]";
    }

    private async Task BothHave(TwoDevices devices, Guid sense, string expected) => await devices.ShouldBothHave(async d => new[] { await Read(d, sense) }, expected);

    [Theory, InlineData(true), InlineData(false)]
    public async Task EditsOnTwoDevices(bool order)
    {
        await using var devices = await TwoDevices.Create();
        var sense = await Seed(devices.First);
        await devices.Sync();

        await Items(devices.First, sense, Many, [_a]);
        await Items(devices.Second, sense, Many, [_b]);
        await Items(devices.First, sense, One, [_a]);
        await Items(devices.Second, sense, One, [_b]);
        await Do(devices.First, new SetCustomFieldNumberChange<Sense>(sense, Number.Id, 1));
        await Do(devices.Second, new SetCustomFieldNumberChange<Sense>(sense, Number.Id, 2));
        await devices.Sync(order);
        await BothHave(devices, sense, "2 [b] [a+b]");

        // Taking out the item that somebody saw doesn't take out the one that replaced it
        await Items(devices.First, sense, One, [_a], _b);
        await Items(devices.Second, sense, One, [], _b);
        await devices.Sync(order);
        await BothHave(devices, sense, "2 [a] [a+b]");
    }

    [Theory, InlineData(true), InlineData(false)]
    public async Task ADeletedItem_IsTakenOut_AndNotPutInAgain(bool order)
    {
        await using var devices = await TwoDevices.Create();
        var sense = await Seed(devices.First);
        await Items(devices.First, sense, One, [_a]);
        await Items(devices.First, sense, Many, [_a, _b]);
        await devices.Sync();

        await Items(devices.Second, sense, Many, [_child], _a);
        await Items(devices.Second, sense, Many, [_a]);
        await Do(devices.First, new DeleteChange<ListItem>(_a));
        await Items(devices.Second, sense, One, [_a]);
        await Items(devices.Second, sense, Many, [_a]);
        await devices.Sync(order);

        await BothHave(devices, sense, "0 [] [b+child]");
        (await devices.First.Api.GetListItems().SingleAsync(i => i.Id == _child)).ParentId.Should().BeNull();
        // Remade with the same id, as a restored backup does: it doesn't come back by itself
        await Do(devices.First, new CreateListItemChange(_a, List, null, new() { ["en"] = "a" }, []));
        await devices.Sync(order);
        await BothHave(devices, sense, "0 [] [b+child]");
    }

    [Fact]
    public async Task ASenseRestoredAfterItsItemWasDeleted_ComesBackWithoutIt()
    {
        await using var devices = await TwoDevices.Create();
        var sense = await Seed(devices.First);
        await Items(devices.First, sense, Many, [_a, _b]);
        await Do(devices.First, new SetCustomFieldNumberChange<Sense>(sense, Number.Id, 5));
        var entry = await devices.First.Api.GetAllEntries().SingleAsync();
        await devices.First.Api.DeleteSense(entry.Id, sense);
        await Do(devices.First, new DeleteChange<ListItem>(_a));
        await Do(devices.First, new CreateSenseChange(entry.Senses[0], entry.Id));
        await devices.Sync();
        await BothHave(devices, sense, "5 [] [b]");
    }

    [Fact]
    public async Task ADeletedField_TakesItsValuesAlong_AndATypeTakesOnlyItsOwnKind()
    {
        await using var devices = await TwoDevices.Create();
        var sense = await Seed(devices.First);
        await Items(devices.First, sense, Many, [_a, Guid.NewGuid()]);
        await Items(devices.First, sense, Number, [_a]);
        await Do(devices.First, new SetCustomFieldNumberChange<Sense>(sense, Many.Id, 5));
        await Do(devices.First, new SetCustomFieldNumberChange<Sense>(sense, Guid.NewGuid(), 5));
        await devices.Sync();
        await BothHave(devices, sense, "0 [] [a]");
        await devices.First.Api.DeleteCustomFieldDefinition(Many.Id);
        await Items(devices.Second, sense, Many, [_b]);
        await devices.Sync();
        await BothHave(devices, sense, "0 [] []");
        (await devices.First.DataModel.GetLatest<Sense>(sense))!.CustomFields!.GetReferences().Should().BeEmpty();
    }

    [Theory, InlineData(1), InlineData(2), InlineData(3), InlineData(4), InlineData(5), InlineData(6)]
    public async Task AnyOrderOfArrival_EndsLikeAFullReplay(int seed)
    {
        var random = new Random(seed);
        await using var source = MiniLcmApiFixture.Create();
        await source.InitializeAsync();
        var sense = await Seed(source);
        var entry = await source.Api.GetAllEntries().SingleAsync();
        Guid[] items = [_a, _b, _child];
        for (var i = 0; i < 60; i++)
        {
            var item = items[random.Next(3)];
            var field = random.Next(2) == 0 ? One : Many;
            await (random.Next(12) switch
            {
                0 => Do(source, new DeleteChange<ListItem>(item)),
                1 or 2 => Do(source, new CreateListItemChange(item, List, item == _child ? _a : null, new() { ["en"] = "again" }, [])),
                3 => Do(source, new EditListItemChange(item, List, item == _child ? _b : null, new() { ["en"] = "name " + i }, [])),
                4 => source.Api.DeleteCustomFieldDefinition(field.Id),
                5 or 6 => source.Api.CreateCustomFieldDefinition(field),
                7 => Do(source, new DeleteChange<Sense>(sense)),
                8 => Do(source, new CreateSenseChange(entry.Senses[0], entry.Id)),
                9 => Do(source, new SetCustomFieldNumberChange<Sense>(sense, Number.Id, i)),
                10 => Items(source, sense, field, [], item),
                _ => Items(source, sense, field, [item, items[random.Next(3)]])
            });
        }
        await Do(source, new CreateSenseChange(entry.Senses[0], entry.Id));
        await source.DataModel.RegenerateSnapshots();
        var expected = await Read(source, sense);
        Console.WriteLine($"CFV {seed}: {expected}");

        await using var device = MiniLcmApiFixture.Create(seedWs: false, projectId: source.GetService<CurrentProjectService>().ProjectData.Id);
        await device.InitializeAsync();
        var commits = (await source.DataModel.GetChanges(new SyncState(new Dictionary<Guid, long>()))).MissingFromClient.DefaultOrder().ToArray();
        var setup = commits.Take(commits.Length - 61).ToArray();
        await ((ISyncable)device.DataModel).AddRangeFromSync(setup);
        var edits = commits.Skip(setup.Length).ToArray();
        random.Shuffle(edits);
        foreach (var batch in edits.Chunk(random.Next(1, 12))) await ((ISyncable)device.DataModel).AddRangeFromSync(batch);
        (await Read(device, sense)).Should().Be(expected);
        await device.DataModel.RegenerateSnapshots();
        (await Read(device, sense)).Should().Be(expected);
    }

    /// <summary>An app from before this keeps the changes, and its own work on the same sense goes on</summary>
    [Fact]
    public async Task ValuesStoredByAnOlderApp_AreAppliedAfterTheUpgrade()
    {
        await using var fixture = MiniLcmApiFixture.Create();
        await fixture.InitializeAsync();
        var sense = await Seed(fixture);
        await Items(fixture, sense, One, [_child]);
        await Items(fixture, sense, Many, [_a, _b]);
        await Do(fixture, new SetCustomFieldNumberChange<Sense>(sense, Number.Id, 195002032));
        await Do(fixture, new EditListItemChange(_a, List, null, new() { ["en"] = "renamed" }, []));
        var entry = await fixture.Api.GetAllEntries().SingleAsync();
        await fixture.Api.UpdateSense(entry.Id, sense, new UpdateObjectInput<Sense>().Set(s => s.Gloss["en"], "edited"));

        await fixture.DbContext.Database.ExecuteSqlAsync($"DELETE FROM \"ListItem\"");
        await fixture.DbContext.Database.ExecuteSqlAsync($"DELETE FROM \"Snapshots\" WHERE \"TypeName\" = 'ListItem'");
        await fixture.DbContext.Database.ExecuteSqlAsync($"UPDATE \"Snapshots\" SET \"Entity\" = json_remove(\"Entity\", '$.Obj.CustomFields.Numbers', '$.Obj.CustomFields.Items') WHERE \"TypeName\" = 'Sense'");
        await fixture.DbContext.Database.ExecuteSqlRawAsync("UPDATE \"Sense\" SET \"CustomFields\" = '{{}}'");
        var version = LcmCrdtKernel.CustomFieldValuesModelVersion - 1;
        (await OlderApp.StoreChanges(fixture, version)).Should().BeEquivalentTo("CreateListItemChange", "EditListItemChange", "ChangeCustomFieldItems:Sense", "SetCustomFieldNumber:Sense");
        await OlderApp.StoreModelVersion(fixture.DataModel, version);
        (await Read(fixture, sense)).Should().Be("0 [] []");

        await fixture.DataModel.ReconcileModelVersions();

        (await Read(fixture, sense)).Should().Be("195002032 [child] [a+b]");
        (await fixture.Api.GetAllEntries().SingleAsync()).Senses[0].Gloss["en"].Should().Be("edited");
        (await fixture.Api.GetListItems().SingleAsync(i => i.Id == _a)).Name["en"].Should().Be("renamed");
    }

    /// <summary>
    /// The sync leaves out what FW Lite has as objects of its own. If a later version makes another kind of object with the id of a list item, this is what happens
    /// </summary>
    [Fact]
    public async Task AnIdThatAnotherKindOfObjectHas()
    {
        await using var fixture = MiniLcmApiFixture.Create();
        await fixture.InitializeAsync();
        var noun = await fixture.Api.CreatePartOfSpeech(new PartOfSpeech { Id = Guid.NewGuid(), Name = { ["en"] = "noun" } });
        var create = await Record.ExceptionAsync(() => Do(fixture, new CreateListItemChange(noun.Id, List, null, new() { ["en"] = "item" }, [])));
        var edit = await Record.ExceptionAsync(() => Do(fixture, new EditListItemChange(noun.Id, List, null, new() { ["en"] = "item" }, [])));
        Console.WriteLine($"CFV create: {create?.GetType().Name} {create?.Message}; edit: {edit?.GetType().Name} {edit?.Message}; {(await fixture.Api.GetPartOfSpeech(noun.Id))?.Name["en"]}, {await fixture.Api.GetListItems().CountAsync()} items");
    }

    /// <summary>Stored for good if this is released</summary>
    [Fact]
    public void SerializedChanges()
    {
        var id = new Guid("11111111-1111-1111-1111-111111111111");
        var other = new Guid("22222222-2222-2222-2222-222222222222");
        (IChange, string)[] changes =
        [
            (new SetCustomFieldNumberChange<Sense>(id, other, 195002032),
                """{"$type":"SetCustomFieldNumber:Sense","FieldId":"22222222-2222-2222-2222-222222222222","Number":195002032,"EntityId":"11111111-1111-1111-1111-111111111111"}"""),
            (new ChangeCustomFieldItemsChange<Entry>(id, other, [id], []),
                """{"$type":"ChangeCustomFieldItems:Entry","FieldId":"22222222-2222-2222-2222-222222222222","Add":["11111111-1111-1111-1111-111111111111"],"Remove":[],"EntityId":"11111111-1111-1111-1111-111111111111"}"""),
            (new CreateListItemChange(id, other, null, new() { ["en"] = "name" }, []),
                """{"$type":"CreateListItemChange","ListId":"22222222-2222-2222-2222-222222222222","ParentId":null,"Name":{"en":"name"},"Abbreviation":{},"EntityId":"11111111-1111-1111-1111-111111111111"}""")
        ];
        foreach (var (change, json) in changes)
        {
            JsonSerializer.Serialize(change, TestJsonOptions.Harmony()).Should().Be(json);
            JsonSerializer.Deserialize<IChange>(json, TestJsonOptions.Harmony()).Should().BeEquivalentTo(change, o => o.PreferringRuntimeMemberTypes());
        }
        JsonSerializer.Serialize(new CustomFieldValues()).Should().Be("""{"Texts":{}}""", "values of projects without such fields stay as they are");
    }
}
