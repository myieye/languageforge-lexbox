using System.Text.Json;
using System.Text.Json.Nodes;
using LcmCrdt.Changes;
using LcmCrdt.Changes.CustomJsonPatches;
using Microsoft.EntityFrameworkCore;
using MiniLcm.SyncHelpers;
using SIL.Harmony;
using SIL.Harmony.Changes;
using SIL.Harmony.Core;
using SystemTextJsonPatch;
using SystemTextJsonPatch.Operations;

namespace LcmCrdt.Tests.Changes;

public class CustomFieldChangeTests
{
    private static readonly JsonSerializerOptions Options = TestJsonOptions.Harmony();

    private static CustomFieldDefinition Field(string type = CustomFieldType.PlainMultiText, string @class = CustomFieldClass.Sense, string name = "Speaker") => new()
    {
        Id = CustomFieldDefinition.MakeId(@class, type, name), Class = @class, Type = type, Name = name, Label = name, WsSelector = -3, ValuesAreSynced = true
    };

    private static async Task<Entry> Seed(MiniLcmApiFixture device, params CustomFieldDefinition[] fields)
    {
        foreach (var field in fields) await device.Api.CreateCustomFieldDefinition(field);
        return await device.Api.CreateEntry(new Entry
        {
            LexemeForm = { ["en"] = "word" },
            Senses = [new Sense { Id = Guid.NewGuid(), Gloss = { ["en"] = "gloss" }, ExampleSentences = [new ExampleSentence { Id = Guid.NewGuid() }] }]
        });
    }

    private static Task Set(MiniLcmApiFixture device, Entry entry, CustomFieldDefinition field, string ws, string? text)
    {
        CustomFieldText[] texts = [new(field.Id, ws, text is null ? null : new RichString(text, ws))];
        return field.Class switch
        {
            CustomFieldClass.Entry => device.Api.SetCustomFieldTexts<Entry>(entry.Id, entry.Id, texts),
            CustomFieldClass.Sense => device.Api.SetCustomFieldTexts<Sense>(entry.Id, entry.Senses[0].Id, texts),
            _ => device.Api.SetCustomFieldTexts<ExampleSentence>(entry.Id, entry.Senses[0].ExampleSentences[0].Id, texts)
        };
    }

    private static string Describe(CustomFieldValues? values) => values is null ? "null" : string.Join("|", values.Texts.OrderBy(t => t.Key)
        .SelectMany(t => t.Value.OrderBy(v => v.Key.Code).Select(v => $"{v.Key}={v.Value.GetPlainText()}")));

    private static async Task<string[]> Read(MiniLcmApiFixture device, Entry entry)
    {
        var read = await device.Api.GetEntry(entry.Id);
        if (read is null) return [];
        return [Describe(read.CustomFields), .. read.Senses.Select(s => Describe(s.CustomFields)), .. read.Senses.SelectMany(s => s.ExampleSentences).Select(e => Describe(e.CustomFields))];
    }

    private static Task BothHave(TwoDevices devices, Entry entry, string onEntry = "", string onSense = "", string onExample = "") =>
        devices.ShouldBothHave(d => Read(d, entry), onEntry, onSense, onExample);

    public static TheoryData<bool, string> OrdersAndClasses()
    {
        var data = new TheoryData<bool, string>();
        foreach (var order in new[] { true, false })
        foreach (var @class in new[] { CustomFieldClass.Entry, CustomFieldClass.Sense, CustomFieldClass.ExampleSentence })
            data.Add(order, @class);
        return data;
    }

    [Theory]
    [MemberData(nameof(OrdersAndClasses))]
    public async Task EditsOfOneFieldOnTwoDevices(bool order, string @class)
    {
        await using var devices = await TwoDevices.Create();
        var field = Field(@class: @class);
        var entry = await Seed(devices.First, field);
        await devices.Sync();
        Task Expect(string text) => BothHave(devices, entry,
            @class == CustomFieldClass.Entry ? text : "", @class == CustomFieldClass.Sense ? text : "", @class == CustomFieldClass.ExampleSentence ? text : "");

        await Set(devices.First, entry, field, "en", "one");
        await Set(devices.Second, entry, field, "fr", "un");
        await devices.Sync(order);
        await Expect("en=one|fr=un");

        await Set(devices.First, entry, field, "en", "earlier");
        await Set(devices.Second, entry, field, "en", "later");
        await devices.Sync(order);
        await Expect("en=later|fr=un");

        await Set(devices.First, entry, field, "en", null);
        await Set(devices.Second, entry, field, "fr", "deux");
        await devices.Sync(order);
        await Expect("fr=deux");
    }

