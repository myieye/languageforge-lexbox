using System.Diagnostics;
using MiniLcm;
using Microsoft.EntityFrameworkCore;
using SIL.Harmony;

namespace LcmCrdt.Tests;

public class HomographHarness
{
    static readonly string? Out = Environment.GetEnvironmentVariable("HH_OUT");
    static async Task Time(string what, Func<Task> action)
    {
        GC.Collect(); var sw = Stopwatch.StartNew(); await action();
        await File.AppendAllTextAsync(Out!, $"{what}: {sw.Elapsed.TotalMilliseconds:F0} ms\n");
    }

    // 16,000 words that are alone, 1,750 pairs, one group of 500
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
        await Time("import 20,000 words", () => f.Api.BulkCreateEntries(Enumerable.Range(0, 20000).Select(Word).ToAsyncEnumerable()));
        for (var round = 0; round < 3; round++)
        {
            var name = $"new{round}";
            Entry e = null!, g = null!, h = null!;
            await Time("add a word", async () => e = await f.Api.CreateEntry(new() { LexemeForm = { ["en"] = name } }));
            await Time("add its homograph", async () => g = await f.Api.CreateEntry(new() { LexemeForm = { ["en"] = name } }));
            await Time("add the 501st homograph", async () => h = await f.Api.CreateEntry(new() { LexemeForm = { ["en"] = "big" } }));
            await Time("rename a word", async () => { var after = (await f.Api.GetEntry(e.Id))!; var before = after.Copy(); after.LexemeForm["en"] = "p8001"; await f.Api.UpdateEntry(before, after); });
            await Time("edit a note", async () => { var after = (await f.Api.GetEntry(g.Id))!; var before = after.Copy(); after.Note["en"] = new RichString("x", "en"); await f.Api.UpdateEntry(before, after); });
            await Time("delete a word", () => f.Api.DeleteEntry(e.Id));
            var first = await f.Api.GetAllEntries().Where(x => x.LexemeForm["en"] == "big").OrderBy(x => x.HomographNumber).FirstAsync();
            await Time("delete the first of 501", () => f.Api.DeleteEntry(first.Id));
        }
        await Time("500 words one by one", async () => { for (var i = 0; i < 500; i++) await f.Api.CreateEntry(new() { LexemeForm = { ["en"] = $"one{i / 2}" } }); });
        await using var second = MiniLcmApiFixture.Create(seedWs: false, fileBacked: true, projectId: f.GetService<CurrentProjectService>().ProjectData.Id);
        await second.InitializeAsync();
        await Time("first download on another device", () => second.DataModel.SyncWith(f.DataModel));
        await Time("rebuild", () => f.DataModel.RegenerateSnapshots());
        await File.AppendAllTextAsync(Out!, $"snapshot bytes: {new FileInfo(f.DbContext.Database.GetDbConnection().DataSource).Length / 1024 / 1024} MB\n");
    }
}
