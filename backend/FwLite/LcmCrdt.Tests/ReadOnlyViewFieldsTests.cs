using System.Text.Json;
using LcmCrdt.Changes;
using LcmCrdt.Tests.LocalSync;
using MiniLcm.Tests;
using Microsoft.EntityFrameworkCore;
using SIL.Harmony;
using SIL.Harmony.Changes;
using SIL.Harmony.Core;

namespace LcmCrdt.Tests;

/// <summary>Fields that a custom view shows without letting them be edited, on several devices with newer and older apps</summary>
public class ReadOnlyViewFieldsTests : IAsyncLifetime
{
    private readonly List<MiniLcmApiFixture> _devices = [];
    private MiniLcmApiFixture _first = null!;
    private MiniLcmApiFixture _second = null!;

    public async Task InitializeAsync()
    {
        _first = await NewDevice(Guid.NewGuid(), seedWs: true);
        _second = await NewDevice(_first.Api.ProjectData.Id);
    }

    public async Task DisposeAsync()
    {
        foreach (var device in _devices) await device.DisposeAsync();
    }

    private async Task<MiniLcmApiFixture> NewDevice(Guid projectId, bool seedWs = false)
    {
        var device = MiniLcmApiFixture.Create(seedWs, projectId);
        _devices.Add(device);
        await device.InitializeAsync();
        await device.GetService<CurrentProjectService>().UpdateUserRole(UserProjectRole.Manager);
        return device;
    }

    /// <summary>The commits go over JSON, as they do on their way through the server</summary>
    private Task Sync() => _first.DataModel.SyncWith(new OverJson(_second.DataModel, LocalSyncTestHelpers.JsonOptions(_second)));

    private static ViewField[] Fields(params string[] ids) =>
        [.. ids.Select(id => new ViewField { FieldId = id.TrimEnd('!'), IsReadOnly = id.EndsWith('!') })];

    /// <summary>The fields of the entry, the sense and the example, with ! behind the read-only ones</summary>
    private static string Show(CustomView view) => string.Join(" | ", new[] { view.EntryFields, view.SenseFields, view.ExampleFields }
        .Select(fields => string.Join(' ', fields.Select(f => f.FieldId + (f.IsReadOnly ? "!" : "")))));

    private static CustomView NewView() => new()
    {
        Name = "view",
        EntryFields = Fields("lexemeForm!", "note"),
        SenseFields = Fields("gloss!", "definition"),
        ExampleFields = Fields("sentence!"),
    };

    private static async Task<string> Get(MiniLcmApiFixture device, Guid id) => Show((await device.Api.GetCustomView(id))!);

    private static async Task Edit(MiniLcmApiFixture device, Guid id, Func<CustomView, CustomView> edit) =>
        await device.Api.UpdateCustomView(edit((await device.Api.GetCustomView(id))!));

    private async Task BothShouldHave(Guid id, string expected)
    {
        foreach (var device in new[] { _first, _second })
        {
            (await Get(device, id)).Should().Be(expected);
            await device.DataModel.RegenerateSnapshots();
            (await Get(device, id)).Should().Be(expected, "replaying everything changes nothing");
        }
    }

    private const string Id = "5f0c1f0e-7f39-4d5e-8a55-0d3f5a0c9b11";
    // What the release of December 1 stores and sends
    private const string OldCreate = $$"""{"$type":"CreateCustomViewChange","Name":"view","Base":"FwLite","EntryFields":[{"FieldId":"lexemeForm"},{"FieldId":"note"}],"SenseFields":[{"FieldId":"gloss"}],"ExampleFields":[],"Vernacular":null,"Analysis":null,"EntityId":"{{Id}}"}""";
    private const string OldEdit = $$"""{"$type":"EditCustomViewChange","Name":"renamed by an old app","Base":"FwLite","EntryFields":[{"FieldId":"lexemeForm"},{"FieldId":"citationForm"}],"SenseFields":[{"FieldId":"gloss"}],"ExampleFields":[],"Vernacular":null,"Analysis":null,"EntityId":"{{Id}}"}""";

