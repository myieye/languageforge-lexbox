using System.Collections;
using System.Diagnostics;
using System.Reflection;
using FwLiteProjectSync.Tests.Fixtures;
using LinqToDB.Internal.Linq;
using MiniLcm.Models;

namespace FwLiteProjectSync.Tests;

/// <summary>Experiment: how many compiled queries does one synced project leave behind, and what does a full cache cost?</summary>
public class ZzCacheTests
{
    private static readonly BindingFlags Any = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance;
    private static object? Field(object x, string name) => x.GetType().GetField(name, Any)!.GetValue(x);
    private static object[] Stored() => ((IEnumerable)Field(QueryCache.Default, "_cache")!).Cast<object>()
        .SelectMany(p => ((IEnumerable)Field(p.GetType().GetProperty("Value")!.GetValue(p)!, "Entries")!).Cast<object>()).ToArray();

    private static void Log(string s) => File.AppendAllText("/tmp/sync-probe.txt", s + "\n");

    private static async Task SyncOneProject(string label)
    {
        var before = Stored().ToHashSet();
        var fixture = SyncFixture.Create(projectName: "cache-" + Guid.NewGuid().ToString("N")[..8], projectFolder: "ZzCache");
        await fixture.InitializeAsync();
        try
        {
            for (var i = 0; i < 30; i++)
                await fixture.FwDataApi.CreateEntry(new Entry { LexemeForm = { ["en"] = $"word{i}" }, Senses = [new Sense { Gloss = { ["en"] = $"gloss{i}" } }] });
            var s = Stopwatch.GetTimestamp();
            await fixture.SyncService.Import(fixture.CrdtApi, fixture.FwDataApi);
            var import = Stopwatch.GetElapsedTime(s);
            for (var round = 0; round < 3; round++)
            {
                var snapshot = await fixture.RegenerateAndGetSnapshot();
                foreach (var e in await fixture.CrdtApi.GetEntries().Take(10).ToArrayAsync())
                {
                    var after = e.Copy();
                    after.CitationForm["en"] = $"citation{round}";
                    await fixture.CrdtApi.UpdateEntry(e, after);
                }
                foreach (var e in fixture.FwDataApi.GetEntries().ToBlockingEnumerable().Skip(15).Take(10).ToArray())
                {
                    var after = e.Copy();
                    after.CitationForm["en"] = $"fw citation{round}";
                    await fixture.FwDataApi.UpdateEntry(e, after);
                }
                s = Stopwatch.GetTimestamp();
                var result = await fixture.SyncService.Sync(fixture.CrdtApi, fixture.FwDataApi, snapshot);
                var added = Stored().Where(e => !before.Contains(e)).ToArray();
                Log($"{label} round {round}: import {import.TotalMilliseconds:f0} ms, sync {Stopwatch.GetElapsedTime(s).TotalMilliseconds:f0} ms ({result.CrdtChanges}/{result.FwdataChanges}), " +
                    $"stored {added.Length}, of these hit 5 times or more {added.Count(e => (long)Field(e, "HitsSinceSweep")! >= 5)}, all {Stored().Length}");
            }
        }
        finally { await fixture.DisposeAsync(); }
    }

    [Fact]
    public async Task Projects()
    {
        for (var i = 0; i < 3; i++) await SyncOneProject($"project {i}");
        var all = Stored();
        foreach (var e in all) e.GetType().GetField("ExpiresAtTicks", Any)!.SetValue(e, Stopwatch.GetTimestamp() + 12L * 3600 * Stopwatch.Frequency);
        QueryCache.Default.MaxEntriesOverride = all.Length;
        try { await SyncOneProject("full cache"); }
        finally { QueryCache.Default.MaxEntriesOverride = null; }
    }
}