    [Fact]
    public async Task FieldsThatTwoDevicesAddedOffline_HaveTheSameOrder()
    {
        await using var devices = await TwoDevices.Create();
        for (var i = 0; i < 4; i++)
        {
            await devices.First.Api.CreateCustomFieldDefinition(Field(name: $"first {i}"));
            await devices.Second.Api.CreateCustomFieldDefinition(Field(name: $"second {i}"));
        }

        await devices.Sync();

        var ids = await devices.First.Api.GetCustomFieldDefinitions().Select(f => f.Id).ToArrayAsync();
        ids.Should().HaveCount(8);
        (await devices.Second.Api.GetCustomFieldDefinitions().Select(f => f.Id).ToArrayAsync()).Should().Equal(ids);
    }

    [Theory, InlineData(true), InlineData(false)]
    public async Task ASingleText_NeverHasTwoLanguages(bool order)
    {
        await using var devices = await TwoDevices.Create();
        var field = Field(CustomFieldType.SingleText);
        var entry = await Seed(devices.First, field);
        await devices.Sync();

        await Set(devices.First, entry, field, "en", "one");
        await Set(devices.Second, entry, field, "fr", "un");
        await devices.Sync(order);
        await BothHave(devices, entry, onSense: "fr=un");

        // Clearing the text someone saw doesn't clear the one that replaced it
        await Set(devices.First, entry, field, "en", "two");
        await Set(devices.Second, entry, field, "fr", null);
        await devices.Sync(order);
        await BothHave(devices, entry, onSense: "en=two");
    }

    [Theory, InlineData(true), InlineData(false)]
    public async Task ADeletedField_IgnoresEditsAndStartsEmptyWhenRemade(bool order)
    {
        await using var devices = await TwoDevices.Create();
        var field = Field();
        var entry = await Seed(devices.First, field);
        await Set(devices.First, entry, field, "en", "old");
        await devices.Sync();

        await Set(devices.Second, entry, field, "fr", "offline, before the delete");
        await devices.First.Api.DeleteCustomFieldDefinition(field.Id);
        await Set(devices.Second, entry, field, "en", "offline, after the delete");
        await devices.Sync(order);
        await BothHave(devices, entry);
        (await devices.First.DataModel.GetLatest<Sense>(entry.Senses[0].Id))!.CustomFields!.Texts.Should().BeEmpty();

        await devices.First.Api.CreateCustomFieldDefinition(field);
        await devices.Sync(order);
        await BothHave(devices, entry);
        await devices.ShouldBothHave(d => d.Api.GetCustomFieldDefinitions().ToArrayAsync().AsTask(), field);

        await Set(devices.Second, entry, field, "en", "new");
        await devices.Sync(order);
        await BothHave(devices, entry, onSense: "en=new");
    }

    [Theory, InlineData(true), InlineData(false)]
    public async Task AFieldRemadeBeforeTheOfflineEditArrives_KeepsOnlyEditsAfterIt(bool order)
    {
        await using var devices = await TwoDevices.Create();
        var field = Field();
        var entry = await Seed(devices.First, field);
        await Set(devices.First, entry, field, "en", "old");
        await devices.Sync();

        await devices.First.Api.DeleteCustomFieldDefinition(field.Id);
        await Set(devices.Second, entry, field, "fr", "between");
        await devices.First.Api.CreateCustomFieldDefinition(field);
        await Set(devices.Second, entry, field, "pt", "after");
        await devices.Sync(order);
        await BothHave(devices, entry, onSense: "pt=after");
    }

    [Theory, InlineData(true), InlineData(false)]
    public async Task RemadeWithAnotherType_IsAnotherField(bool order)
    {
        await using var devices = await TwoDevices.Create();
        var (old, remade) = (Field(CustomFieldType.SingleText), Field());
        var entry = await Seed(devices.First, old);
        await Set(devices.First, entry, old, "en", "old");
        await devices.Sync();

        await devices.First.Api.DeleteCustomFieldDefinition(old.Id);
        await devices.First.Api.CreateCustomFieldDefinition(remade);
        await Set(devices.Second, entry, old, "en", "still the old field");
        await devices.Sync(order);
        await BothHave(devices, entry);
        await devices.ShouldBothHave(d => d.Api.GetCustomFieldDefinitions().ToArrayAsync().AsTask(), remade);
    }

    private static readonly Guid FirstList = new("d7f713e8-e8cf-11d3-9764-00c04f186933");
    private static readonly Guid OtherList = new("63403699-07c1-43f3-a47c-069d6e4316e5");

    private static CustomFieldDefinition ListField() => Field("RA", name: "Item") with
    {
        Label = "Label", Help = "help", WsSelector = -4, DestinationClass = "CmPossibility", ListId = FirstList, ValuesAreSynced = false
    };

    [Theory, InlineData(true), InlineData(false)]
    public async Task ANewDefinition_KeepsAllThatFieldWorksSaysAboutIt(bool order)
    {
        await using var devices = await TwoDevices.Create();
        CustomFieldDefinition[] fields =
        [
            ListField(),
            Field("OA", name: "Paragraphs") with { WsSelector = -1, DestinationClass = "StText", ValuesAreSynced = false },
            Field(CustomFieldType.SingleText) with { WsSelector = -2 }
        ];
        foreach (var field in fields) await devices.First.Api.CreateCustomFieldDefinition(field);
        await devices.Sync(order);
        await devices.ShouldBothHave(d => d.Api.GetCustomFieldDefinitions().ToArrayAsync().AsTask(), fields);
    }

