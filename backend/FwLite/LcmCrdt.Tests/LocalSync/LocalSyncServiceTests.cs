using System.Diagnostics.CodeAnalysis;
using System.Reactive.Linq;
using FwLiteShared.Sync;
using FwLiteShared.Events;
using FwLiteShared.LocalSync;
using LcmCrdt.Changes;
using LcmCrdt.Data;
using LcmCrdt.LocalSync;
using Microsoft.EntityFrameworkCore;
using SIL.Harmony.Changes;
using SIL.Harmony.Core;
using SystemTextJsonPatch;
using static LcmCrdt.Tests.LocalSync.LocalSyncTestHelpers;

namespace LcmCrdt.Tests.LocalSync;

public class LocalSyncServiceTests : IAsyncLifetime
{
    private static readonly Guid ProjectId = Guid.Parse("7e1d3c5b-9a2f-4b8e-a6c4-1f3e5d7b9c02");
    private readonly MiniLcmApiFixture _other = CreateFixture(ProjectId);
    private readonly MiniLcmApiFixture _local = CreateFixture(ProjectId, seedWs: false);

    public async Task InitializeAsync()
    {
        await _other.InitializeAsync();
        await _local.InitializeAsync();
        await MakeEditor(_other, "other-user");
        await MakeEditor(_local, "local-user");
        // the local project starts as a copy of the other one
        await _local.DataModel.SyncWith(OverJsonFrom(_other));
    }

    public async Task DisposeAsync()
    {
        await _local.DisposeAsync();
        await _other.DisposeAsync();
    }

    private static OverJson OverJsonFrom(MiniLcmApiFixture other) =>
        new(other.DataModel, JsonOptions(other));

    private static Task<ProjectIdentity> IdentityOf(MiniLcmApiFixture fixture) =>
        fixture.GetService<ProjectIdentityService>().GetIdentity();

    private Task<LocalSyncResult> LocalSyncsWith(MiniLcmApiFixture other, ProjectIdentity otherIdentity) =>
        _local.GetService<LocalSyncService>().SyncWith(OverJsonFrom(other), otherIdentity);

    [Fact]
    public async Task WithAMatchingCopy_EntriesAreExchanged()
    {
        var onOther = await _other.Api.CreateEntry(new Entry { LexemeForm = { ["en"] = "apple" } });
        var onLocal = await _local.Api.CreateEntry(new Entry { LexemeForm = { ["en"] = "banana" } });

        var result = await LocalSyncsWith(_other, await IdentityOf(_other));

        result.Comparison.Should().Be(IdentityComparison.Match);
        result.Synced.Should().BeTrue();
        (await _local.Api.GetEntry(onOther.Id)).Should().NotBeNull();
        (await _other.Api.GetEntry(onLocal.Id)).Should().NotBeNull();
    }

    [Fact]
    public async Task WithACopyThatHasADifferentHistory_NothingIsExchanged()
    {
        // same project Id, created independently: merging the two would corrupt both
        await using var impostor = CreateFixture(ProjectId);
        await impostor.InitializeAsync();
        await MakeEditor(impostor, "impostor-user");
        var onImpostor = await impostor.Api.CreateEntry(new Entry { LexemeForm = { ["en"] = "cherry" } });
        var onLocal = await _local.Api.CreateEntry(new Entry { LexemeForm = { ["en"] = "banana" } });

        var result = await LocalSyncsWith(impostor, await IdentityOf(impostor));

        result.Comparison.Should().Be(IdentityComparison.DifferentRootCommit);
        result.Synced.Should().BeFalse();
        (await _local.Api.GetEntry(onImpostor.Id)).Should().BeNull();
        (await impostor.Api.GetEntry(onLocal.Id)).Should().BeNull();
    }

    [Fact]
    public async Task WithACopyOfADifferentProject_NothingIsExchanged()
    {
        var otherProjectIdentity = (await IdentityOf(_other)) with { ProjectId = Guid.Parse("3c5e7a9b-2d4f-4a6c-8e0b-1d3f5a7c9e24") };
        var onLocal = await _local.Api.CreateEntry(new Entry { LexemeForm = { ["en"] = "banana" } });

        var result = await LocalSyncsWith(_other, otherProjectIdentity);

        result.Comparison.Should().Be(IdentityComparison.DifferentProject);
        result.Synced.Should().BeFalse();
        (await _other.Api.GetEntry(onLocal.Id)).Should().BeNull();
    }

    [Fact]
    public async Task CommentsFromTheOtherCopy_ArriveUnread()
    {
        await _other.Api.CreateCommentThread(
            new CommentThread { Id = Guid.NewGuid(), SubjectType = SubjectType.Entry, SubjectId = Guid.NewGuid() },
            new UserComment { Id = Guid.NewGuid(), Text = "from the other copy" });

        await LocalSyncsWith(_other, await IdentityOf(_other));

        var unread = await _local.Api.GetUnreadComments().ToArrayAsync();
        unread.Should().ContainSingle().Which.Text.Should().Be("from the other copy");
    }

