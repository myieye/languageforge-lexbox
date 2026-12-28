using System.Diagnostics;
using MiniLcm;
using SIL.Harmony;

namespace LcmCrdt.Tests;

public class MergeHarness
{
    static readonly string? Out = Environment.GetEnvironmentVariable("MH_OUT");
    static async Task Time(string what, Func<Task> action)
    {
        GC.Collect(); var sw = Stopwatch.StartNew(); await action();
        await File.AppendAllTextAsync(Out!, $"{what}: {sw.Elapsed.TotalMilliseconds:F0} ms\n");
    }

    static Entry Word(string name, int senses, int examples) => new()
    {
        Id = Guid.NewGuid(), LexemeForm = { ["en"] = name },
        Senses = [.. Enumerable.Range(0, senses).Select(i => new Sense { Id = Guid.NewGuid(), Gloss = { ["en"] = $"{name} {i}" },
            ExampleSentences = [.. Enumerable.Range(0, examples).Select(_ => new ExampleSentence { Id = Guid.NewGuid(), Sentence = { ["en"] = new RichString(name, "en") } })] })]
    };

    [Fact]
    public async Task Measure()
    {
        if (Out is null) return;
        await using var f = MiniLcmApiFixture.Create(fileBacked: true);
        await f.InitializeAsync();
        await f.Api.BulkCreateEntries(Enumerable.Range(0, 20000).Select(i => Word("w" + i, 2, 1)).ToAsyncEnumerable());
        var (a, b, big, c) = (Word("a", 2, 1), Word("b", 2, 1), Word("big", 500, 1), Word("c", 2, 1));
        foreach (var e in new[] { a, b, big, c }) await f.Api.CreateEntry(e);
        async Task Merge(Entry x, Entry y) { var (s, t) = ((await f.Api.GetEntry(x.Id))!, (await f.Api.GetEntry(y.Id))!); await f.Api.MergeEntries(s, t, t.Copy(), new Dictionary<Guid, Guid> { [s.Senses[0].Id] = t.Senses[0].Id }); }
        for (var i = 0; i < 2; i++)
        {
            await Time("merge a word with 2 meanings", () => Merge(a, b));
            await Time("undo it", () => f.Api.UndoMergeEntries(a.Id));
        }
        await Time("merge a word with 500 meanings", () => Merge(big, c));
        await Time("undo it", () => f.Api.UndoMergeEntries(big.Id));
        await Merge(big, c);
        await Time("rebuild", () => f.DataModel.RegenerateSnapshots());
        await File.AppendAllTextAsync(Out!, $"changes stored: {f.DbContext.Set<SIL.Harmony.Core.ChangeEntity<SIL.Harmony.Changes.IChange>>().Count()}\n");
    }
}
