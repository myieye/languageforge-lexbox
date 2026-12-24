using LcmCrdt.Data;
using LcmCrdt.Utils;
using Microsoft.EntityFrameworkCore;
using SIL.Harmony.Core;

namespace LcmCrdt.Tests.Data;

public class SyncRepositoryTests: IAsyncLifetime
{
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

    [Fact]
    public async Task GetLatestSyncedCommitDate_WhenNoCommits_ReturnsNull()
    {
        var latestCommitDate = await _syncRepository.GetLatestSyncedCommitDate();
        latestCommitDate.Should().BeNull();
    }

    [Fact]
    public async Task GetOldestPendingCommitDate_IsTheFirstUnsyncedCommit()
    {
        await _syncRepository.UpdateSyncDate(DateTimeOffset.UtcNow);
        (await _syncRepository.GetOldestPendingCommitDate()).Should().BeNull();

        await _apiFixture.Api.CreatePartOfSpeech(new PartOfSpeech { Id = Guid.NewGuid(), Name = { ["en"] = "first" } });
        await _apiFixture.Api.CreatePartOfSpeech(new PartOfSpeech { Id = Guid.NewGuid(), Name = { ["en"] = "second" } });
        var commits = await _apiFixture.DbContext.Set<Commit>().AsNoTracking().DefaultOrder().ToListAsync();
        var first = commits.First(c => !c.Metadata.ExtraMetadata.ContainsKey(CommitHelpers.SyncDateProp));
        (await _syncRepository.GetOldestPendingCommitDate()).Should().Be(first.HybridDateTime.DateTime);

        await _syncRepository.UpdateSyncDate(DateTimeOffset.UtcNow);
        (await _syncRepository.GetOldestPendingCommitDate()).Should().BeNull();
    }
}
