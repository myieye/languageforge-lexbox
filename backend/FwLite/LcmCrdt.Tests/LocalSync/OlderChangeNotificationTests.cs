using FwLiteShared.Events;
using FwLiteShared.LocalSync;
using LcmCrdt.Changes;
using LcmCrdt.LocalSync;
using SIL.Harmony.Changes;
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

    private async Task<List<EntriesChangedEvent>> EventsOfASync()
    {
        var events = new List<EntriesChangedEvent>();
        using var subscription = _local.GetService<ProjectEventBus>().OnEntriesChanged(_local.GetService<CurrentProjectService>().Project).Subscribe(events.Add);
        (await _local.GetService<LocalSyncService>().SyncWith(OverOther(), await _other.GetService<ProjectIdentityService>().GetIdentity())).Synced.Should().BeTrue();
        return events;
    }
}