    /// <summary>This is stored for ever, in every project. Never change it</summary>
    [Fact]
    public void TheStoredFormat()
    {
        var view = NewView() with { ExampleFields = Fields("sentence") };
        var options = TestJsonOptions.Harmony();
        var create = JsonSerializer.Serialize<IChange>(new CreateCustomViewChange(new Guid(Id), view), options);
        create.Should().Contain("""
            "ReadOnlyEntryFields":["lexemeForm"],"ReadOnlySenseFields":["gloss"]
            """).And.NotContain("ReadOnlyExampleFields").And.NotContain("IsReadOnly");
        var edit = JsonSerializer.Serialize<IChange>(new EditCustomViewChange(new Guid(Id), view, NewView()), TestJsonOptions.Sync());
        edit.Should().Contain("\"readOnlyExampleFields\":[]").And.NotContain("readOnlyEntryFields").And.NotContain("readOnlySenseFields").And.NotContain("isReadOnly");
    }

    [Fact]
    public void AViewWithoutReadOnlyFields_IsStoredAsBefore()
    {
        var options = TestJsonOptions.Harmony();
        foreach (var stored in new[] { OldCreate, OldEdit })
        {
            var change = JsonSerializer.Deserialize<IChange>(stored, options)!;
            JsonSerializer.Serialize(change, options).Should().Be(stored);
        }
        var view = new CustomView { Name = "view", EntryFields = Fields("lexemeForm", "note"), SenseFields = Fields("gloss") };
        JsonSerializer.Serialize<IChange>(new CreateCustomViewChange(new Guid(Id), view), options).Should().Be(OldCreate);
    }

    [Fact]
    public async Task MarkingAndUnmarking_ReachesTheOtherDevice()
    {
        var id = (await _first.Api.CreateCustomView(NewView())).Id;
        await Sync();
        await BothShouldHave(id, "lexemeForm! note | gloss! definition | sentence!");
        await Edit(_second, id, v => v with { EntryFields = Fields("lexemeForm", "note!"), SenseFields = Fields("gloss", "definition") });
        await Sync();
        await BothShouldHave(id, "lexemeForm note! | gloss definition | sentence!");
    }

    /// <summary>An app from before this sends the whole view without the marks. The fields it still shows keep theirs</summary>
    [Fact]
    public async Task AnOldAppEditsTheView_TheMarksStay()
    {
        var options = TestJsonOptions.Harmony();
        await _first.DataModel.AddChange(Guid.NewGuid(), JsonSerializer.Deserialize<IChange>(OldCreate, options)!);
        await Edit(_first, new Guid(Id), v => v with { EntryFields = Fields("lexemeForm!", "note!") });
        await _first.DataModel.AddChange(Guid.NewGuid(), JsonSerializer.Deserialize<IChange>(OldEdit, options)!);
        await Sync();
        await BothShouldHave(new Guid(Id), "lexemeForm! citationForm | gloss | ");
        (await _second.Api.GetCustomView(new Guid(Id)))!.Name.Should().Be("renamed by an old app");
    }

    /// <summary>The old app gets the marks, can't apply them, edits the view, and still passes the marks on to a third device</summary>
    [Fact]
    public async Task AnOldApp_KeepsSyncing_AndPassesTheMarksOn()
    {
        var oldApp = _second;
        var third = await NewDevice(_first.Api.ProjectData.Id);
        var id = (await _first.Api.CreateCustomView(NewView())).Id;
        await SyncWithOldApp(_first);
        (await Get(oldApp, id)).Should().Be("lexemeForm note | gloss definition | sentence");

        await Edit(oldApp, id, v => v with { Name = "renamed", SenseFields = Fields("gloss", "partOfSpeechId") });
        await SyncWithOldApp(third);
        await SyncWithOldApp(_first);
        foreach (var device in new[] { _first, third })
        {
            (await Get(device, id)).Should().Be("lexemeForm! note | gloss! partOfSpeechId | sentence!");
            (await device.Api.GetCustomView(id))!.Name.Should().Be("renamed");
        }

        Task SyncWithOldApp(MiniLcmApiFixture device) =>
            device.DataModel.SyncWith(new WithoutReadOnlyFields(oldApp.DataModel, LocalSyncTestHelpers.JsonOptions(oldApp)));
    }