    /// <summary>Its class, type and name are the same, so it has the same id</summary>
    [Theory, InlineData(true, true), InlineData(false, true), InlineData(true, false), InlineData(false, false)]
    public async Task AFieldRemadeWithAnotherList_HasThatList(bool order, bool syncedInBetween)
    {
        await using var devices = await TwoDevices.Create();
        var field = ListField();
        await devices.First.Api.CreateCustomFieldDefinition(field);
        await devices.Sync();

        var remade = field with { ListId = OtherList, DestinationClass = "CmPerson" };
        if (syncedInBetween)
        {
            await devices.First.Api.DeleteCustomFieldDefinition(field.Id);
            await devices.First.Api.CreateCustomFieldDefinition(remade);
        }
        else
        {
            // FW Lite never saw it deleted. A create does nothing then, so only the edit can bring the list
            await devices.First.Api.CreateCustomFieldDefinition(remade);
            await devices.Sync(order);
            await devices.ShouldBothHave(d => d.Api.GetCustomFieldDefinitions().ToArrayAsync().AsTask(), field);
            await devices.First.Api.UpdateCustomFieldDefinition(remade);
        }
        await devices.Sync(order);
        await devices.ShouldBothHave(d => d.Api.GetCustomFieldDefinitions().ToArrayAsync().AsTask(), remade);
    }

    /// <summary>For example one keyboard types é as one character and another as two</summary>
    [Theory, InlineData(true), InlineData(false)]
    public async Task ANameSpelledWithOtherCharacters_IsTheSameField(bool order)
    {
        await using var devices = await TwoDevices.Create();
        var (composed, decomposed) = (Field(name: "Caf\u00e9"), Field(name: "Cafe\u0301"));
        composed.Id.Should().Be(new Guid("96a27601-5e03-5d03-9141-99042e355d5e"));
        var entry = await Seed(devices.First);
        await devices.Sync();
        await devices.First.Api.CreateCustomFieldDefinition(composed);
        await devices.Second.Api.CreateCustomFieldDefinition(decomposed);
        await Set(devices.First, entry, composed, "en", "one");
        await Set(devices.Second, entry, decomposed, "fr", "un");
        await devices.Sync(order);
        await BothHave(devices, entry, onSense: "en=one|fr=un");
        await devices.ShouldBothHave(d => d.Api.GetCustomFieldDefinitions().ToArrayAsync().AsTask(), composed);
    }

    [Theory, InlineData(true), InlineData(false)]
    public async Task TwoDevicesThatMakeTheSameField_Agree(bool order)
    {
        await using var devices = await TwoDevices.Create();
        var field = Field();
        var entry = await Seed(devices.First);
        await devices.Sync();
        await devices.First.Api.CreateCustomFieldDefinition(field with { Label = "first" });
        await devices.Second.Api.CreateCustomFieldDefinition(field with { Label = "second" });
        await Set(devices.First, entry, field, "en", "one");
        await Set(devices.Second, entry, field, "fr", "un");
        await devices.Sync(order);
        await BothHave(devices, entry, onSense: "en=one|fr=un");
        await devices.ShouldBothHave(d => d.Api.GetCustomFieldDefinitions().ToArrayAsync().AsTask(), field with { Label = "first" });
    }

    [Theory, InlineData(true), InlineData(false)]
    public async Task ADeletedSense_TakesEditsAndGivesThemBackWhenRestored(bool order)
    {
        await using var devices = await TwoDevices.Create();
        var (onEntry, onSense, deletedField) = (Field(@class: CustomFieldClass.Entry), Field(), Field(name: "Deleted"));
        var entry = await Seed(devices.First, onEntry, onSense, deletedField);
        await Set(devices.First, entry, onEntry, "en", "on the entry");
        await Set(devices.First, entry, onSense, "en", "before");
        await Set(devices.First, entry, deletedField, "en", "gone with its field");
        await devices.Sync();

        await devices.First.Api.DeleteEntry(entry.Id);
        await Set(devices.Second, entry, onSense, "fr", "offline");
        await devices.Second.Api.DeleteCustomFieldDefinition(deletedField.Id);
        await devices.Sync(order);
        (await Read(devices.First, entry)).Should().BeEmpty();

        await Undelete<Entry>(devices.First, entry.Id);
        await Undelete<Sense>(devices.First, entry.Senses[0].Id);
        await Undelete<ExampleSentence>(devices.First, entry.Senses[0].ExampleSentences[0].Id);
        await devices.Sync(order);
        await BothHave(devices, entry, onEntry: "en=on the entry", onSense: "en=before|fr=offline");
    }

