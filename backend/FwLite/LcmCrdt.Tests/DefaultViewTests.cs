using System.Text.Json;
using LcmCrdt.Changes;
using LcmCrdt.Tests.LocalSync;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using MiniLcm.Exceptions;
using SIL.Harmony;
using SIL.Harmony.Changes;
using SIL.Harmony.Core;

namespace LcmCrdt.Tests;

/// <summary>The view for everyone who hasn't chosen one (<see cref="ViewAssignment"/>), on several devices of one project</summary>
public class DefaultViewTests : IAsyncLifetime
{
    private const string Lite = nameof(ViewBase.FwLite);
    private const string Classic = nameof(ViewBase.FieldWorks);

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
    private static Task Sync(MiniLcmApiFixture from, MiniLcmApiFixture to) =>
        from.DataModel.SyncWith(new OverJson(to.DataModel, LocalSyncTestHelpers.JsonOptions(to)));

    private Task Sync(bool firstDeviceSyncsFirst = true) => firstDeviceSyncsFirst ? Sync(_first, _second) : Sync(_second, _first);

    private static async Task<string> NewView(MiniLcmApiFixture device, string name = "view") =>
        (await device.Api.CreateCustomView(new CustomView { Name = name, EntryFields = [new ViewField { FieldId = "lexemeForm" }] })).Id.ToString();

    /// <summary>Checks both devices, and again after each has replayed its whole history</summary>
    private async Task BothShouldHave(string? viewId)
    {
        foreach (var device in new[] { _first, _second })
        {
            (await device.Api.GetDefaultView()).Should().Be(viewId);
            await device.DataModel.RegenerateSnapshots();
            (await device.Api.GetDefaultView()).Should().Be(viewId, "replaying everything changes nothing");
            (await device.DbContext.ViewAssignments.CountAsync()).Should().BeLessThanOrEqualTo(1);
        }
    }

    /// <summary>This is stored for ever, in every project. Never change it</summary>
    [Fact]
    public void TheStoredFormat()
    {
        const string everyone = "7a82333b-75cd-41cc-ace5-1a9652551cb8";
        ViewAssignment.EveryoneId.ToString().Should().Be(everyone);
        Enum.GetNames<ViewBase>().Should().Equal("FwLite", "FieldWorks");
        var options = TestJsonOptions.Harmony();
        JsonSerializer.Serialize<IChange>(new SetViewAssignmentChange(ViewAssignment.EveryoneId, Classic), options)
            .Should().Be($$"""{"$type":"SetViewAssignmentChange","ViewId":"FieldWorks","EntityId":"{{everyone}}"}""");
        JsonSerializer.Serialize<IChange>(new SetViewAssignmentChange(ViewAssignment.EveryoneId, null), options)
            .Should().Be($$"""{"$type":"SetViewAssignmentChange","ViewId":null,"EntityId":"{{everyone}}"}""");
        //what the server and the apps that don't know the type keep
        JsonSerializer.Serialize<IChange>(new SetViewAssignmentChange(ViewAssignment.EveryoneId, Classic), TestJsonOptions.Sync())
            .Should().Be($$"""{"$type":"SetViewAssignmentChange","viewId":"FieldWorks","entityId":"{{everyone}}"}""");
        JsonSerializer.Serialize<IChange>(new SetViewAssignmentChange(ViewAssignment.EveryoneId, null), TestJsonOptions.Sync())
            .Should().Be($$"""{"$type":"SetViewAssignmentChange","viewId":null,"entityId":"{{everyone}}"}""");
    }

    [Fact]
    public async Task SettingChangingAndTakingItAway_ReachesTheOtherDevice()
    {
        await BothShouldHave(null);
        var view = await NewView(_first);
        await _first.Api.SetDefaultView(view.ToUpperInvariant());
        await Sync();
        await BothShouldHave(view);
        await _second.Api.SetDefaultView(Classic);
        await Sync();
        await BothShouldHave(Classic);
        await _first.Api.SetDefaultView(null);
        await Sync();
        await BothShouldHave(null);
        await _second.Api.SetDefaultView(Lite);
        await Sync();
        await BothShouldHave(Lite);
    }

