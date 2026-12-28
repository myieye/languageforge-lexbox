using System.Diagnostics;
using MiniLcm;
using Microsoft.EntityFrameworkCore;
using SIL.Harmony;

namespace LcmCrdt.Tests;

/// IH_OUT: output file, IH_SQL: run before anything is written. Copy into LcmCrdt.Tests, never commit
public class IndexHarness
{
    static readonly string? Out = Environment.GetEnvironmentVariable("IH_OUT");
    static readonly string Sql = Environment.GetEnvironmentVariable("IH_SQL") ?? "";
    readonly SortedDictionary<string, List<double>> _times = [];
    static Task Say(string s) => File.AppendAllTextAsync(Out!, s + "\n");
    async Task Time(string what, Func<Task> action)
    {
        GC.Collect(); var sw = Stopwatch.StartNew(); await action();
        if (!_times.TryGetValue(what, out var l)) _times[what] = l = [];
        l.Add(sw.Elapsed.TotalMilliseconds);
    }
    static Entry Word(int i)
    {
        var (name, number) = i < 16000 ? ($"w{i}", 0) : i < 19500 ? ($"p{i / 2}", i % 2 + 1) : ("big", i - 19499);
        return new()
        {
            Id = Guid.NewGuid(), LexemeForm = { ["en"] = name, ["seh"] = name + "s" }, HomographNumber = number,
            Senses = [.. Enumerable.Range(0, 2).Select(s => new Sense { Id = Guid.NewGuid(), Gloss = { ["en"] = $"{name} {s}" },
                ExampleSentences = [new ExampleSentence { Id = Guid.NewGuid(), Sentence = { ["en"] = new RichString(name, "en") } }] })]
        };
    }
    [Fact]
    public async Task Measure()
    {
        if (Out is null) return;
        await using var f = MiniLcmApiFixture.Create(fileBacked: true);
        await f.InitializeAsync();
        long Size() => new FileInfo(f.DbContext.Database.GetDbConnection().DataSource).Length / 1024;
        async Task Run(string sql) { foreach (var s in sql.Split(';', StringSplitOptions.RemoveEmptyEntries)) await f.DbContext.Database.ExecuteSqlRawAsync(s); }
        var late = Environment.GetEnvironmentVariable("IH_LATE") is not null;
        if (!late) await Run(Sql);
        await Time("0 import 20,000", () => f.Api.BulkCreateEntries(Enumerable.Range(0, 20000).Select(Word).ToAsyncEnumerable()));
        await f.DbContext.Database.ExecuteSqlRawAsync("PRAGMA wal_checkpoint(TRUNCATE)");
        await Say($"KB after import {Size()}");
        if (late) { await Time("1 create indexes", () => Run(Sql)); await f.DbContext.Database.ExecuteSqlRawAsync("PRAGMA wal_checkpoint(TRUNCATE)"); await Say($"KB with indexes {Size()}"); }
        if (Environment.GetEnvironmentVariable("IH_IMPORT") is not null)
        {
            foreach (var (k, l) in _times) await Say($"{k}: {l[0]:F0} ms");
            return;
        }
        var all = await f.Api.GetAllEntries().Where(x => x.LexemeForm["en"].StartsWith('w')).Take(200).ToArrayAsync();
        for (var round = 0; round < 9; round++)
        {
            var name = $"new{round}";
            Entry e = null!, g = null!;
            await Time("add a word", async () => e = await f.Api.CreateEntry(new() { LexemeForm = { ["en"] = name } }));
            await Time("add its homograph", async () => g = await f.Api.CreateEntry(new() { LexemeForm = { ["en"] = name } }));
            await Time("rename a word", async () => { var after = (await f.Api.GetEntry(e.Id))!; var before = after.Copy(); after.LexemeForm["en"] = "p8001"; await f.Api.UpdateEntry(before, after); });
            await Time("edit a note", async () => { var after = (await f.Api.GetEntry(g.Id))!; var before = after.Copy(); after.Note["en"] = new RichString("x", "en"); await f.Api.UpdateEntry(before, after); });
            await Time("delete a word", () => f.Api.DeleteEntry(e.Id));
            await Time("delete a word with 2 senses", () => f.Api.DeleteEntry(all[round].Id));
            var s = all[100 + round];
            await Time("delete a sense", () => f.Api.DeleteSense(s.Id, s.Senses[0].Id));
        }
        await using var second = MiniLcmApiFixture.Create(seedWs: false, fileBacked: true, projectId: f.GetService<CurrentProjectService>().ProjectData.Id);
        await second.InitializeAsync();
        if (Sql.Length > 0) foreach (var s in Sql.Split(';', StringSplitOptions.RemoveEmptyEntries)) await second.DbContext.Database.ExecuteSqlRawAsync(s);
        await Time("first download", () => second.DataModel.SyncWith(f.DataModel));
        for (var i = 0; i < 40; i++) { var w = all[60 + i]; var after = w.Copy(); after.LexemeForm["en"] = $"ren{i}"; await f.Api.UpdateEntry(w, after); }
        await Time("receive 40 renames", () => second.DataModel.SyncWith(f.DataModel));
        await Time("rebuild", () => f.DataModel.RegenerateSnapshots());
        await f.DbContext.Database.ExecuteSqlRawAsync("PRAGMA wal_checkpoint(TRUNCATE)");
        await Say($"KB after rebuild {Size()}");
        foreach (var (k, l) in _times) await Say($"{k}: {l.Order().ElementAt(l.Count / 2):F0} ms (min {l.Min():F0}, max {l.Max():F0})");
        await Say("done");
    }
}
