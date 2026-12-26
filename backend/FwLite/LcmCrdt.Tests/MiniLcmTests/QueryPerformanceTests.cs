using System.Diagnostics;
using Bogus;
using LcmCrdt.FullTextSearch;
using LinqToDB;
using LinqToDB.Data;
using LinqToDB.EntityFrameworkCore;
using LinqToDB.Internal.Linq;
using MiniLcm.Culture;
using Xunit.Abstractions;

namespace LcmCrdt.Tests.MiniLcmTests;

/// <summary>Not beside other tests, because it measures time</summary>
[Collection("Performance")]
public class QueryPerformanceTests(ITestOutputHelper outputHelper) : IAsyncLifetime
{
    private readonly MiniLcmApiFixture _fixture = new();
    private IMiniLcmApi Api => _fixture.Api;

    public async Task InitializeAsync()
    {
        // Each test project before this one left its compiled queries in the cache for the whole process. When that is full (10,000), it no longer
        // keeps new ones, and every search is compiled again. An app has one set of queries.
        Query.ClearCaches();
        await _fixture.InitializeAsync();
    }

    public Task DisposeAsync() => _fixture.DisposeAsync();

    private async Task DeleteAllEntries()
    {
        foreach (var entry in await _fixture.Api.GetEntries().ToArrayAsync())
        {
            await _fixture.Api.DeleteEntry(entry.Id);
        }
    }

    private async Task SimpleBulkAdd(Entry[] entries, EntrySearchService entrySearchService)
    {
        await using var linqToDbContext = _fixture.DbContext.CreateLinqToDBContext();
        await linqToDbContext.GetTable<Entry>().BulkCopyAsync(entries);
        await entrySearchService.RegenerateEntrySearchTable();
    }

    [Theory]
    [InlineData(50_000)]
    [InlineData(100_000)]
    public async Task QueryPerformanceTesting(int count)
    {
        await DeleteAllEntries();
        var faker = new Faker { Random = new Randomizer(8675309) };
        var ids = Enumerable.Range(0, count).Select(_ => Guid.NewGuid()).ToHashSet();
        // Written to the table directly, where custom fields are never null
        var entries = ids.Select(id => new Entry { Id = id, LexemeForm = { ["en"] = faker.Name.FirstName() }, CustomFields = new() }).ToArray();
        var entrySearchService = _fixture.GetService<EntrySearchServiceFactory>().CreateSearchService(_fixture.DbContext);
        await SimpleBulkAdd(entries, entrySearchService);
        entrySearchService.EntrySearchRecords.Should().HaveCount(count);
        _fixture.DbContext.Entries.Should().HaveCount(count);
        //"tes" matches only ~0.1% of the generated names, so the timing below measures the cost of
        //scanning every entry rather than of materializing results
        var searchString = "tes";
        var expectedResultCount = entries.Count(e => e.LexemeForm["en"].ContainsDiacriticMatch(searchString, false));

        //warmup: the first SearchEntries call after a project opens pays a fixed ~500ms cost
        //for linq2db query-compilation, JIT, SQLite page-cache loading, etc.
        //(and is about 100x slower than subsequent calls 😅)
        var warmupResults = await Api.SearchEntries(searchString).ToArrayAsync();
        warmupResults.Should().HaveCount(expectedResultCount);

        var testIterations = 10;
        var startTimestamp = Stopwatch.GetTimestamp();
        for (int i = 0; i < testIterations; i++)
        {
            var results = await Api.SearchEntries(searchString).ToArrayAsync();
            results.Should().HaveCount(expectedResultCount);
        }

        var totalRuntime = Stopwatch.GetElapsedTime(startTimestamp);
        var queryTime = totalRuntime / testIterations;
        //divide in floating point: TimeSpan's operator/ rounds to whole 100ns ticks, so [0.45, 0.5) became exactly 0.5
        var timePerEntryMicroseconds = queryTime.TotalMicroseconds / count;
        outputHelper.WriteLine(
            $"Total query time: {queryTime.TotalMilliseconds}ms, time per entry: {timePerEntryMicroseconds}microseconds");
        //Kevin H:  1   -- on my machine I got 0.2, so this is a safe margin
        //Tim H:    1.3 -- bumped, because on CI we got 1 and then 1.1 (new gha Windows runner)
        //Tim H:    0.5 -- tightened after adding warmup. Warm-state local is 0.05-0.23 µs/entry
        timePerEntryMicroseconds.Should().BeLessThan(0.5);
    }
}
