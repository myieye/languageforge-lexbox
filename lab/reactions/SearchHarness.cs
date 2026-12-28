using System.Diagnostics;
using LcmCrdt.Changes;
using LcmCrdt.FullTextSearch;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using SIL.Harmony;
using SIL.Harmony.Core;
using SIL.Harmony.Changes;
using Xunit.Abstractions;

namespace LcmCrdt.Tests;

file class LateCommit : Commit
{
    [System.Diagnostics.CodeAnalysis.SetsRequiredMembers]
    public LateCommit(Guid id, HybridDateTime at) : base(id, at) { ClientId = Guid.NewGuid(); HybridDateTime = at; }
}

public class SearchHarness(ITestOutputHelper output)
{
    static readonly string Dir = Environment.GetEnvironmentVariable("SH_DIR") ?? "";
    static readonly string? Mode = Environment.GetEnvironmentVariable("SH_MODE");
    static readonly string Out = Path.Combine(Dir, Environment.GetEnvironmentVariable("SH_OUT") ?? "out.txt");
    static async Task Time(string what, Func<Task> action)
    {
        GC.Collect();
        var sw = Stopwatch.StartNew();
        await action();
        await File.AppendAllTextAsync(Out, $"{what}: {sw.Elapsed.TotalMilliseconds:F0} ms\n");
    }

    static IEnumerable<Entry> Seed(int n)
    {
        var r = new Random(5);
        string W() => string.Concat(Enumerable.Range(0, r.Next(4, 12)).Select(_ => (char)('a' + r.Next(26))));
        for (var i = 0; i < n; i++)
            yield return new Entry
            {
                Id = Guid.NewGuid(), LexemeForm = { ["en"] = W() }, CitationForm = { ["en"] = W() },
                Senses = [.. Enumerable.Range(0, 2).Select(_ => new Sense { Id = Guid.NewGuid(), Gloss = { ["en"] = $"{W()} {W()}" },
                    Definition = { ["en"] = new RichString(string.Join(' ', Enumerable.Range(0, 8).Select(_ => W())), "en") } })]
            };
    }

    [Fact]
    public async Task Measure()
    {
        if (Mode != "measure") return;
        foreach (var n in new[] { 2000, 20000 })
        {
            await using var f = MiniLcmApiFixture.Create(fileBacked: true);
            await f.InitializeAsync();
            var entries = Seed(n).ToArray();
            await Time($"{n}: import", () => f.Api.BulkCreateEntries(entries.ToAsyncEnumerable()));
            if (n == 20000 && Environment.GetEnvironmentVariable("SH_KEEP") is { } keep)
                await f.DbContext.Database.ExecuteSqlRawAsync("VACUUM INTO '" + Path.Combine(Dir, keep) + "'");
            for (var i = 0; i < 2; i++) await Time($"{n}: rebuild the table", () => EntrySearchService.RegenerateEntrySearchTable(f.DbContext));
            if (Environment.GetEnvironmentVariable("SH_SHORT") == "1") continue;
            var api = f.Api; var model = f.DataModel;
            var s = entries[50].Senses[0]; var client = Guid.NewGuid();
            for (var i = 0; i < 5; i++) await api.UpdateSense(s.EntryId == default ? entries[50].Id : s.EntryId, s.Id, new UpdateObjectInput<Sense>().Set(x => x.Gloss["en"], $"warm{i}"));
            await Time($"{n}: 20 single gloss edits", async () => { for (var i = 0; i < 20; i++) await model.AddChange(client, Gloss(entries[i].Senses[0].Id, $"edit{i}")); });
            await Time($"{n}: 20 single part of speech edits", async () => { for (var i = 0; i < 20; i++) await model.AddChange(client, new SetPartOfSpeechChange(entries[i].Senses[0].Id, null)); });
            await Time($"{n}: one save, 1000 parts of speech", () => model.AddChanges(client, entries.Take(1000).Select(e => (IChange)new SetPartOfSpeechChange(e.Senses[0].Id, null))));
            await Time($"{n}: one save, 1000 glosses", () => model.AddChanges(client, entries.Take(1000).Select(e => (IChange)Gloss(e.Senses[0].Id, "g"))));
            // arrives before the two saves above, so those are applied again
            var last = await f.DbContext.Set<Commit>().OrderByDescending(c => c.HybridDateTime.DateTime).ThenByDescending(c => c.HybridDateTime.Counter).Skip(2).FirstAsync();
            var version = (await f.DbContext.Set<Commit>().Include(c => c.ChangeEntities).FirstAsync(c => c.Id == last.Id)).ChangeEntities[0].AuthoredModelVersion;
            var late = new LateCommit(Guid.NewGuid(), last.HybridDateTime);
            late.ChangeEntities.Add(new ChangeEntity<IChange> { Change = Gloss(entries[1500].Senses[0].Id, "late"), Index = 0, CommitId = late.Id, EntityId = entries[1500].Senses[0].Id, AuthoredModelVersion = version });
            await Time($"{n}: late commit", () => ((ISyncable)model).AddRangeFromSync([late]));
        }
    }

    static IChange Gloss(Guid id, string text)
    {
        var p = new SystemTextJsonPatch.JsonPatchDocument<Sense>();
        p.Replace(x => x.Gloss, new MultiString { ["en"] = text });
        return new JsonPatchChange<Sense>(id, p);
    }

    static async Task<string[]> Records(LcmCrdtDbContext c) => [.. (await c.Set<EntrySearchRecord>().AsNoTracking().ToArrayAsync()).Select(r => $"{r.Id}|{r.Headword}|{r.LexemeForm}|{r.CitationForm}|{r.Gloss}|{r.Definition}").Order(StringComparer.Ordinal)];
    static async Task SameAsRebuilt(LcmCrdtDbContext c)
    {
        var before = await Records(c);
        await EntrySearchService.RegenerateEntrySearchTable(c);
        (await Records(c)).Should().Equal(before);
    }