    [Fact]
    public async Task WhenOnlySendingFails_WhatArrivedIsStillUnreadAndAnnounced()
    {
        var onOther = await CommentOnANewEntry();
        await _local.Api.CreateEntry(new Entry { LexemeForm = { ["en"] = "banana" } });
        var events = RecordLocalEvents();
        var remote = new UnreliableCopy(OverJsonFrom(_other));

        var sync = async () => await _local.GetService<LocalSyncService>().SyncWith(remote, await IdentityOf(_other));

        (await sync.Should().ThrowAsync<IOException>()).WithMessage("The drive is full");
        (await _local.Api.GetEntry(onOther.Id)).Should().NotBeNull("the download worked, so no later sync brings it again");
        (await _local.Api.GetUnreadComments().ToArrayAsync()).Should().ContainSingle();
        events.OfType<EntriesChangedEvent>().Should().ContainSingle().Which.ChangedEntryIds.Should().Equal(onOther.Id);
        events.OfType<CommentsChangedEvent>().Should().ContainSingle();
    }

    [Fact]
    public async Task WhenTheAppStopsRightAfterStoring_CommentsAreStillUnread()
    {
        await CommentOnANewEntry();
        var remote = OverJsonFrom(_other);

        await _local.GetService<SyncResultsProcessor>().SyncWith(remote);
        // The app stops here. Nothing is left for the next sync to bring
        (await _local.GetService<LocalSyncService>().SyncWith(remote, await IdentityOf(_other))).Synced.Should().BeTrue();

        (await _local.Api.GetUnreadComments().ToArrayAsync()).Should().ContainSingle();
    }

    [Fact]
    public async Task WhenStoringFails_NoCommentCountsAsUnread()
    {
        await CommentOnANewEntry();
        var remote = new UnreliableCopy(OverJsonFrom(_other)) { HasABrokenCommit = true };

        var sync = async () => await _local.GetService<LocalSyncService>().SyncWith(remote, await IdentityOf(_other));

        await sync.Should().ThrowAsync<Exception>();
        (await _local.Api.CountUnreadComments()).Should().Be(0);
        (await _local.Api.GetUnreadComments().ToArrayAsync()).Should().BeEmpty();
    }

