using FwLiteShared.Events;
using FwLiteShared.LocalSync;
using LcmCrdt.LocalSync;
using MiniLcm.Media;
using SIL.Harmony.Resource;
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

        var events = await EventsOfASync();

        var synced = (await _local.Api.GetEntry(entry.Id))!;
        (toTheSense ? synced.Senses[0].Gloss : synced.LexemeForm).Values.Should().HaveCount(3);
        events.Should().ContainSingle().Which.ChangedEntryIds.Should().Equal(entry.Id);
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

    private async Task<List<EntriesChangedEvent>> EventsOfASync()
    {
        var events = new List<EntriesChangedEvent>();
        using var _ = _local.GetService<ProjectEventBus>().OnEntriesChanged(_local.GetService<CurrentProjectService>().Project).Subscribe(events.Add);
        var identity = await _other.GetService<ProjectIdentityService>().GetIdentity();
        (await _local.GetService<LocalSyncService>().SyncWith(OverOther(), identity)).Synced.Should().BeTrue();
        return events;
    }

    private static async Task Edit(MiniLcmApiFixture device, Entry entry, bool theSense, string ws)
    {
        if (theSense) await device.Api.UpdateSense(entry.Id, entry.Senses[0].Id, new UpdateObjectInput<Sense>().Set(s => s.Gloss[ws], ws));
        else await device.Api.UpdateEntry(entry.Id, new UpdateObjectInput<Entry>().Set(e => e.LexemeForm[ws], ws));
    }
}
