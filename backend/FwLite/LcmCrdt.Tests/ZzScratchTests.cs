using System.Collections;
using System.Diagnostics;
using System.Reflection;
using LinqToDB.EntityFrameworkCore;
using LinqToDB.Internal.Linq;
using Xunit.Abstractions;

namespace LcmCrdt.Tests;

/// <summary>Experiment: why is every search compiled again at the end of a long test run?</summary>
[Collection("Performance")]
public class ZzScratchTests(ITestOutputHelper output)
{
    private readonly Log o = new(output);
    private class Log(ITestOutputHelper output) { public void WriteLine(string s) { output.WriteLine(s); File.AppendAllText("/tmp/probe.txt", s + "\n"); } }

    private static readonly BindingFlags Any = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance;
    private static object? Field(object x, string name) => x.GetType().GetField(name, Any)!.GetValue(x);

    private static string CacheState()
    {
        var c = QueryCache.Default;
        var buckets = ((IEnumerable)Field(c, "_cache")!).Cast<object>().Select(p => p.GetType().GetProperty("Value")!.GetValue(p)!).ToArray();
        var entries = buckets.SelectMany(b => ((IEnumerable)Field(b, "Entries")!).Cast<object>()).ToArray();
        var now = Stopwatch.GetTimestamp();
        var expiry = entries.Select(e => ((long)Field(e, "ExpiresAtTicks")! - now) / (double)Stopwatch.Frequency / 60).Order().ToArray();
        return $"counted {Field(c, "_entryCount")}, real {entries.Length} in {buckets.Length} buckets, sweeping {Field(c, "_sweepRunning")}, " +
               $"minutes left {(expiry.Length == 0 ? "-" : $"{expiry[0]:f1}/{expiry[expiry.Length / 2]:f1}/{expiry[^1]:f1}")}";
    }

    private async Task Measure(string label, int? cap)
    {
        QueryCache.Default.MaxEntriesOverride = cap;
        o.WriteLine($"== {label}, heap {GC.GetTotalMemory(false) / 1e6:f0} MB, up {(DateTime.Now - Process.GetCurrentProcess().StartTime).TotalMinutes:f1} min, {CacheState()}");
        MiniLcmApiFixture f = new(); await f.InitializeAsync();
        for (var i = 0; i < 8; i++)
        {
            var m = Query<Entry>.CacheMissCount;
            var s = Stopwatch.GetTimestamp();
            await f.Api.SearchEntries("tes").ToArrayAsync();
            var t = Stopwatch.GetElapsedTime(s).TotalMilliseconds;
            await using var l = f.DbContext.CreateLinqToDBContext();
            o.WriteLine($"{t:f1} ms, misses {Query<Entry>.CacheMissCount - m}, configuration {((LinqToDB.IDataContext)l).ConfigurationID}, {CacheState()}");
        }
        await f.DisposeAsync();
    }

    [Fact]
    public async Task Late()
    {
        try
        {
            await Measure("as is", null);
            // As after many hits: every stored query may stay for 12 hours, and the cache is full
            var buckets = ((IEnumerable)Field(QueryCache.Default, "_cache")!).Cast<object>().Select(p => p.GetType().GetProperty("Value")!.GetValue(p)!).ToArray();
            var entries = buckets.SelectMany(b => ((IEnumerable)Field(b, "Entries")!).Cast<object>()).ToArray();
            foreach (var e in entries) e.GetType().GetField("ExpiresAtTicks", Any)!.SetValue(e, Stopwatch.GetTimestamp() + 12L * 3600 * Stopwatch.Frequency);
            await Measure("full of hot queries", entries.Length);
        }
        finally { QueryCache.Default.MaxEntriesOverride = null; }
    }
}