    [Fact]
    public async Task WhenReceivingFailsToo_NothingIsAnnounced()
    {
        var onOther = await CommentOnANewEntry();
        await _local.Api.CreateEntry(new Entry { LexemeForm = { ["en"] = "banana" } });
        var events = RecordLocalEvents();
        var remote = new UnreliableCopy(OverJsonFrom(_other)) { HasABrokenCommit = true };

        var sync = async () => await _local.GetService<LocalSyncService>().SyncWith(remote, await IdentityOf(_other));

        await sync.Should().ThrowAsync<AggregateException>();
        (await _local.Api.GetEntry(onOther.Id)).Should().BeNull();
        events.Should().BeEmpty();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task SyncsAfterAFailedOne_LeaveReadCommentsReadAndAnnounceNothingAgain(bool sendingFailsAgain)
    {
        await CommentOnANewEntry();
        await _local.Api.CreateEntry(new Entry { LexemeForm = { ["en"] = "banana" } });
        var remote = new UnreliableCopy(OverJsonFrom(_other)) { ResendsEverything = true, StoresWhatItGets = !sendingFailsAgain };
        var sync = async () => await _local.GetService<LocalSyncService>().SyncWith(remote, await IdentityOf(_other));
        await sync.Should().ThrowAsync<IOException>();
        (await _local.Api.GetUnreadComments().ToArrayAsync()).Should().ContainSingle();
        await _local.Api.MarkAllCommentsRead();
        var events = RecordLocalEvents();

        if (sendingFailsAgain) await sync.Should().ThrowAsync<IOException>();
        else (await sync()).Synced.Should().BeTrue("everything was sent the first time");

        (await _local.Api.GetUnreadComments().ToArrayAsync()).Should().BeEmpty();
        events.Should().BeEmpty();
    }

    /// <summary>It is sent again in parts, and each of them fails with an error of its own</summary>
    [Fact]
    public async Task WhenABigPushFails_WhatArrivedIsStillAnnounced()
    {
        var onOther = await CommentOnANewEntry();
        var own = await _local.Api.CreateEntry(new Entry { LexemeForm = { ["en"] = "banana" } });
        for (var i = 0; i < 2; i++)
        {
            await _local.DataModel.AddChanges(Guid.NewGuid(), Enumerable.Range(0, 2000).Select(n =>
                new JsonPatchChange<Entry>(own.Id, new JsonPatchDocument<Entry>().Replace(e => e.LexemeForm["en"], $"banana {n}"))));
        }
        var events = RecordLocalEvents();
        var errors = new List<Exception>();
        var remote = new UnreliableCopy(OverJsonFrom(_other)) { GetSendError = () => errors[^1], WhileSending = () => { errors.Add(new IOException()); return Task.CompletedTask; } };

        var sync = async () => await _local.GetService<LocalSyncService>().SyncWith(remote, await IdentityOf(_other));

        await sync.Should().ThrowAsync<IOException>();
        errors.Should().HaveCountGreaterThan(1, "it was sent again in parts");
        (await _local.Api.GetUnreadComments().ToArrayAsync()).Should().ContainSingle();
        events.OfType<EntriesChangedEvent>().Should().Contain(e => e.ChangedEntryIds.Contains(onOther.Id));
    }

    [Fact]
    public async Task WhenTheProjectBreaksWhileSending_TheErrorIsStillTheOneFromSending()
    {
        await CommentOnANewEntry();
        await _local.Api.CreateEntry(new Entry { LexemeForm = { ["en"] = "banana" } });
        var error = new OperationCanceledException();
        var remote = new UnreliableCopy(OverJsonFrom(_other))
        {
            SendError = error,
            WhileSending = () => _local.DbContext.Database.ExecuteSqlRawAsync("DROP TABLE UnreadComments")
        };

        var sync = async () => await _local.GetService<LocalSyncService>().SyncWith(remote, await IdentityOf(_other));

        (await sync.Should().ThrowAsync<OperationCanceledException>()).Which.Should().BeSameAs(error);
    }

    [Fact]
    public async Task WithoutKnownCommits_AllowsMoreCommitsThanSqliteAllowsParameters()
    {
        var clientId = Guid.NewGuid();
        Commit[] commits = [.. Enumerable.Range(0, 40_000).Select(_ => new TestCommit { ClientId = clientId })];

        (await _local.GetService<SyncRepository>().WithoutKnownCommits(commits)).Should().HaveCount(commits.Length);
    }

    private async Task<Entry> CommentOnANewEntry()
    {
        var entry = await _other.Api.CreateEntry(new Entry { LexemeForm = { ["en"] = "apple" } });
        await _other.Api.CreateCommentThread(
            new CommentThread { Id = Guid.NewGuid(), SubjectType = SubjectType.Entry, SubjectId = entry.Id },
            new UserComment { Id = Guid.NewGuid(), Text = "from the other copy" });
        return entry;
    }

    private List<IFwEvent> RecordLocalEvents()
    {
        var events = new List<IFwEvent>();
        _local.GetService<GlobalEventBus>().OnGlobalEvent.OfType<ProjectEvent>().Subscribe(e => events.Add(e.Event));
        return events;
    }

    /// <summary>A copy that can be read but not written to.</summary>
    private class UnreliableCopy(ISyncable inner) : ISyncable
    {
        /// <summary>What a peer does to recover commits it thinks we miss. Without the first one: with that, it would look like a download</summary>
        public bool ResendsEverything { get; init; }

        /// <summary>The reply to an upload is lost, so it seems to have failed</summary>
        public bool StoresWhatItGets { get; init; }

        public Func<Task> WhileSending { get; init; } = () => Task.CompletedTask;
        public Exception SendError { get; init; } = new IOException("The drive is full");
        public Func<Exception>? GetSendError { get; init; }

        /// <summary>Makes storing them fail</summary>
        public bool HasABrokenCommit { get; init; }

        public async Task<ChangesResult<Commit>> GetChanges(SyncState otherHeads)
        {
            var changes = await inner.GetChanges(ResendsEverything ? new SyncState([], []) : otherHeads);
            if (ResendsEverything) changes = changes with { MissingFromClient = [.. changes.MissingFromClient.DefaultOrder().Skip(1)] };
            return HasABrokenCommit ? changes with { MissingFromClient = [.. changes.MissingFromClient, new TestCommit { ClientId = Guid.NewGuid(), HybridDateTime = null! }] } : changes;
        }

        public async Task<Commit[]> AddRangeFromSync(IEnumerable<Commit> commits)
        {
            if (StoresWhatItGets) await inner.AddRangeFromSync(commits);
            await WhileSending();
            throw GetSendError?.Invoke() ?? SendError;
        }

        public Task<SyncState> GetSyncState() => inner.GetSyncState();
        public Task<SyncResults> SyncWith(ISyncable remoteModel) => throw new NotSupportedException();
        public Task SyncMany(ISyncable[] remotes) => throw new NotSupportedException();
        public ValueTask<bool> ShouldSync() => inner.ShouldSync();
    }

    private class TestCommit : Commit
    {
        [SetsRequiredMembers]
        public TestCommit() : base(Guid.NewGuid(), new HybridDateTime(DateTimeOffset.UtcNow, 0))
        {
            HybridDateTime = new HybridDateTime(DateTimeOffset.UtcNow, 0);
        }
    }
}
