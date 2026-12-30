using System.Diagnostics;
using System.Text;
using LcmCrdt.Changes;
using LcmCrdt.Changes.Entries;
using LcmCrdt.Data;
using Microsoft.EntityFrameworkCore;
using SIL.Harmony.Core;
using Xunit.Abstractions;
using SIL.Harmony.Changes;

namespace LcmCrdt.Tests;

public class LateCostTests(ITestOutputHelper output)
{
    [Fact]
    public async Task Cost()
    {
        var n = int.Parse(Environment.GetEnvironmentVariable("WORDS") ?? "2000");
        await using var d = MiniLcmApiFixture.Create(fileBacked: true);
        await d.InitializeAsync();
        var sb = new StringBuilder();
        async Task<T> Time<T>(string name, Func<Task<T>> f)
        {
            var w = Stopwatch.StartNew();
            var r = await f();
            sb.AppendLine($"{name}: {w.ElapsedMilliseconds} ms");
            await File.WriteAllTextAsync("/tmp/run/late-cost.txt", sb.ToString());
            return r;
        }
        var client = Guid.NewGuid();
        var words = new List<(Guid Id, Guid Sense)>();
        await Time("build", async () =>
        {
            for (var b = 0; b < n; b += 500)
            {
                var all = new List<IChange>();
                for (var i = 0; i < 500; i++)
                {
                    var e = new Entry { Id = Guid.NewGuid(), LexemeForm = { ["en"] = $"w{b + i}" } };
                    all.Add(new CreateEntryChange(e));
                    for (var k = 0; k < 3; k++)
                    {
                        var s = new Sense { Id = Guid.NewGuid(), EntryId = e.Id, Gloss = { ["en"] = $"g{k} of {b + i}, a gloss" }, Definition = { ["en"] = new RichString("a definition that is somewhat longer than the gloss", "en") } };
                        all.Add(new CreateSenseChange(s, e.Id));
                        if (k == 0) words.Add((e.Id, s.Id));
                        for (var x = 0; x < 2; x++)
                            all.Add(new CreateExampleSentenceChange(new ExampleSentence { Id = Guid.NewGuid(), Sentence = { ["en"] = new RichString("an example sentence of the usual length", "en") } }, s.Id));
                    }
                }
                await d.DataModel.AddManyChanges(client, all, () => new CommitMetadata(), 10);
            }
            return 0;
        });
        await using (var db = await d.GetService<IDbContextFactory<LcmCrdtDbContext>>().CreateDbContextAsync())
            sb.AppendLine($"commits {await db.Set<Commit>().CountAsync()}, changes {await db.Set<ChangeEntity<IChange>>().CountAsync()}");
        await using (var db = await d.GetService<IDbContextFactory<LcmCrdtDbContext>>().CreateDbContextAsync())
            await db.Database.ExecuteSqlRawAsync("VACUUM INTO '/tmp/run/late-big-" + Guid.NewGuid().ToString("N")[..4] + ".sqlite'");
        var service = d.GetService<EntryRestoreService>();
        await Time("nothing restored, all unsynced", () => service.RestoreLateParts());
        await d.GetService<SyncRepository>().UpdateSyncDate(DateTimeOffset.UtcNow);
        await Time("nothing restored, all synced", () => service.RestoreLateParts());
        await d.Api.DeleteEntry(words[7].Id);
        await Time("restore by the user", () => service.RestoreEntry(words[7].Id));
        await Time("own restore in the sync", () => service.RestoreLateParts());
        await d.GetService<SyncRepository>().UpdateSyncDate(DateTimeOffset.UtcNow);
        await Time("one restored, nothing new", () => service.RestoreLateParts());
        foreach (var w in words.Skip(100).Take(20)) { await d.Api.DeleteEntry(w.Id); }
        await Time("20 restores", async () => { foreach (var w in words.Skip(100).Take(20)) await service.RestoreEntry(w.Id); return 0; });
        await Time("20 own restores in the sync", () => service.RestoreLateParts());
        await d.Api.DeleteEntry(words[8].Id);
        await d.DataModel.AddChanges(Guid.NewGuid(), [new CreateSenseChange(new Sense { Id = Guid.NewGuid(), Gloss = { ["en"] = "late" } }, words[8].Id)], new CommitMetadata());
        await service.RestoreEntry(words[8].Id);
        await Time("21 in the sync", () => service.RestoreLateParts());
        await Time("explicit: every commit", async () =>
        {
            await using var db = await d.GetService<IDbContextFactory<LcmCrdtDbContext>>().CreateDbContextAsync();
            return await service.RestoreLateParts(await db.Set<Commit>().AsNoTracking().Include(c => c.ChangeEntities).ToArrayAsync());
        });
        await db_reset(d);
        await Time("null: every commit unsynced", () => service.RestoreLateParts());
        output.WriteLine(sb.ToString());
    }

    private static async Task db_reset(MiniLcmApiFixture d)
    {
        await using var db = await d.GetService<IDbContextFactory<LcmCrdtDbContext>>().CreateDbContextAsync();
        await db.Database.ExecuteSqlRawAsync("UPDATE Commits SET Metadata = json_remove(Metadata, '$.ExtraMetadata.SyncDate')");
    }
}
