using FwLiteShared.Events;
using FwLiteShared.LocalSync;
using LcmCrdt.Changes;
using LcmCrdt.LocalSync;
using MiniLcm.Media;
using LcmCrdt.Tests.Reviews;
using SIL.Harmony.Changes;
using SIL.Harmony.Resource;
using SystemTextJsonPatch;
using static LcmCrdt.Tests.LocalSync.LocalSyncTestHelpers;

namespace LcmCrdt.Tests.LocalSync;

/// <summary>An open word only shows what somebody else changed when it hears about it</summary>
public class OlderChangeNotificationTests : IAsyncLifetime
{
    private static readonly Guid ProjectId = Guid.Parse("0d6c2f1b-3c0e-4f52-8a86-6b0f6a0f7c55");
    private readonly MiniLcmApiFixture _other = CreateFixture(ProjectId);
    private readonly MiniLcmApiFixture _local = CreateFixture(ProjectId, seedWs: false);

    public async Task InitializeAsync()
    {
        await _other.InitializeAsync();
        await _local.InitializeAsync();
        await MakeEditor(_other, "other-user");
        await MakeEditor(_local, "local-user");
    }

    public async Task DisposeAsync()
    {
        await _local.DisposeAsync();
        await _other.DisposeAsync();
    }

    private OverJson OverOther() => new(_other.DataModel, JsonOptions(_other));

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AChangeFromBeforeALocalOne_IsAnnounced(bool toTheSense)
    {
        var entry = await _other.Api.CreateEntry(new Entry { LexemeForm = { ["en"] = "apple" }, Senses = [new Sense { Gloss = { ["en"] = "fruit" } }] });
        await _local.DataModel.SyncWith(OverOther());
        // Somebody works offline, and this device changes the same thing before that arrives
        await Edit(_other, entry, toTheSense, "es");
        await Edit(_local, entry, toTheSense, "fr");

        var events = new List<EntriesChangedEvent>();
        using (_local.GetService<ProjectEventBus>().OnEntriesChanged(_local.GetService<CurrentProjectService>().Project).Subscribe(events.Add))
        {
            var identity = await _other.GetService<ProjectIdentityService>().GetIdentity();
            (await _local.GetService<LocalSyncService>().SyncWith(OverOther(), identity)).Synced.Should().BeTrue();
        }

        var synced = (await _local.Api.GetEntry(entry.Id))!;
        (toTheSense ? synced.Senses[0].Gloss : synced.LexemeForm).Values.Should().HaveCount(3);
        events.Should().ContainSingle().Which.ChangedEntryIds.Should().Equal(entry.Id);
    }

    /// <summary>What somebody added offline goes along with a merge that was made here later</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AChangeFromBeforeAMergeHere_IsAnnouncedForTheRemainingWord(bool combined)
    {
        var source = await _other.Api.CreateEntry(new Entry { LexemeForm = { ["en"] = "source" }, Senses = [new Sense { Gloss = { ["en"] = "s" } }] });
        var target = await _other.Api.CreateEntry(new Entry { LexemeForm = { ["en"] = "target" }, Senses = [new Sense { Gloss = { ["en"] = "t" } }] });
        await _local.DataModel.SyncWith(OverOther());
        var example = await _other.Api.CreateExampleSentence(source.Id, source.Senses[0].Id, new() { Sentence = { ["en"] = new RichString("added offline", "en") } });
        var domain = await _other.Api.CreateSemanticDomain(new() { Id = Guid.NewGuid(), Code = "1", Name = { ["en"] = "Sky" } });
        await _other.Api.AddSemanticDomainToSense(source.Senses[0].Id, domain);
        var combine = combined ? new Dictionary<Guid, Guid> { [source.Senses[0].Id] = target.Senses[0].Id } : [];
        await _local.Api.MergeEntries((await _local.Api.GetEntry(source.Id))!, (await _local.Api.GetEntry(target.Id))!, target, combine);

        var events = await EventsOfASync();

        var remaining = (await _local.Api.GetEntry(target.Id))!.Senses.Single(s => s.ExampleSentences.Any());
        remaining.ExampleSentences.Single().Id.Should().Be(example.Id);
        remaining.SemanticDomains.Should().ContainSingle();
        events.SelectMany(e => e.ChangedEntryIds).Should().Contain(target.Id);
    }

    [Fact]
    public async Task ADomainFromBeforeAMergeHere_IsAnnouncedForTheRemainingWord()
    {
        var domain = await _other.Api.CreateSemanticDomain(new() { Id = Guid.NewGuid(), Code = "1", Name = { ["en"] = "Sky" } });
        var source = await _other.Api.CreateEntry(new Entry { LexemeForm = { ["en"] = "source" }, Senses = [new Sense { Gloss = { ["en"] = "s" } }] });
        var target = await _other.Api.CreateEntry(new Entry { LexemeForm = { ["en"] = "target" }, Senses = [new Sense { Gloss = { ["en"] = "t" } }] });
        await _local.DataModel.SyncWith(OverOther());
        await _other.Api.AddSemanticDomainToSense(source.Senses[0].Id, domain);
        await _local.Api.MergeEntries((await _local.Api.GetEntry(source.Id))!, (await _local.Api.GetEntry(target.Id))!, target, new Dictionary<Guid, Guid> { [source.Senses[0].Id] = target.Senses[0].Id });

        var events = await EventsOfASync();

        (await _local.Api.GetEntry(target.Id))!.Senses.Single().SemanticDomains.Should().ContainSingle();
        events.SelectMany(e => e.ChangedEntryIds).Should().Contain(target.Id);
    }