    [Theory, InlineData(true), InlineData(false)]
    public async Task TwoManagersOffline_TheLaterOneCounts(bool firstDeviceSyncsFirst)
    {
        var view = await NewView(_first);
        await Sync();
        await _first.Api.SetDefaultView(view);
        await _second.Api.SetDefaultView(Classic);
        await Sync(firstDeviceSyncsFirst);
        await BothShouldHave(Classic);

        await _second.Api.SetDefaultView(Lite);
        await _first.Api.SetDefaultView(view);
        await Sync(firstDeviceSyncsFirst);
        await BothShouldHave(view);
    }

    /// <summary>A commit can arrive long after later ones, through a device that was offline</summary>
    [Fact]
    public async Task EveryOrderOfArrival_GivesOneAnswer()
    {
        var time = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
        var view = Guid.NewGuid();
        string[] commits =
        [
            Commit(0, new CreateCustomViewChange(view, new CustomView { Name = "view" })),
            Commit(1, new SetViewAssignmentChange(ViewAssignment.EveryoneId, view.ToString())),
            Commit(2, new SetViewAssignmentChange(ViewAssignment.EveryoneId, null)),
            Commit(3, new DeleteChange<CustomView>(view)),
            Commit(4, new SetViewAssignmentChange(ViewAssignment.EveryoneId, Classic)),
        ];
        foreach (var order in Orders([1, 2, 4]))
        {
            var device = await NewDevice(Guid.NewGuid());
            //the view's own commits first: Harmony refuses to delete what it never saw
            foreach (var index in new[] { 0, 3 }.Concat(order))
                await ((ISyncable)device.DataModel).AddRangeFromSync([JsonSerializer.Deserialize<Commit>(commits[index], LocalSyncTestHelpers.JsonOptions(device))!]);
            (await device.Api.GetDefaultView()).Should().Be(Classic, string.Join(",", order));
            var snapshot = await device.DataModel.GetLatest<ViewAssignment>(ViewAssignment.EveryoneId);
            await device.DataModel.RegenerateSnapshots();
            (await device.DataModel.GetLatest<ViewAssignment>(ViewAssignment.EveryoneId)).Should().BeEquivalentTo(snapshot);
        }

        string Commit(int minute, IChange change)
        {
            var id = Guid.NewGuid();
            return $$"""
                {"Id":"{{id}}","ClientId":"{{Guid.NewGuid()}}","HybridDateTime":{"DateTime":"{{time.AddMinutes(minute):O}}","Counter":0},"Metadata":{},
                 "ChangeEntities":[{"Index":0,"CommitId":"{{id}}","EntityId":"{{change.EntityId}}","Change":{{JsonSerializer.Serialize(change, TestJsonOptions.Harmony())}}}]}
                """;
        }
    }

    private static IEnumerable<int[]> Orders(int[] items) => items.Length <= 1
        ? [items]
        : items.SelectMany(first => Orders([.. items.Where(i => i != first)]).Select(rest => new[] { first }.Concat(rest).ToArray()));

    /// <summary>Whichever comes first, both devices keep the id of a view that is gone, and the screen shows Lite for that</summary>
    [Theory, InlineData(true), InlineData(false)]
    public async Task TheViewIsDeletedByOneAndMadeTheDefaultByTheOther(bool deletedFirst)
    {
        var view = await NewView(_first);
        await Sync();
        if (deletedFirst) await _first.Api.DeleteCustomView(new Guid(view));
        await _second.Api.SetDefaultView(view);
        if (!deletedFirst) await _first.Api.DeleteCustomView(new Guid(view));
        await Sync();
        await BothShouldHave(view);
        (await _second.Api.GetCustomView(new Guid(view))).Should().BeNull();

        var other = await NewView(_second, "other");
        await _second.Api.SetDefaultView(other);
        await Sync();
        await BothShouldHave(other);
    }