    /// <summary>The old app stored the marks as they came from the server, without applying them. Version 2 is the last release</summary>
    [Theory]
    [InlineData(2, true), InlineData(LcmCrdtKernel.ReadOnlyViewFieldsModelVersion - 1, true)]
    [InlineData(2, false), InlineData(LcmCrdtKernel.ReadOnlyViewFieldsModelVersion - 1, false)]
    public async Task WhatAnOldAppStored_IsReadOnlyAfterItsUpdate(int version, bool createdByOldApp)
    {
        var id = (await _first.Api.CreateCustomView(createdByOldApp ? NewView() with { SenseFields = [], ExampleFields = [] } : NewView())).Id;
        //then only the edit is newer than the old app
        if (createdByOldApp) await _first.DbContext.Database.ExecuteSqlAsync($"UPDATE ChangeEntities SET AuthoredModelVersion = {version}");
        await Edit(_first, id, v => v with { EntryFields = Fields("lexemeForm!", "note!") });
        foreach (var entity in await _first.DbContext.Set<ChangeEntity<IChange>>().Where(c => c.EntityId == id).ToArrayAsync())
            await OlderApp.StoreChange(_first, entity, JsonSerializer.Serialize(entity.Change, TestJsonOptions.Sync()));
        foreach (var table in new[] { "Snapshots", "CustomView" })
        {
            var column = table == "Snapshots" ? "Entity" : "EntryFields";
#pragma warning disable EF1002 // only constants
            await _first.DbContext.Database.ExecuteSqlRawAsync($"UPDATE {table} SET {column} = replace(replace({column}, ',\"IsReadOnly\":true', ''), ',\"isReadOnly\":true', '')");
#pragma warning restore EF1002
        }
        await OlderApp.StoreModelVersion(_first.DataModel, version);
        (await _first.Api.GetCustomView(id))!.EntryFields.Should().NotContain(f => f.IsReadOnly);

        (await _first.DataModel.ReconcileModelVersions()).StoredVersion.Should().Be(version);

        var expected = createdByOldApp ? "lexemeForm! note! |  | " : "lexemeForm! note! | gloss! definition | sentence!";
        (await Get(_first, id)).Should().Be(expected);
        await Sync();
        await BothShouldHave(id, expected);
    }

    /// <summary>As for everything in a view the later edit counts, but one that doesn't touch the marks leaves them alone</summary>
    [Theory, InlineData(true), InlineData(false)]
    public async Task TwoManagersOffline(bool marksFirst)
    {
        var id = (await _first.Api.CreateCustomView(NewView())).Id;
        await Sync();
        if (marksFirst) await Mark();
        await Edit(_second, id, v => v with { Name = "renamed" });
        if (!marksFirst) await Mark();
        await Sync();
        await BothShouldHave(id, "lexemeForm! note! | gloss! definition | sentence!");
        (await _first.Api.GetCustomView(id))!.Name.Should().Be(marksFirst ? "renamed" : "view");

        await Edit(_first, id, v => v with { EntryFields = Fields("lexemeForm", "note") });
        await Edit(_second, id, v => v with { EntryFields = Fields("lexemeForm!", "note") });
        await Sync();
        await BothShouldHave(id, "lexemeForm! note | gloss! definition | sentence!");

        Task Mark() => Edit(_first, id, v => v with { EntryFields = Fields("lexemeForm!", "note!") });
    }

    /// <summary>Hiding or showing a field isn't a change of the marks, although fewer fields have one afterwards</summary>
    [Fact]
    public async Task HidingAMarkedField_KeepsWhatAnotherManagerMarked()
    {
        var id = (await _first.Api.CreateCustomView(NewView())).Id;
        await Sync();
        await Edit(_first, id, v => v with { EntryFields = Fields("lexemeForm!", "note!") });
        await Edit(_second, id, v => v with { EntryFields = Fields("note", "citationForm") });
        await Sync();
        await BothShouldHave(id, "note! citationForm | gloss! definition | sentence!");
    }