    private static async Task Undelete<T>(MiniLcmApiFixture device, Guid id) where T : class, IObjectWithId
    {
        var patch = new JsonPatchDocument<T>();
        patch.Operations.Add(new Operation<T>("replace", "/DeletedAt", null, null));
        IChange change = typeof(T) == typeof(ExampleSentence)
            ? new JsonPatchExampleSentenceChange(id, (JsonPatchDocument<ExampleSentence>)(object)patch)
            : new JsonPatchChange<T>(id, patch);
        await device.DataModel.AddChange(Guid.NewGuid(), change);
    }

    /// <summary>The app restores by creating the object again, and an older app can't send the texts with it</summary>
    [Theory, InlineData(true), InlineData(false)]
    public async Task CreatingADeletedObjectAgain_KeepsItsTexts(bool order)
    {
        await using var devices = await TwoDevices.Create();
        var (onEntry, onSense, onExample) = (Field(@class: CustomFieldClass.Entry), Field(), Field(@class: CustomFieldClass.ExampleSentence));
        var entry = await Seed(devices.First, onEntry, onSense, onExample);
        await Set(devices.First, entry, onEntry, "en", "entry");
        await Set(devices.First, entry, onSense, "en", "sense");
        await Set(devices.First, entry, onExample, "en", "example");
        await devices.Sync();

        await devices.Second.Api.DeleteEntry(entry.Id);
        await Set(devices.First, entry, onSense, "fr", "offline");
        await devices.Second.DataModel.AddChanges(Guid.NewGuid(),
        [
            new CreateEntryChange(entry), new CreateSenseChange(entry.Senses[0], entry.Id), new CreateExampleSentenceChange(entry.Senses[0].ExampleSentences[0], entry.Senses[0].Id)
        ]);
        await devices.Sync(order);
        await BothHave(devices, entry, onEntry: "en=entry", onSense: "en=sense|fr=offline", onExample: "en=example");
    }

    [Theory, InlineData(true), InlineData(false)]
    public async Task CreatingADeletedObjectAgain_WithTextsOfItsOwn_LeavesNoOldOnes(bool oneByOne)
    {
        await using var devices = await TwoDevices.Create();
        CustomFieldDefinition[] fields = [Field(@class: CustomFieldClass.Entry), Field(), Field(@class: CustomFieldClass.ExampleSentence)];
        var seeded = await Seed(devices.First, fields);
        foreach (var field in fields)
        {
            await Set(devices.First, seeded, field, "en", "old");
            await Set(devices.First, seeded, field, "fr", "old");
        }
        var again = (await devices.First.Api.GetEntry(seeded.Id))!;
        IHasCustomFields[] objects = [again, again.Senses[0], again.Senses[0].ExampleSentences[0]];
        foreach (var (obj, field) in objects.Zip(fields)) obj.CustomFields = new() { Texts = { [field.Id] = new() { ["en"] = new RichString("new", "en") } } };
        await devices.First.Api.DeleteEntry(seeded.Id);

        var (sense, example) = (again.Senses[0], again.Senses[0].ExampleSentences[0]);
        if (oneByOne)
        {
            (again.Senses, sense.ExampleSentences) = ([], []);
            await devices.First.Api.CreateEntry(again);
            await devices.First.Api.CreateSense(again.Id, sense);
            await devices.First.Api.CreateExampleSentence(again.Id, sense.Id, example);
        }
        else
        {
            await devices.First.Api.CreateEntry(again);
        }
        await devices.Sync();
        await BothHave(devices, seeded, "en=new", "en=new", "en=new");
    }

    private static async Task<(CustomFieldDefinition[] Fields, Entry AsLastSeen)> SeedWithTexts(TwoDevices devices)
    {
        CustomFieldDefinition[] fields = [Field(@class: CustomFieldClass.Entry), Field(), Field(@class: CustomFieldClass.ExampleSentence)];
        var entry = await Seed(devices.First, fields);
        foreach (var field in fields)
        {
            await Set(devices.First, entry, field, "en", "old");
            await Set(devices.First, entry, field, "fr", "vieux");
        }
        await devices.Sync();
        return (fields, (await devices.First.Api.GetEntry(entry.Id))!);
    }

    private static Entry WithText(Entry entry, CustomFieldDefinition[] fields, string ws, string text)
    {
        entry = entry.Copy();
        IHasCustomFields[] objects = [entry, entry.Senses[0], entry.Senses[0].ExampleSentences[0]];
        foreach (var (obj, field) in objects.Zip(fields)) obj.CustomFields!.Texts[field.Id][ws] = new RichString(text, ws);
        return entry;
    }