    [Fact]
    public async Task EditingTheView_KeepsItTheDefault()
    {
        var view = await NewView(_first);
        await _first.Api.SetDefaultView(view);
        await Sync();
        await _second.Api.UpdateCustomView((await _second.Api.GetCustomView(new Guid(view)))! with { Name = "renamed" });
        await Sync();
        await BothShouldHave(view);
        (await _first.Api.GetCustomView(new Guid(view)))!.Name.Should().Be("renamed");
    }

    [Theory]
    [InlineData(UserProjectRole.Editor)]
    [InlineData(UserProjectRole.EditorLite)]
    [InlineData(UserProjectRole.Commenter)]
    [InlineData(UserProjectRole.Observer)]
    [InlineData(UserProjectRole.Unknown)]
    public async Task OnlyManagersSetIt_AndEveryoneReadsIt(UserProjectRole role)
    {
        await _first.Api.SetDefaultView(Classic);
        await _first.GetService<CurrentProjectService>().UpdateUserRole(role);
        await _first.Api.Invoking(api => api.SetDefaultView(Lite)).Should().ThrowAsync<UnauthorizedAccessException>();
        (await _first.Api.GetDefaultView()).Should().Be(Classic);
    }

    [Theory, InlineData("fwlite"), InlineData("0"), InlineData(""), InlineData("5f0c1f0e-7f39-4d5e-8a55-0d3f5a0c9b11")]
    public async Task AViewThatDoesNotExist_IsRefused(string viewId)
    {
        await _first.Api.Invoking(api => api.SetDefaultView(viewId)).Should().ThrowAsync<NotFoundException>();
        (await _first.Api.GetDefaultView()).Should().BeNull();
    }

    [Fact]
    public async Task SettingWhatItIs_WritesNothing()
    {
        await _first.Api.SetDefaultView(null);
        await _first.Api.SetDefaultView(Classic);
        await _first.Api.SetDefaultView(Classic);
        (await _first.DbContext.Set<ChangeEntity<IChange>>().ToArrayAsync()).Count(c => c.Change is SetViewAssignmentChange).Should().Be(1);
    }

    /// <summary>What a later version writes for a role or a person must not become everyone's default here, and must not get lost</summary>
    [Fact]
    public async Task AnAssignmentForSomebodyElse_FromALaterVersion_IsNotTheDefault()
    {
        await _first.Api.SetDefaultView(Classic);
        var options = LocalSyncTestHelpers.JsonOptions(_first);
        var change = JsonSerializer.Deserialize<IChange>(
            $$"""{"$type":"SetViewAssignmentChange","ViewId":"FwLite","Role":"Editor","EntityId":"{{Guid.NewGuid()}}"}""", options)!;
        await _first.DataModel.AddChange(Guid.NewGuid(), change);
        await Sync();
        foreach (var device in new[] { _first, _second })
        {
            (await device.Api.GetDefaultView()).Should().Be(Classic);
            var stored = (await device.DbContext.Set<ChangeEntity<IChange>>().ToArrayAsync()).Single(c => c.EntityId == change.EntityId);
            JsonSerializer.Serialize(stored.Change, options).Should().Contain("\"Role\":\"Editor\"");
        }
    }

    /// <summary>A later version may come with another view. This one keeps its name, and a manager can still choose another</summary>
    [Fact]
    public async Task AViewThatOnlyALaterVersionHas_IsKept_AndCanBeReplaced()
    {
        await _first.DataModel.AddChange(Guid.NewGuid(), new SetViewAssignmentChange(ViewAssignment.EveryoneId, "Later"));
        await Sync();
        await BothShouldHave("Later");
        await _second.Api.SetDefaultView(Lite);
        await Sync();
        await BothShouldHave(Lite);
    }

