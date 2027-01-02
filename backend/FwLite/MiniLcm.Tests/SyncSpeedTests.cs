using System.Diagnostics;
using MiniLcm.SyncHelpers;
using Moq;

namespace MiniLcm.Tests;

/// <summary>Runs alone: beside the other tests, a busy CI machine took six times as long</summary>
[CollectionDefinition("Performance", DisableParallelization = true)]
public class PerformanceCollectionDefinition;

[Collection("Performance")]
public class SyncSpeedTests
{
    /// <summary>Comparing each word with all others takes more than ten seconds for these</summary>
    [Fact]
    public async Task ComparingAVeryLargeDictionary_TakesLittleTime()
    {
        Entry[] entries = [.. Enumerable.Range(0, 100_000).Select(_ => new Entry { Id = Guid.NewGuid() })];
        var watch = Stopwatch.StartNew();

        (await EntrySync.SyncFull(entries, entries, Mock.Of<IMiniLcmApi>())).Should().Be(0);

        watch.Elapsed.Should().BeLessThan(TimeSpan.FromSeconds(6));
    }
}