    [Theory, InlineData(true), InlineData(false)]
    public async Task RestoringOnTwoDevices_OnlyTheTextsThatSomeoneChangedCount(bool order)
    {
        await using var devices = await TwoDevices.Create();
        var (fields, asLastSeen) = await SeedWithTexts(devices);
        await devices.First.Api.DeleteEntry(asLastSeen.Id);
        await devices.Sync();

        await devices.First.Api.CreateEntry(WithText(asLastSeen, fields, "en", "new"));
        await devices.Second.Api.CreateEntry(WithText(asLastSeen, fields, "fr", "nouveau"));
        await devices.Sync(order);

        const string expected = "en=new|fr=nouveau";
        await BothHave(devices, asLastSeen, expected, expected, expected);
    }

    [Theory, InlineData(true), InlineData(false)]
    public async Task RestoringWithoutKnowingAnEdit_KeepsTheEdit(bool order)
    {
        await using var devices = await TwoDevices.Create();
        var (fields, asLastSeen) = await SeedWithTexts(devices);

        foreach (var field in fields) await Set(devices.First, asLastSeen, field, "en", "edited");
        await devices.Second.Api.DeleteEntry(asLastSeen.Id);
        await devices.Second.Api.CreateEntry(asLastSeen.Copy());
        await devices.Sync(order);

        const string expected = "en=edited|fr=vieux";
        await BothHave(devices, asLastSeen, expected, expected, expected);
    }

    [Fact]
    public async Task RestoringAWordThatWasDeletedAgain_BringsBackWhatWasOnScreen()
    {
        await using var devices = await TwoDevices.Create();
        var (fields, asLastSeen) = await SeedWithTexts(devices);
        await devices.First.Api.DeleteEntry(asLastSeen.Id);
        await devices.First.Api.CreateEntry(WithText(asLastSeen, fields, "en", "new"));
        await devices.First.Api.DeleteEntry(asLastSeen.Id);
        await devices.Sync();

        await devices.Second.Api.CreateEntry(asLastSeen.Copy());
        await devices.Sync();

        const string expected = "en=old|fr=vieux";
        await BothHave(devices, asLastSeen, expected, expected, expected);
    }

    [Fact]
    public async Task ValuesOfUnknownFields_AreIgnored()
    {
        await using var devices = await TwoDevices.Create();
        var (onEntry, date) = (Field(@class: CustomFieldClass.Entry), Field("GenDate"));
        var entry = await Seed(devices.First, onEntry, date);
        var senseId = entry.Senses[0].Id;
        foreach (var fieldId in new[] { Guid.NewGuid(), onEntry.Id, date.Id, entry.Id })
            await devices.First.Api.SetCustomFieldTexts<Sense>(entry.Id, senseId, [new(fieldId, "en", new RichString("text"))]);
        await devices.Sync();
        await BothHave(devices, entry);
    }

    [Fact]
    public async Task MovedObjects_KeepTheirValues()
    {
        await using var devices = await TwoDevices.Create();
        var (onSense, onExample) = (Field(), Field(@class: CustomFieldClass.ExampleSentence));
        var entry = await Seed(devices.First, onSense, onExample);
        await Set(devices.First, entry, onSense, "en", "sense");
        await Set(devices.First, entry, onExample, "en", "example");
        var target = await Seed(devices.First);
        await devices.First.Api.MoveSense(target.Id, entry.Senses[0].Id, new BetweenPosition(target.Senses[0].Id, null), MoveKind.Reparent);
        await devices.Sync();
        await devices.ShouldBothHave(d => Read(d, target), "", "", "en=sense", "", "en=example");
    }

