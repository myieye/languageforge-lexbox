#define VARIANTS
#define MERGES
using LcmCrdt.Changes.Merging;
using LcmCrdt.Merging;
using LcmCrdt.MiniLcmImp;
using System.Text.Json;
using LcmCrdt.Changes;
using LcmCrdt.Changes.Entries;
using LinqToDB.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SIL.Harmony;
using SIL.Harmony.Changes;
using SIL.Harmony.Core;
using SIL.Harmony.Db;
using Xunit.Abstractions;

namespace LcmCrdt.Tests;

// throwaway: the same file in two builds, driven by /tmp/run/keep/links-two-versions.sh. Random link histories, exchanged as JSON files
public class LinksTwoVersions(ITestOutputHelper output)
{
    static Guid G(int seed, int n) => new($"00000000-0000-0000-{seed:D4}-{n:D12}");

    [Fact]
    public async Task Step()
    {
        if (Environment.GetEnvironmentVariable("LTV_STEP") is not { } step) return;
        var dir = Environment.GetEnvironmentVariable("LTV_DIR")!;
        var dbName = Environment.GetEnvironmentVariable("LTV_DB")!;
        var imports = (Environment.GetEnvironmentVariable("LTV_IMPORT") ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries);
        var seeds = Environment.GetEnvironmentVariable("LTV_SEEDS")!.Split('-').Select(int.Parse).ToArray();
        for (var seed = seeds[0]; seed <= seeds[1]; seed++) await Run(seed, step, Path.Combine(dir, seed.ToString()), dbName, imports);
    }