    [Fact] // project written by develop's code, opened and edited by this code
    public async Task Existing()
    {
        if (Mode != "existing") return;
        var copy = Path.Combine(Dir, $"copy-{Guid.NewGuid():N}.sqlite");
        File.Copy(Path.Combine(Dir, "old.sqlite"), copy);
        var builder = Host.CreateEmptyApplicationBuilder(null);
        builder.Services.AddTestLcmCrdtClient();
        using var host = builder.Build();
        await using var scope = host.Services.CreateAsyncScope();
        var api = (CrdtMiniLcmApi)await scope.ServiceProvider.OpenCrdtProject(new CrdtProject("old", copy));
        await using var ctx = await scope.ServiceProvider.GetRequiredService<IDbContextFactory<LcmCrdtDbContext>>().CreateDbContextAsync();
        var entries = await api.GetEntries(new QueryOptions(Count: 300)).ToListAsync();
        foreach (var e in entries.Take(30)) await api.UpdateSense(e.Id, e.Senses[0].Id, new UpdateObjectInput<Sense>().Set(x => x.Gloss["en"], "changed"));
        foreach (var e in entries.Skip(30).Take(30)) await api.DeleteEntry(e.Id);
        await scope.ServiceProvider.GetRequiredService<DataModel>().AddChanges(Guid.NewGuid(), entries.Skip(60).Select(e => Gloss(e.Senses[0].Id, "batch")));
        (await ctx.Set<EntrySearchRecord>().CountAsync()).Should().Be(await ctx.Entries.CountAsync());
        await SameAsRebuilt(ctx);
        await File.AppendAllTextAsync(Out, "existing ok\n");
        // emptied and half emptied tables are refilled by the next open's check
        await ctx.Database.ExecuteSqlRawAsync("DELETE FROM EntrySearchRecord WHERE rowid % 2 = 0");
        await using (var s = scope.ServiceProvider.GetRequiredService<EntrySearchServiceFactory>().CreateSearchService()) await s.RegenerateIfMissing();
        await SameAsRebuilt(ctx);
        await File.AppendAllTextAsync(Out, "refill ok\n");
        SqliteConnection.ClearAllPools();
        foreach (var file in Directory.GetFiles(Dir, Path.GetFileName(copy) + "*")) File.Delete(file);
    }

    [Fact]
    public async Task LongAndOddTexts()
    {
        if (Mode != "odd") return;
        await using var f = MiniLcmApiFixture.Create();
        await f.InitializeAsync();
        var odd = new[] { "it's", "\"q\"", "a\nb", "\\", "{0} @p0 :x $y ?", "😀", "a\u0000b", "'; DROP TABLE x --", new string('x', 200_000) };
        Entry[] entries = [.. Enumerable.Range(0, 300).Select(i => new Entry { Id = Guid.NewGuid(), LexemeForm = { ["en"] = odd[i % odd.Length] }, Senses = [new Sense { Id = Guid.NewGuid(), Definition = { ["en"] = new RichString(odd[(i + 1) % odd.Length], "en") } }] })];
        await f.Api.BulkCreateEntries(entries.ToAsyncEnumerable());
        await f.DataModel.AddChanges(Guid.NewGuid(), entries.Select(e => Gloss(e.Senses[0].Id, odd[^1])));
        var got = (await f.DbContext.Set<EntrySearchRecord>().AsNoTracking().ToArrayAsync()).ToDictionary(r => r.Id);
        for (var i = 0; i < entries.Length; i++) got[entries[i].Id].LexemeForm.Should().Be(odd[i % odd.Length]);
        var rows = await f.DbContext.Database.SqlQueryRaw<string>("SELECT DISTINCT typeof(Id) || (Id = upper(Id)) || length(Id) AS Value FROM EntrySearchRecord").ToArrayAsync();
        await File.AppendAllTextAsync(Out, $"odd ok {string.Join(',', rows)}\n");
    }

    [Fact] // two apps on one file: each with its own services and connections
    public async Task TwoWriters()
    {
        if (Mode != "two") return;
        await using var f = MiniLcmApiFixture.Create(fileBacked: true);
        await f.InitializeAsync();
        var entries = Seed(200).ToArray();
        await f.Api.BulkCreateEntries(entries.ToAsyncEnumerable());
        async Task Writer(int seed)
        {
            var builder = Host.CreateEmptyApplicationBuilder(null);
            builder.Services.AddTestLcmCrdtClient();
            using var host = builder.Build();
            await using var scope = host.Services.CreateAsyncScope();
            await scope.ServiceProvider.OpenCrdtProject(new CrdtProject("two" + seed, f.DbPath!));
            var model = scope.ServiceProvider.GetRequiredService<DataModel>();
            var r = new Random(seed); var client = Guid.NewGuid();
            for (var i = 0; i < 60; i++)
            {
                var e = entries[r.Next(20)];
                await model.AddChanges(client, r.Next(5) switch
                {
                    0 => [new DeleteChange<Entry>(e.Id)],
                    1 => [new CreateEntryChange(e), new CreateSenseChange(e.Senses[0], e.Id)],
                    _ => [Gloss(e.Senses[0].Id, $"{seed}-{i}"), Gloss(entries[r.Next(200)].Senses[1].Id, $"{seed}-{i}")]
                });
            }
        }
        await Task.WhenAll(Task.Run(() => Writer(1)), Task.Run(() => Writer(2)));
        await SameAsRebuilt(f.DbContext);
        await File.AppendAllTextAsync(Out, "two writers ok\n");
    }
}