    /// <summary>
    /// Every order in which the commits of three devices can reach a fourth gives what a replay of the whole history gives
    /// </summary>
    [Theory, InlineData(1), InlineData(2), InlineData(3), InlineData(4), InlineData(5), InlineData(6)]
    public async Task RandomEditsInAnyOrderOfArrival_EndLikeAFullReplay(int seed)
    {
        var random = new Random(seed);
        await using var source = MiniLcmApiFixture.Create();
        await source.InitializeAsync();
        CustomFieldDefinition[] fields =
        [
            Field(), Field(CustomFieldType.SingleText), Field(CustomFieldType.RichMultiText), Field(@class: CustomFieldClass.Entry), Field(@class: CustomFieldClass.ExampleSentence)
        ];
        var entry = await Seed(source, fields);
        for (var i = 0; i < 60; i++)
        {
            var field = fields[random.Next(fields.Length)];
            var ws = new[] { "en", "fr", "pt" }[random.Next(3)];
            await (random.Next(15) switch
            {
                0 => source.Api.DeleteCustomFieldDefinition(field.Id),
                1 or 2 => source.Api.CreateCustomFieldDefinition(field),
                3 => source.Api.UpdateCustomFieldDefinition(field with { Label = "label " + i, DestinationClass = i % 3 == 0 ? null : "Class" + i, ListId = i % 3 == 0 ? null : Guid.NewGuid() }),
                4 => Set(source, entry, field, ws, null),
                5 => source.Api.SubmitUpdateSense(entry.Id, entry.Senses[0].Id, new UpdateObjectInput<Sense>().Set(s => s.Gloss["en"], "gloss " + i)),
                6 => source.Api.DeleteSense(entry.Id, entry.Senses[0].Id),
                7 or 8 => RecreateSense(),
                _ => Set(source, entry, field, ws, "text " + i)
            });
        }
        await RecreateSense();
        Task RecreateSense() => source.DataModel.AddChange(Guid.NewGuid(), new CreateSenseChange(entry.Senses[0], entry.Id));
        await source.DataModel.RegenerateSnapshots();
        var expected = await Read(source, entry);
        var expectedFields = await source.Api.GetCustomFieldDefinitions().ToArrayAsync();
        expected.Should().Contain(v => v.Length > 0, "otherwise this tests nothing");

        for (var arrival = 0; arrival < 3; arrival++)
        {
            await using var device = MiniLcmApiFixture.Create(seedWs: false, projectId: source.GetService<CurrentProjectService>().ProjectData.Id);
            await device.InitializeAsync();
            // Read again for each device, because a device attaches its snapshots to them
            var commits = (await source.DataModel.GetChanges(new SyncState(new Dictionary<Guid, long>()))).MissingFromClient.DefaultOrder().ToArray();
            // The project is there first, the edits arrive in batches out of order
            var setup = commits.Take(commits.Length - 61).ToArray();
            await ((ISyncable)device.DataModel).AddRangeFromSync(setup);
            var edits = commits.Skip(setup.Length).ToArray();
            random.Shuffle(edits);
            foreach (var batch in edits.Chunk(random.Next(1, 12)))
                await ((ISyncable)device.DataModel).AddRangeFromSync(batch);

            (await Read(device, entry)).Should().Equal(expected);
            (await device.Api.GetCustomFieldDefinitions().ToArrayAsync()).Should().BeEquivalentTo(expectedFields);
            await device.DataModel.RegenerateSnapshots();
            (await Read(device, entry)).Should().Equal(expected);
        }
    }

    // What is stored in projects for good. If one of these fails, old projects can't be read any more: fix the code, not the text
    public static TheoryData<string, IChange> SerializedChanges()
    {
        var id = new Guid("11111111-1111-1111-1111-111111111111");
        var field = new Guid("22222222-2222-2222-2222-222222222222");
        var text = new RichString("text", "en");
        const string set = "\"FieldId\":\"22222222-2222-2222-2222-222222222222\",\"Ws\":\"en\",\"Text\":{\"Spans\":[{\"Text\":\"text\",\"Ws\":\"en\"}]},\"EntityId\":\"11111111-1111-1111-1111-111111111111\"}";
        return new()
        {
            {
                """{"$type":"CreateCustomFieldDefinitionChange","Class":"LexSense","Type":"MultiUnicode","Name":"Speaker","Label":"Who","Help":"help","WsSelector":-3,"DestinationClass":null,"ListId":null,"ValuesAreSynced":true,"EntityId":"11111111-1111-1111-1111-111111111111"}""",
                new CreateCustomFieldDefinitionChange(id, "LexSense", "MultiUnicode", "Speaker", "Who", "help", -3, null, null, true)
            },
            {
                """{"$type":"CreateCustomFieldDefinitionChange","Class":"LexSense","Type":"RA","Name":"Item","Label":"Item","Help":null,"WsSelector":0,"DestinationClass":"CmPossibility","ListId":"d7f713e8-e8cf-11d3-9764-00c04f186933","ValuesAreSynced":false,"EntityId":"11111111-1111-1111-1111-111111111111"}""",
                new CreateCustomFieldDefinitionChange(id, "LexSense", "RA", "Item", "Item", null, 0, "CmPossibility", FirstList, false)
            },
            {
                """{"$type":"EditCustomFieldDefinitionChange","Label":"Who","Help":null,"WsSelector":-4,"DestinationClass":null,"ListId":null,"ValuesAreSynced":false,"EntityId":"11111111-1111-1111-1111-111111111111"}""",
                new EditCustomFieldDefinitionChange(id, "Who", null, -4, null, null, false)
            },
            {
                """{"$type":"EditCustomFieldDefinitionChange","Label":"Item","Help":"help","WsSelector":0,"DestinationClass":"CmPossibility","ListId":"d7f713e8-e8cf-11d3-9764-00c04f186933","ValuesAreSynced":false,"EntityId":"11111111-1111-1111-1111-111111111111"}""",
                new EditCustomFieldDefinitionChange(id, "Item", "help", 0, "CmPossibility", FirstList, false)
            },
            { """{"$type":"delete:CustomFieldDefinition","EntityId":"11111111-1111-1111-1111-111111111111"}""", new DeleteChange<CustomFieldDefinition>(id) },
            { "{\"$type\":\"SetCustomFieldText:Entry\"," + set, new SetCustomFieldTextChange<Entry>(id, field, "en", text) },
            { "{\"$type\":\"SetCustomFieldText:Sense\"," + set, new SetCustomFieldTextChange<Sense>(id, field, "en", text) },
            { "{\"$type\":\"SetCustomFieldText:ExampleSentence\"," + set, new SetCustomFieldTextChange<ExampleSentence>(id, field, "en", text) },
        };
    }

