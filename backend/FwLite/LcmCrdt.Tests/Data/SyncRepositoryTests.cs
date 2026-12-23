using LcmCrdt.Data;
using LcmCrdt.Utils;
using Microsoft.EntityFrameworkCore;
using SIL.Harmony.Core;

namespace LcmCrdt.Tests.Data;

public class SyncRepositoryTests: IAsyncLifetime
{
    private static readonly DateTimeOffset FirstSync = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset SecondSync = FirstSync.AddDays(1);

    private readonly MiniLcmApiFixture _apiFixture;
    // stands in for the server
    private readonly MiniLcmApiFixture _serverFixture;
    private SyncRepository _syncRepository = null!;

    public SyncRepositoryTests()
    {
        _apiFixture = MiniLcmApiFixture.Create(false);
        _serverFixture = MiniLcmApiFixture.Create(false);
    }

    public async Task InitializeAsync()
    {
        await _apiFixture.InitializeAsync();
        await _serverFixture.InitializeAsync();
        _syncRepository = _apiFixture.GetService<SyncRepository>();
    }

    public async Task DisposeAsync()
    {
        await _serverFixture.DisposeAsync();
        await _apiFixture.DisposeAsync();
    }

    private static async Task AddCommit(MiniLcmApiFixture fixture) =>
        await fixture.Api.CreatePartOfSpeech(new PartOfSpeech { Id = Guid.NewGuid(), Name = { ["en"] = "test" } });

    // The same steps as SyncService.ExecuteSync
    private async Task Sync(DateTimeOffset syncDate, ISyncable? server = null)
    {
        var unsynced = await _syncRepository.GetUnsyncedCommitIds();
        var results = await _apiFixture.DataModel.SyncWith(server ?? _serverFixture.DataModel);
        await _syncRepository.UpdateSyncDate(syncDate,
            [.. unsynced, .. results.MissingFromLocal.Concat(results.MissingFromRemote).Select(c => c.Id)]);
    }

    private async Task<Commit[]> LocalCommits() =>
        await _apiFixture.DbContext.Set<Commit>().AsNoTracking().ToArrayAsync();

    [Fact]
    public async Task GetLatestSyncedCommitDate_WhenNoCommits_ReturnsNull()
    {
        var latestCommitDate = await _syncRepository.GetLatestSyncedCommitDate();
        latestCommitDate.Should().BeNull();
    }

    [Fact]
    public async Task ACommitMadeDuringASync_StaysPendingUntilTheNextSync()
    {
        await AddCommit(_apiFixture);
        var server = new InterceptedServer(_serverFixture.DataModel)
        {
            AfterPush = () => AddCommit(_apiFixture)
        };

        await Sync(FirstSync, server);
        (await _syncRepository.CountPendingCommits()).Should().Be(1);

        await Sync(SecondSync);
        (await _syncRepository.CountPendingCommits()).Should().Be(0);
    }

    [Fact]
    public async Task SentAndReceivedCommits_AreMarkedAsSynced()
    {
        await AddCommit(_apiFixture);
        await AddCommit(_serverFixture);

        await Sync(FirstSync);

        (await LocalCommits()).Should().AllSatisfy(c => c.SyncDate().Should().Be(FirstSync));
    }

    [Fact]
    public async Task ACommitTheServerAlreadyHad_IsMarkedAsSynced()
    {
        // e.g. it came from another device through a folder, and that device uploaded it
        await AddCommit(_serverFixture);
        await _apiFixture.DataModel.SyncWith(_serverFixture.DataModel);
        (await _syncRepository.CountPendingCommits()).Should().BePositive();

        await Sync(FirstSync);

        (await _syncRepository.CountPendingCommits()).Should().Be(0);
    }

    [Fact]
    public async Task CommitsSentByAFailedSync_AreMarkedAsSyncedByTheNextOne()
    {
        await AddCommit(_apiFixture);
        var server = new InterceptedServer(_serverFixture.DataModel)
        {
            AfterPush = () => throw new HttpRequestException("the answer was lost")
        };
        var failedSync = () => Sync(FirstSync, server);
        await failedSync.Should().ThrowAsync<HttpRequestException>();
        (await _syncRepository.CountPendingCommits()).Should().BePositive();

        await Sync(SecondSync);

        (await _syncRepository.CountPendingCommits()).Should().Be(0);
    }

    [Fact]
    public async Task UpdateSyncDate_KeepsAnEarlierDateAndOtherMetadata()
    {
        await _apiFixture.GetService<CurrentProjectService>().UpdateLastUser("Test User", "test-user-id");
        await AddCommit(_apiFixture);
        var commitIds = await _syncRepository.GetUnsyncedCommitIds();

        await _syncRepository.UpdateSyncDate(FirstSync, commitIds);
        await _syncRepository.UpdateSyncDate(SecondSync, commitIds);

        var commits = await LocalCommits();
        commits.Should().AllSatisfy(c => c.SyncDate().Should().Be(FirstSync));
        commits.Should().Contain(c => c.Metadata.AuthorName == "Test User" && c.Metadata.AuthorId == "test-user-id");
    }

    [Fact]
    public async Task UpdateSyncDate_TakesMoreIdsThanSqliteAllowsParameters()
    {
        var unsynced = await _syncRepository.GetUnsyncedCommitIds();
        unsynced.Should().NotBeEmpty();

        await _syncRepository.UpdateSyncDate(FirstSync, [.. Enumerable.Range(0, 40_000).Select(_ => Guid.NewGuid()), .. unsynced]);

        (await _syncRepository.CountPendingCommits()).Should().Be(0);
    }

    private class InterceptedServer(ISyncable server) : ISyncable
    {
        public required Func<Task> AfterPush { get; init; }

        public async Task<Commit[]> AddRangeFromSync(IEnumerable<Commit> commits)
        {
            var added = await server.AddRangeFromSync(commits);
            await AfterPush();
            return added;
        }

        public Task<SyncState> GetSyncState() => server.GetSyncState();
        public Task<ChangesResult<Commit>> GetChanges(SyncState otherHeads) => server.GetChanges(otherHeads);
        public Task<SyncResults> SyncWith(ISyncable remoteModel) => remoteModel.SyncWith(this);
        public Task SyncMany(ISyncable[] remotes) => throw new NotSupportedException();
        public ValueTask<bool> ShouldSync() => server.ShouldSync();
    }
}