    [Fact]
    public async Task AReviewedMarkFromBeforeALocalOne_IsAnnounced()
    {
        var entry = await _other.Api.CreateEntry(new Entry { LexemeForm = { ["en"] = "apple" } });
        await _local.DataModel.SyncWith(OverOther());
        await _other.Mark(entry.Id);
        await _local.Mark(entry.Id);

        (await EventsOfASync()).Should().ContainSingle().Which.ChangedEntryIds.Should().Equal(entry.Id);
    }

    [Fact]
    public async Task ACommentFromBeforeALocalChangeOfIt_IsNoChangeOfTheWord()
    {
        var entry = await _other.Api.CreateEntry(new Entry { LexemeForm = { ["en"] = "apple" } });
        var thread = await _other.Api.CreateCommentThread(new() { SubjectId = entry.Id, SubjectType = SubjectType.Entry }, new() { Text = "Is this right?" });
        await _local.DataModel.SyncWith(OverOther());
        await _other.Api.SetCommentThreadStatus(thread.Id, ThreadStatus.Closed);
        await _local.Api.SetCommentThreadStatus(thread.Id, ThreadStatus.Closed);

        (await EventsOfASync()).Should().BeEmpty();
    }

    /// <summary>An open word closes when it hears that it was deleted</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AWordThatWasDeletedAndRestored_IsAnnouncedAsChanged(bool isRestoredHere)
    {
        var restored = await _other.Api.CreateEntry(new Entry { LexemeForm = { ["en"] = "apple" } });
        var deleted = await _other.Api.CreateEntry(new Entry { LexemeForm = { ["en"] = "pear" } });
        await _local.DataModel.SyncWith(OverOther());
        await _other.Api.DeleteEntry(restored.Id);
        await _other.Api.DeleteEntry(deleted.Id);
        if (isRestoredHere) await _local.Api.DeleteEntry(restored.Id);
        await (isRestoredHere ? _local : _other).GetService<EntryRestoreService>().RestoreEntry(restored.Id);

        var changes = (await EventsOfASync()).Should().ContainSingle().Subject;

        (await _local.Api.GetEntry(restored.Id)).Should().NotBeNull();
        changes.ChangedEntryIds.Should().Equal(restored.Id);
        changes.DeletedEntryIds.Should().Equal(deleted.Id);
    }

    /// <summary>A file isn't part of a word, and must not stop the event for the words that arrive with it</summary>
    [Fact]
    public async Task AFileDeletedOnBothDevices_DoesNotStopTheEventForAWord()
    {
        var entry = await _other.Api.CreateEntry(new Entry { LexemeForm = { ["en"] = "apple" } });
        var fileId = Guid.NewGuid();
        await _other.DataModel.AddChange(Guid.NewGuid(), new CreateRemoteResourceChange<LcmFileMetadata>(fileId, "remote"));
        await _local.DataModel.SyncWith(OverOther());
        await Edit(_other, entry, false, "fr");
        await _other.DataModel.AddChange(Guid.NewGuid(), new DeleteRemoteResourceChange<LcmFileMetadata>(fileId));
        await _local.DataModel.AddChange(Guid.NewGuid(), new DeleteRemoteResourceChange<LcmFileMetadata>(fileId));

        (await EventsOfASync()).Should().ContainSingle().Which.ChangedEntryIds.Should().Equal(entry.Id);
    }

    [Fact]
    public async Task AReversalEntryFromBeforeALocalChangeOfIt_IsAnnounced()
    {
        var id = Guid.NewGuid();
        await _other.Add(new CreateReversalEntryChange(id, "en", new() { ["en"] = "house" }, null, 1, null, null));
        await _local.DataModel.SyncWith(OverOther());
        await _other.Add(new JsonPatchChange<ReversalEntry>(id, new JsonPatchDocument<ReversalEntry>().Replace(r => r.Form["en"], "home")));
        await _local.Add(new DeleteChange<ReversalEntry>(id));

        (await EventsOfASync()).Should().ContainSingle().Which.ChangedEntryIds.Should().BeEmpty();
    }

    private async Task<List<EntriesChangedEvent>> EventsOfASync()
    {
        var events = new List<EntriesChangedEvent>();
        using var subscription = _local.GetService<ProjectEventBus>().OnEntriesChanged(_local.GetService<CurrentProjectService>().Project).Subscribe(events.Add);
        (await _local.GetService<LocalSyncService>().SyncWith(OverOther(), await _other.GetService<ProjectIdentityService>().GetIdentity())).Synced.Should().BeTrue();
        return events;
    }

    private static async Task Edit(MiniLcmApiFixture device, Entry entry, bool theSense, string ws)
    {
        if (theSense) await device.Api.UpdateSense(entry.Id, entry.Senses[0].Id, new UpdateObjectInput<Sense>().Set(s => s.Gloss[ws], ws));
        else await device.Api.UpdateEntry(entry.Id, new UpdateObjectInput<Entry>().Set(e => e.LexemeForm[ws], ws));
    }
}