    [Theory]
    [MemberData(nameof(SerializedChanges))]
    public void SerializedChangesNeverChange(string json, IChange change)
    {
        JsonSerializer.Serialize(change, Options).Should().Be(json);
        var read = JsonSerializer.Deserialize<IChange>(json, Options)!;
        read.Should().BeOfType(change.GetType());
        JsonSerializer.Serialize(read, Options).Should().Be(json);
    }

    /// <summary>From test builds, before the class and list of the values were stored</summary>
    [Fact]
    public void DefinitionChangesWithoutTheClassAndListOfTheValues_AreRead()
    {
        JsonSerializer.Deserialize<IChange>("""{"$type":"CreateCustomFieldDefinitionChange","Class":"LexSense","Type":"RA","Name":"Item","Label":"Item","Help":"help","WsSelector":-3,"ValuesAreSynced":true,"EntityId":"11111111-1111-1111-1111-111111111111"}""", Options)
            .Should().BeOfType<CreateCustomFieldDefinitionChange>().Which.Should().BeEquivalentTo(
                new CreateCustomFieldDefinitionChange(new("11111111-1111-1111-1111-111111111111"), "LexSense", "RA", "Item", "Item", "help", -3, null, null, true));
        JsonSerializer.Deserialize<IChange>("""{"$type":"EditCustomFieldDefinitionChange","Label":"Who","Help":null,"WsSelector":-4,"ValuesAreSynced":true,"EntityId":"11111111-1111-1111-1111-111111111111"}""", Options)
            .Should().BeOfType<EditCustomFieldDefinitionChange>().Which.Should().BeEquivalentTo(
                new EditCustomFieldDefinitionChange(new("11111111-1111-1111-1111-111111111111"), "Who", null, -4, valuesAreSynced: true));
    }

    private const string EditId = "bce3ca36-fddd-5539-8cd4-5c70ecbbf8fc";

    private static string EditJson(string members) => $$"""{"$type":"EditCustomFieldDefinitionChange",{{members}}"EntityId":"{{EditId}}"}""";

    /// <summary>
    /// A member that is missing leaves the field as it is, so that an app that doesn't know a later member doesn't empty it.
    /// Null is something else: no help text. What is read is also sent on, so it must not turn one into the other.
    /// </summary>
    [Theory]
    [InlineData("", "")]
    [InlineData("\"Label\":\"Who\",", "label")]
    [InlineData("\"Help\":null,", "help")]
    [InlineData("\"Help\":\"other\",", "help")]
    [InlineData("\"WsSelector\":0,", "wsSelector")]
    [InlineData("\"DestinationClass\":null,", "destinationClass")]
    [InlineData("\"DestinationClass\":\"CmPerson\",", "destinationClass")]
    [InlineData("\"ListId\":null,", "listId")]
    [InlineData("\"ListId\":\"99999999-0000-0000-0000-000000000001\",", "listId")]
    [InlineData("\"ValuesAreSynced\":false,", "valuesAreSynced")]
    [InlineData("\"Label\":\"Who\",\"AddedByALaterApp\":{\"Text\":null},", "label")]
    public async Task AMemberThatAnEditOfADefinitionLacks_IsUnchanged(string members, string changed)
    {
        await using var device = MiniLcmApiFixture.Create();
        await device.InitializeAsync();
        var field = Field() with { Label = "Speaker's name", Help = "help", DestinationClass = "CmPossibility", ListId = FirstList };
        field.Id.Should().Be(EditId);
        await device.Api.CreateCustomFieldDefinition(field);
        var json = EditJson(members);
        foreach (var options in new[] { Options, TestJsonOptions.Sync() })
        {
            var sentOn = JsonNode.Parse(JsonSerializer.Serialize(JsonSerializer.Deserialize<IChange>(json, options), options))!.AsObject();
            sentOn.Select(m => m.Key.ToLowerInvariant()).Should().BeEquivalentTo(JsonNode.Parse(json)!.AsObject().Select(m => m.Key.ToLowerInvariant()));
        }
        JsonNode.DeepEquals(JsonNode.Parse(JsonSerializer.Serialize(JsonSerializer.Deserialize<IChange>(json, Options), Options)), JsonNode.Parse(json)).Should().BeTrue();

        await device.DataModel.AddChange(Guid.NewGuid(), JsonSerializer.Deserialize<IChange>(json, Options)!);

        var expected = field with
        {
            Label = changed == "label" ? "Who" : field.Label,
            Help = changed != "help" ? field.Help : members.Contains("null") ? null : "other",
            WsSelector = changed == "wsSelector" ? 0 : field.WsSelector,
            DestinationClass = changed != "destinationClass" ? field.DestinationClass : members.Contains("null") ? null : "CmPerson",
            ListId = changed != "listId" ? field.ListId : members.Contains("null") ? null : new("99999999-0000-0000-0000-000000000001"),
            ValuesAreSynced = changed != "valuesAreSynced"
        };
        (await device.Api.GetCustomFieldDefinitions().ToArrayAsync()).Should().Equal(expected);
        await device.DataModel.RegenerateSnapshots();
        (await device.Api.GetCustomFieldDefinitions().ToArrayAsync()).Should().Equal(expected);
    }

