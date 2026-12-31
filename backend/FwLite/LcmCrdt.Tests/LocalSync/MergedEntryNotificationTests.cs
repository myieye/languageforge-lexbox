using FwLiteShared.Events;
using FwLiteShared.LocalSync;
using LcmCrdt.LocalSync;
using LcmCrdt.Merging;
using static LcmCrdt.Tests.LocalSync.LocalSyncTestHelpers;

namespace LcmCrdt.Tests.LocalSync;

/// <summary>An open editor only stops saving to a word when it hears that the word is gone</summary>
public class MergedEntryNotificationTests : IAsyncLifetime
{
    private static readonly Guid ProjectId = Guid.Parse("5b0a6f1e-6c1d-4a55-9d0f-3f4c7f1c2a11");
    private readonly MiniLcmApiFixture _other = CreateFixture(ProjectId);
    private readonly MiniLcmApiFixture _local = CreateFixture(ProjectId, seedWs: false);
    private Entry _source = null!;
    private Entry _target = null!;

    public async Task InitializeAsync()
    {
        await _other.InitializeAsync();
        await _local.InitializeAsync();
        await MakeEditor(_other, "other-user");
        await MakeEditor(_local, "local-user");
        _source = await _other.Api.CreateEntry(new Entry { LexemeForm = { ["en"] = "apple" }, Senses = [new Sense { Gloss = { ["en"] = "fruit" } }] });
        _target = await _other.Api.CreateEntry(new Entry { LexemeForm = { ["en"] = "apple" } });
        await _local.DataModel.SyncWith(OverOther());
    }

    public async Task DisposeAsync()
    {
        await _local.DisposeAsync();
        await _other.DisposeAsync();
    }

    private OverJson OverOther() => new(_other.DataModel, JsonOptions(_other));

    private async Task<EntriesChangedEvent> PublishedBySync() => (await AllPublishedBySync()).Should().ContainSingle().Subject;

    private async Task<EntriesChangedEvent[]> AllPublishedBySync()
    {
        var events = new List<EntriesChangedEvent>();
        var project = _local.GetService<CurrentProjectService>().Project;
        using (_local.GetService<ProjectEventBus>().OnEntriesChanged(project).Subscribe(events.Add))
        {
            var identity = await _other.GetService<ProjectIdentityService>().GetIdentity();
            (await _local.GetService<LocalSyncService>().SyncWith(OverOther(), identity)).Synced.Should().BeTrue();
        }
        return [.. events];
    }

    [Fact]
    public async Task AMergedEntryThatArrives_CountsAsDeleted()
    {
        await _other.Api.MergeEntries(_source, _target, _target);

        var published = await PublishedBySync();

        (await _local.Api.GetEntry(_source.Id)).Should().BeNull();
        published.DeletedEntryIds.Should().Equal(_source.Id);
        published.ChangedEntryIds.Should().Contain(_target.Id).And.NotContain(_source.Id);
    }

    [Fact]
    public async Task AMergeThatIsUndoneInTheSameSync_CountsAsChanged()
    {
        await _other.Api.MergeEntries(_source, _target, _target);
        await _other.Api.UndoMergeEntries(_source.Id);

        var published = await PublishedBySync();

        (await _local.Api.GetEntry(_source.Id)).Should().NotBeNull();
        published.DeletedEntryIds.Should().BeEmpty();
        published.ChangedEntryIds.Should().Contain([_source.Id, _target.Id]);
    }

    /// <summary>Somebody else merged another entry into the one that went here. Nothing of the entry that stayed here arrives, but it loses what it got</summary>
    [Fact]
    public async Task AMergeThatTurnsOneOfThisDeviceIntoNothing_ChangesTheEntryThatStayedToo()
    {
        var third = await _other.Api.CreateEntry(new Entry { LexemeForm = { ["en"] = "apple" } });
        await _local.DataModel.SyncWith(OverOther());
        await _other.Api.MergeEntries(third, _source, _source);
        await _local.Api.MergeEntries(_source, _target, _target);
        (await _local.Api.GetEntry(_target.Id))!.Senses.Should().ContainSingle();

        var published = await PublishedBySync();

        (await _local.Api.GetEntry(_target.Id))!.Senses.Should().BeEmpty();
        published.DeletedEntryIds.Should().Equal(third.Id);
        published.ChangedEntryIds.Should().Contain([_source.Id, _target.Id]);
    }

    /// <summary>The same when somebody deleted the entry that stayed here before it was merged</summary>
    [Fact]
    public async Task ADeleteFromBeforeAMergeOfThisDevice_BringsBackTheEntryThatWent()
    {
        await _other.Api.DeleteEntry(_target.Id);
        await _local.Api.MergeEntries(_source, _target, _target);

        var published = await PublishedBySync();

        (await _local.Api.GetEntry(_source.Id))!.Senses.Should().ContainSingle();
        published.DeletedEntryIds.Should().Equal(_target.Id);
        published.ChangedEntryIds.Should().Contain(_source.Id).And.NotContain(_target.Id);
    }

    [Fact]
    public async Task WhatWasWrittenInAMergedEntry_IsTakenAlong_AndTold()
    {
        await _other.Api.MergeEntries(_source, _target, _target);
        await _local.Api.UpdateEntry(_source.Id, new UpdateObjectInput<Entry>().Set(e => e.Note["en"], new RichString("late", "en")));
        List<LateEditsOfMergedEvent> told = [];
        var project = _local.GetService<CurrentProjectService>().Project;

        EntriesChangedEvent[] published;
        using (_local.GetService<GlobalEventBus>().OnGlobalEvent.Subscribe(e => { if (e is ProjectEvent { Event: LateEditsOfMergedEvent late } p && p.Project.Name == project.Name) told.Add(late); }))
            published = await AllPublishedBySync();

        published.SelectMany(e => e.ChangedEntryIds).Should().Contain(_target.Id);
        told.Should().ContainSingle().Which.Edits.Should().BeEquivalentTo([new LateEdits(_source.Id, _target.Id, "apple", true, [])]);
        (await _other.Api.GetEntry(_target.Id))!.Note["en"].GetPlainText().Should().Be("late", "it was sent, too");
    }
}