    async Task Run(int seed, string step, string dir, string dbName, string[] imports)
    {
        Directory.CreateDirectory(dir);
        var db = Path.Combine(dir, dbName + ".sqlite");
        var services = new ServiceCollection().AddTestLcmCrdtClient();
        services.Configure<LcmCrdtConfig>(config => config.ProjectPath = dir);
        await using var app = services.BuildServiceProvider();
        if (!File.Exists(db))
        {
            var project = await app.GetRequiredService<CrdtProjectsService>().CreateProject(new("LTV", dbName, G(seed, 999), DbPath: db));
            await app.GetRequiredService<CurrentProjectService>().SetupProjectContext(project);
        }
        else await app.OpenCrdtProject(new CrdtProject(dbName, db));
        var model = app.GetRequiredService<DataModel>();
        var config = app.GetRequiredService<Microsoft.Extensions.Options.IOptions<SIL.Harmony.Config.HarmonyConfig>>().Value;
        foreach (var import in imports)
        {
            var commits = JsonSerializer.Deserialize<Commit[]>(await File.ReadAllTextAsync(Path.Combine(dir, import)), config.JsonSerializerOptions)!;
            await ((ISyncable)model).AddRangeFromSync(commits);
        }
        var (merges, undos) = (0, 0);
        var random = new Random(seed * 100 + step.Sum(c => c));
        var client = G(seed, 1000 + step.Sum(c => c));
        var next = 100 * step.Sum(c => c);
        Guid[] entries = [.. Enumerable.Range(10, 5).Select(n => G(seed, n))], senses = [.. Enumerable.Range(20, 5).Select(n => G(seed, n))];
        await using var dbContext = await app.GetRequiredService<IDbContextFactory<LcmCrdtDbContext>>().CreateDbContextAsync();
        if (step.StartsWith("base"))
        {
            for (var i = 0; i < 5; i++)
            {
                await Add(new CreateEntryChange(new Entry { Id = entries[i], LexemeForm = { ["en"] = "e" + i } }));
                await Add(new CreateSenseChange(new Sense { Id = senses[i], Gloss = { ["en"] = "s" + i } }, entries[i]));
            }
        }
        if (!step.StartsWith("final")) for (var i = 0; i < 12; i++) await DoSomething();
        if (step.Contains("sync")) await OldFieldWorksSync();
        await Export(step + ".json");
        await File.WriteAllLinesAsync(Path.Combine(dir, step + ".dump"), await Dump());

        Task Add(IChange change) => model.AddChange(client, change);
        T Pick<T>(IReadOnlyList<T> items) => items[random.Next(items.Count)];
        Task<ComplexFormComponent[]> Links() => EntityFrameworkQueryableExtensions.ToArrayAsync(dbContext.Set<ComplexFormComponent>().AsNoTracking().OrderBy(c => c.Id));
        Task<Dictionary<Guid, Guid>> Owners() => EntityFrameworkQueryableExtensions.ToDictionaryAsync(dbContext.Set<Sense>().AsNoTracking(), s => s.Id, s => s.EntryId);

        // what the apps refuse to users, as far as this app can see
        async Task<bool> ClosesLoop(Guid from, Guid to)
        {
            var graph = (await Links()).Select(l => (l.ComplexFormEntryId, l.ComponentEntryId)).ToList();
#if VARIANTS
            graph.AddRange((await EntityFrameworkQueryableExtensions.ToArrayAsync(dbContext.Set<Variant>().AsNoTracking())).Select(v => (v.VariantEntryId, v.MainEntryId)));
#endif
            HashSet<Guid> reached = [to];
            while (graph.Any(l => reached.Contains(l.Item1) && reached.Add(l.Item2))) { }
            return reached.Contains(from);
        }

        async Task DoSomething()
        {
            var owners = await Owners();
            var links = await Links();
#if MERGES
            var alive = (await EntityFrameworkQueryableExtensions.ToArrayAsync(dbContext.Set<Entry>().AsNoTracking().Select(e => e.Id))).Where(entries.Contains).Order().ToArray();
            switch (random.Next(16))
            {
                case 12 or 13 or 14 when alive.Length > 1:
                    var (source, target) = (Pick(alive), Pick(alive));
                    if (source == target) return;
                    var (own, others) = (owners.Where(o => o.Value == source).Select(o => o.Key).Order().ToArray(), owners.Where(o => o.Value == target).Select(o => o.Key).Order().ToArray());
                    CombinedSense[] combined = own.Length > 0 && others.Length > 0 && random.Next(2) == 0 ? [new(own[0], others[0])] : [];
                    List<Guid> included = [];
                    foreach (var id in new[] { source, target }.Concat(combined.Select(c => c.SenseId)).Concat(combined.Select(c => c.IntoId)))
                    {
                        if (await model.GetLatest<IObjectWithId>(id) is IMergeable { MergedHere: { } here }) included.AddRange(here);
                    }
                    async Task<string> Text(Guid id) => await model.GetLatest<IObjectWithId>(id) switch { Entry e => e.LexemeForm["en"], Sense s => s.Gloss["en"], _ => "" };
                    List<IChange> edits = [new JsonPatchChange<Entry>(target, new SystemTextJsonPatch.JsonPatchDocument<Entry>().Replace(e => e.LexemeForm["en"], $"{await Text(target)}; {await Text(source)}"))];
                    foreach (var c in combined) edits.Add(new JsonPatchChange<Sense>(c.IntoId, new SystemTextJsonPatch.JsonPatchDocument<Sense>().Replace(s => s.Gloss["en"], $"{""}{Name(c.IntoId)}+{Name(c.SenseId)}")));
                    await model.AddChanges(client, [new MergeChange<Entry>(source, target, combined, [.. included], [.. edits])]);
                    merges++;
                    return;
                case 15:
                    foreach (var id in entries)
                    {
                        if (await model.GetLatest<Entry>(id) is not { DeletedAt: not null, Merged: not null }) continue;
                        var undo = await app.GetRequiredService<CrdtMergeApi>().PlanUndo(id);
                        if (undo.Changes.Length > 0) await model.AddChanges(client, undo.Changes);
                        undos++;
                        return;
                    }
                    return;
            }
#endif
            switch (random.Next(12))
            {
                case 0 or 1 or 2 when owners.Count > 0:
                    await Add(new MoveSenseToEntryChange(Pick(owners.Keys.ToArray()), Pick(entries), 1));
                    break;
                case 3 or 4 or 5 or 6 when owners.Count > 0:
                    var sense = Pick(owners.Keys.ToArray());
                    var linking = Pick(entries);
                    if (await ClosesLoop(linking, owners[sense]) || links.Any(l => l.ComplexFormEntryId == linking && l.ComponentSenseId == sense)) break;
                    await Add(new AddEntryComponentChange(G(seed, next++), 1, linking, owners[sense], sense));
                    break;
                case 7:
                    var (from, to) = (Pick(entries), Pick(entries));
                    if (await ClosesLoop(from, to)) break;
                    await Add(new AddEntryComponentChange(G(seed, next++), 1, from, to, null));
                    break;
                case 8 when links.Length > 0:
                    await Add(new DeleteChange<ComplexFormComponent>(Pick(links).Id));
                    break;
                case 9 when random.Next(3) == 0:
                    
#if MERGES
                    await model.AddChange(client, await EntryMerge.Delete<Entry>(model, Pick(entries[3..])));
#else
                    await Add(new DeleteChange<Entry>(Pick(entries[3..])));
#endif

                    break;
#if VARIANTS
                case 10 or 11 when owners.Count > 0:
                    var main = Pick(owners.Keys.ToArray());
                    var variant = Pick(entries);
                    if (await ClosesLoop(variant, owners[main])) break;
                    await Add(random.Next(3) == 0
                        ? new AddVariantChange(G(seed, next++), variant, owners[main])
                        : new AddVariantChange(G(seed, next++), variant, owners[main], main));
                    break;
#endif
            }
        }

        // FieldWorks has each link under its sense's entry: an old sync adds that one and deletes the one under the old entry
        async Task OldFieldWorksSync()
        {
            var owners = await Owners();
            foreach (var link in await Links())
            {
                if (link.ComponentSenseId is not { } sense || !owners.TryGetValue(sense, out var owner) || owner == link.ComponentEntryId) continue;
                if (random.Next(2) == 0) await Add(new AddEntryComponentChange(G(seed, next++), 1, link.ComplexFormEntryId, owner, sense));
                await Add(new DeleteChange<ComplexFormComponent>(link.Id));
                if (!(await Links()).Any(l => l.ComplexFormEntryId == link.ComplexFormEntryId && l.ComponentSenseId == sense))
                    await Add(new AddEntryComponentChange(G(seed, next++), 1, link.ComplexFormEntryId, owner, sense));
            }
        }

        async Task Export(string file)
        {
            var all = (await model.GetChanges(new SyncState(new Dictionary<Guid, long>()))).MissingFromClient;
            await File.WriteAllTextAsync(Path.Combine(dir, file), JsonSerializer.Serialize(all, config.JsonSerializerOptions));
        }

        async Task<List<string>> Dump()
        {
            List<string> lines = [];
#if MERGES
            foreach (var id in entries)
            {
                var entry = await model.GetLatest<Entry>(id);
                lines.Add($"entry {Name(id)} {(entry?.DeletedAt is null ? "alive" : entry.Merged is { } m ? "merged into " + Name(m.IntoId) : "deleted")} '{entry?.LexemeForm["en"]}'");
            }
            lines.Add($"did {merges} merges {undos} undos");
#endif
            foreach (var (sense, owner) in (await Owners()).OrderBy(p => p.Key)) lines.Add($"sense {Name(sense)} in {Name(owner)} '{(await model.GetLatest<Sense>(sense))!.Gloss["en"]}'");
            foreach (var l in await Links()) lines.Add($"component {Name(l.ComplexFormEntryId)}>{Name(l.ComponentSenseId ?? l.ComponentEntryId)} under {Name(l.ComponentEntryId)} id {Name(l.Id)}");
#if VARIANTS
            foreach (var v in await EntityFrameworkQueryableExtensions.ToArrayAsync(dbContext.Set<Variant>().AsNoTracking().OrderBy(v => v.Id)))
                lines.Add($"variant {Name(v.VariantEntryId)}>{Name(v.MainSenseId ?? v.MainEntryId)} under {Name(v.MainEntryId)} id {Name(v.Id)}");
#endif
            return lines;
        }
        static string Name(Guid id) => id.ToString()[24..].TrimStart('0');
    }
}