    /// <summary>Two edits of different members both stay, in any order of arrival</summary>
    [Theory, InlineData(true), InlineData(false)]
    public async Task EditsOfDifferentMembersOnTwoDevices_BothStay(bool order)
    {
        await using var devices = await TwoDevices.Create();
        var field = Field();
        await Seed(devices.First, field);
        await devices.Sync();
        await devices.First.DataModel.AddChange(Guid.NewGuid(), JsonSerializer.Deserialize<IChange>(EditJson("\"Help\":\"help\","), Options)!);
        await devices.Second.DataModel.AddChange(Guid.NewGuid(), JsonSerializer.Deserialize<IChange>(EditJson("\"Label\":\"Who\","), Options)!);
        await devices.Sync(order);
        await devices.ShouldBothHave(async d => (await d.Api.GetCustomFieldDefinitions().ToArrayAsync()).Select(f => $"{f.Label} {f.Help} {f.WsSelector} {f.ValuesAreSynced}").ToArray(),
            "Who help -3 True");
    }

    [Theory]
    [InlineData("replace", "/CustomFields", null)]
    [InlineData("remove", "/customfields", null)]
    [InlineData("add", "/CustomFields/Texts/bce3ca36-fddd-5539-8cd4-5c70ecbbf8fc", null)]
    [InlineData("move", "/Gloss", "/CustomFields/Texts")]
    public void PatchesOfCustomFields_AreRefused(string op, string path, string? from)
    {
        Refused<Entry>(patch => new JsonPatchChange<Entry>(Guid.NewGuid(), patch));
        Refused<Sense>(patch => new JsonPatchChange<Sense>(Guid.NewGuid(), patch));
        Refused<ExampleSentence>(patch => new JsonPatchExampleSentenceChange(Guid.NewGuid(), patch));

        void Refused<T>(Func<JsonPatchDocument<T>, IChange> create) where T : class
        {
            var patch = new JsonPatchDocument<T>();
            patch.Operations.Add(new Operation<T>(op, path, from));
            FluentActions.Invoking(() => create(patch)).Should().Throw<NotSupportedException>().WithMessage("*custom fields*");
        }
    }

    [Fact]
    public async Task ADefinitionWithAnotherId_IsRefused()
    {
        await using var devices = await TwoDevices.Create();
        await FluentActions.Awaiting(() => devices.First.Api.CreateCustomFieldDefinition(Field() with { Id = Guid.NewGuid() })).Should().ThrowAsync<ArgumentException>();
    }

    /// <summary>As an app from before custom fields stored them, copied from its database</summary>
    [Fact]
    public void ChangesThatAnOlderAppStored_AreRead()
    {
        var options = TestJsonOptions.Harmony();
        var definition = JsonSerializer.Deserialize<IChange>("""
            {"$type":"CreateCustomFieldDefinitionChange","class":"LexEntry","type":"String","name":"Singular","label":"Singular","help":"help","wsSelector":-1,"valuesAreSynced":true,"entityId":"6d94dc7b-fff5-5779-855f-26054e67ed2b"}
            """, options);
        definition.Should().BeOfType<CreateCustomFieldDefinitionChange>().Which.Should().BeEquivalentTo(new CreateCustomFieldDefinitionChange(
            new Guid("6d94dc7b-fff5-5779-855f-26054e67ed2b"), "LexEntry", "String", "Singular", "Singular", "help", -1, null, null, true));

        var text = JsonSerializer.Deserialize<IChange>("""
            {"$type":"SetCustomFieldText:Sense","fieldId":"ec8dfb88-d631-517b-b4dc-1f6cad4cf2f3","ws":"en","text":{"spans":[{"text":"a note","ws":"en"}]},"entityId":"41c948f2-73e7-4a07-b802-1b5434ddcf0b"}
            """, options);
        text.Should().BeOfType<SetCustomFieldTextChange<Sense>>().Which.Should().BeEquivalentTo(new SetCustomFieldTextChange<Sense>(
            new Guid("41c948f2-73e7-4a07-b802-1b5434ddcf0b"), new Guid("ec8dfb88-d631-517b-b4dc-1f6cad4cf2f3"), "en", new RichString("a note", "en")));
    }
}