    /// <summary>An app without this change type receives it, goes on working and syncing, and passes it on</summary>
    [Fact]
    public async Task AnOldApp_KeepsSyncing_AndPassesItOn()
    {
        var third = await NewDevice(_first.Api.ProjectData.Id);
        var (oldApp, view) = (_second, await NewView(_first));
        await _first.Api.SetDefaultView(view);
        await SyncWithOldApp(_first);

        (await oldApp.DbContext.Set<ChangeEntity<IChange>>().ToArrayAsync()).Should().ContainSingle(c => c.Change is OpaqueChange);
        (await oldApp.Api.GetDefaultView()).Should().BeNull();
        await oldApp.Api.UpdateCustomView((await oldApp.Api.GetCustomView(new Guid(view)))! with { Name = "edited by the old app" });
        var entry = await oldApp.Api.CreateEntry(new Entry { LexemeForm = { ["en"] = "word" } });
        await oldApp.DataModel.RegenerateSnapshots();

        await SyncWithOldApp(third);
        await SyncWithOldApp(_first);
        foreach (var device in new[] { _first, third })
        {
            (await device.Api.GetDefaultView()).Should().Be(view);
            (await device.Api.GetCustomView(new Guid(view)))!.Name.Should().Be("edited by the old app");
            (await device.Api.GetEntry(entry.Id)).Should().NotBeNull();
        }

        Task SyncWithOldApp(MiniLcmApiFixture device) =>
            device.DataModel.SyncWith(new WithoutViewAssignments(oldApp.DataModel, LocalSyncTestHelpers.JsonOptions(oldApp)));
    }

    /// <summary>The old app stored the changes without applying them. Version 2 is the last release</summary>
    [Theory, InlineData(2), InlineData(LcmCrdtKernel.ViewAssignmentsModelVersion - 1)]
    public async Task WhatAnOldAppStored_IsTheDefaultAfterItsUpdate(int version)
    {
        var view = await NewView(_first);
        await _first.Api.SetDefaultView(Classic);
        await _first.Api.SetDefaultView(view);
        await _first.DbContext.Database.ExecuteSqlAsync($"DELETE FROM ViewAssignment");
        await _first.DbContext.Database.ExecuteSqlAsync($"DELETE FROM Snapshots WHERE TypeName = 'ViewAssignment'");
        (await OlderApp.StoreChanges(_first, version)).Should().BeEquivalentTo(nameof(SetViewAssignmentChange));
        await OlderApp.StoreModelVersion(_first.DataModel, version);
        (await _first.Api.GetDefaultView()).Should().BeNull();

        (await _first.DataModel.ReconcileModelVersions()).StoredVersion.Should().Be(version);

        (await _first.Api.GetDefaultView()).Should().Be(view);
        await Sync();
        await BothShouldHave(view);
    }

    /// <summary>Gives the change a name that the receiving device doesn't know, and its own name back on the way out</summary>
    private class WithoutViewAssignments(ISyncable oldApp, JsonSerializerOptions options) : ISyncable
    {
        private const string UnknownName = "NotKnownYet";

        private T Rename<T>(T value, string from, string to) =>
            JsonSerializer.Deserialize<T>(JsonSerializer.Serialize(value, options).Replace($"\"{from}\"", $"\"{to}\""), options)!;

        public Task<Commit[]> AddRangeFromSync(IEnumerable<Commit> commits) =>
            oldApp.AddRangeFromSync(Rename(commits.ToArray(), nameof(SetViewAssignmentChange), UnknownName));
        public Task<SyncState> GetSyncState() => oldApp.GetSyncState();
        public async Task<ChangesResult<Commit>> GetChanges(SyncState otherHeads) =>
            Rename(await oldApp.GetChanges(otherHeads), UnknownName, nameof(SetViewAssignmentChange));
        public Task<SyncResults> SyncWith(ISyncable remoteModel) => remoteModel.SyncWith(this);
        public Task SyncMany(ISyncable[] remotes) => throw new NotSupportedException();
        public ValueTask<bool> ShouldSync() => ValueTask.FromResult(true);
    }
}