    /// <summary>The form was open while the marks of another manager arrived</summary>
    [Fact]
    public async Task ARenameInAFormOpenedBeforeASync_KeepsTheMarksThatArrived()
    {
        var id = (await _first.Api.CreateCustomView(NewView())).Id;
        await Sync();
        var opened = (await _second.Api.GetCustomView(id))!;
        await Edit(_first, id, v => v with { EntryFields = Fields("lexemeForm", "note!") });
        await Sync();
        // As the form does it, through everything that is around the api
        var api = TestMiniLcmWrappers.CreateUserFacingWrappers().Apply(_second.Api, null!);
        await api.UpdateCustomView(opened with { Name = "renamed" }, opened);
        await Sync();
        await BothShouldHave(id, "lexemeForm note! | gloss! definition | sentence!");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AViewThatAnotherManagerDeleted_StaysDeleted(bool deletedFirst)
    {
        var id = (await _first.Api.CreateCustomView(NewView())).Id;
        await Sync();
        if (deletedFirst) await _first.Api.DeleteCustomView(id);
        await Edit(_second, id, v => v with { EntryFields = Fields("lexemeForm!", "note!") });
        if (!deletedFirst) await _first.Api.DeleteCustomView(id);
        await Sync();
        foreach (var device in _devices)
        {
            (await device.Api.GetCustomView(id)).Should().BeNull();
            await device.DataModel.RegenerateSnapshots();
            (await device.Api.GetCustomView(id)).Should().BeNull();
        }
    }

    /// <summary>What else can be in the stored lists: ids that the view doesn't show, ids nobody knows, one twice, and null for a missing list</summary>
    [Fact]
    public async Task MarksOfFieldsThatAreNotShown_AreIgnored_AndNullMeansLeftOut()
    {
        var options = TestJsonOptions.Harmony();
        var id = new Guid(Id);
        await Add(OldCreate.Replace("\"EntityId\"", """
            "ReadOnlyEntryFields":["note","note","citationForm","custom-5f0c1f0e-7f39-4d5e-8a55-0d3f5a0c9b11"],"ReadOnlySenseFields":null,"EntityId"
            """));
        (await Get(_first, id)).Should().Be("lexemeForm note! | gloss | ");
        await Add(OldEdit.Replace("\"EntityId\"", "\"ReadOnlyEntryFields\":null,\"EntityId\"").Replace("citationForm", "note"));
        (await Get(_first, id)).Should().Be("lexemeForm note! | gloss | ");
        // A field that was hidden comes back without a mark, also when the old list had its id
        await Add(OldEdit);
        (await Get(_first, id)).Should().Be("lexemeForm citationForm | gloss | ");
        await Add(OldEdit.Replace("citationForm", "note"));
        await Sync();
        await BothShouldHave(id, "lexemeForm note | gloss | ");

        Task Add(string json) => _first.DataModel.AddChange(Guid.NewGuid(), JsonSerializer.Deserialize<IChange>(json, options)!);
    }

    /// <summary>
    /// The room that is left: a member of its own for each later setting is kept, whatever it holds, and read-only works beside it.
    /// The lists that exist can never hold anything but ids: then the whole change can't be read
    /// </summary>
    [Fact]
    public void ALaterSettingIsKept_ButTheShapeOfTheListsIsForEver()
    {
        var options = TestJsonOptions.Harmony();
        var later = Read("""
            "ReadOnlyEntryFields":["note"],"FillableEntryFields":["note"],"EntryFieldSettings":{"note":{"Rows":3}},
            """);
        later.Should().BeOfType<EditCustomViewChange>().Which.ReadOnlyEntryFields.Should().Equal("note");
        JsonSerializer.Serialize(later, options).Should().Contain("\"FillableEntryFields\":[\"note\"]").And.Contain("\"EntryFieldSettings\":{\"note\":{\"Rows\":3}}");
        Read("\"ReadOnlyEntryFields\":[{\"FieldId\":\"note\"}],").Should().BeOfType<OpaqueChange>();

        IChange Read(string members) => JsonSerializer.Deserialize<IChange>(OldEdit.Replace("\"EntityId\"", members + "\"EntityId\""), options)!;
    }

    /// <summary>Hands the marks over under a name that the receiving device doesn't know, and gives them their own name back on the way out</summary>
    private class WithoutReadOnlyFields(ISyncable oldApp, JsonSerializerOptions options) : ISyncable
    {
        private T Rename<T>(T value, string from, string to) =>
            JsonSerializer.Deserialize<T>(JsonSerializer.Serialize(value, options).Replace($"\"{from}", $"\"{to}"), options)!;

        public Task<Commit[]> AddRangeFromSync(IEnumerable<Commit> commits) =>
            oldApp.AddRangeFromSync(Rename(commits.ToArray(), "ReadOnly", "NotKnownYet"));
        public Task<SyncState> GetSyncState() => oldApp.GetSyncState();
        public async Task<ChangesResult<Commit>> GetChanges(SyncState otherHeads) =>
            Rename(await oldApp.GetChanges(otherHeads), "NotKnownYet", "ReadOnly");
        public Task<SyncResults> SyncWith(ISyncable remoteModel) => remoteModel.SyncWith(this);
        public Task SyncMany(ISyncable[] remotes) => throw new NotSupportedException();
        public ValueTask<bool> ShouldSync() => ValueTask.FromResult(true);
    }
}
