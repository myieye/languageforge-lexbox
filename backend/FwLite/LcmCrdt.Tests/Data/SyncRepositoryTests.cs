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
    private SyncRepository _syncRepository = null!;

    public SyncRepositoryTests()
    {
        _apiFixture = MiniLcmApiFixture.Create(false);
    }

    public async Task InitializeAsync()
    {
        await _apiFixture.InitializeAsync();
        _syncRepository = _apiFixture.GetService<SyncRepository>();
    }

    public async Task DisposeAsync()
    {
        await _apiFixture.DisposeAsync();
    }

    private async Task AddCommit() =>
        await _apiFixture.Api.CreatePartOfSpeech(new PartOfSpeech { Id = Guid.NewGuid(), Name = { ["en"] = "test" } });

    private async Task<Guid[]> UnsyncedIds() =>
        [.. (await _syncRepository.GetUnsyncedCommits()).Select(c => c.Id)];

    private async Task<Commit[]> LocalCommits() =>
        await _apiFixture.DbContext.Set<Commit>().AsNoTracking().ToArrayAsync();

    [Fact]
    public async Task GetLatestSyncedCommitDate_WhenNoCommits_ReturnsNull()
    {
        var latestCommitDate = await _syncRepository.GetLatestSyncedCommitDate();
        latestCommitDate.Should().BeNull();
    }

    [Fact]
    public async Task UpdateSyncDate_LeavesOtherCommitsPending()
    {
        await AddCommit();
        var before = await _syncRepository.GetUnsyncedCommits();
        before.Should().Contain(c => c.ClientId == _apiFixture.GetService<CurrentProjectService>().ProjectData.ClientId);
        await AddCommit();

        await _syncRepository.UpdateSyncDate(FirstSync, before.Select(c => c.Id));

        (await _syncRepository.CountPendingCommits()).Should().Be(1);
        (await _syncRepository.GetUnsyncedCommits()).Should().ContainSingle().Which.Should().Match<UnsyncedCommit>(c => !before.Contains(c));
    }

    [Fact]
    public async Task UpdateSyncDate_KeepsAnEarlierDateAndOtherMetadata()
    {
        await _apiFixture.GetService<CurrentProjectService>().UpdateLastUser("Test User", "test-user-id");
        await AddCommit();
        var commitIds = await UnsyncedIds();

        await _syncRepository.UpdateSyncDate(FirstSync, commitIds);
        await _syncRepository.UpdateSyncDate(SecondSync, commitIds);

        var commits = await LocalCommits();
        commits.Should().AllSatisfy(c => c.SyncDate().Should().Be(FirstSync));
        (await _syncRepository.GetLatestSyncedCommitDate()).Should().Be(FirstSync, "the time zone must survive");
        commits.Should().Contain(c => c.Metadata.AuthorName == "Test User" && c.Metadata.AuthorId == "test-user-id");
    }

    [Fact]
    public async Task GetUnsyncedCommits_LeavesTheDbModelAlone()
    {
        await _syncRepository.GetUnsyncedCommits();

        _apiFixture.DbContext.Model.ToDebugString().Should().NotContain(nameof(UnsyncedCommit));
    }

    [Fact]
    public async Task UpdateSyncDate_TakesMoreIdsThanSqliteAllowsParameters()
    {
        var unsynced = await UnsyncedIds();
        unsynced.Should().NotBeEmpty();

        await _syncRepository.UpdateSyncDate(FirstSync, [.. Enumerable.Range(0, 40_000).Select(_ => Guid.NewGuid()), .. unsynced]);

        (await _syncRepository.CountPendingCommits()).Should().Be(0);
    }
}
